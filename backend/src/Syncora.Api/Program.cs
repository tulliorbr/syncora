using Microsoft.AspNetCore.DataProtection;
using System.Threading.RateLimiting;
using Npgsql;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Observability;
using Syncora.Api.Infrastructure.Outbox;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Modules;
using Syncora.Api.Modules.Identity;
using Syncora.Api.Realtime;
using Syncora.Domain;

// Container health probe without curl in the image: `dotnet Syncora.Api.dll --healthcheck` (see Dockerfile).
if (args.Contains("--healthcheck"))
{
    var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080";
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
    try
    {
        return (await probe.GetAsync($"http://localhost:{port.Split(';')[0]}/health/ready")).IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException)
    {
        return 1;
    }
    catch (TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Logging & telemetry (ADR-011) ----------
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; });
var otlp = config["OTEL_EXPORTER_OTLP_ENDPOINT"];
var otel = builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("syncora-api"))
    .WithTracing(t =>
    {
        t.AddSource(Telemetry.Name).AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
         .AddHttpClientInstrumentation().AddNpgsql();
        if (!string.IsNullOrEmpty(otlp)) t.AddOtlpExporter();
    })
    .WithMetrics(m =>
    {
        m.AddMeter(Telemetry.Name, "Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.Http.Connections")
         .AddAspNetCoreInstrumentation();
        if (!string.IsNullOrEmpty(otlp)) m.AddOtlpExporter();
    });
if (!string.IsNullOrEmpty(otlp)) builder.Logging.AddOpenTelemetry(o => { o.IncludeScopes = true; o.AddOtlpExporter(); });
builder.Services.AddSingleton<Telemetry>();

// ---------- Persistence ----------
builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(config.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default is required"),
        npg => npg.ConfigureDataSource(ds => ds.EnableDynamicJson()))
    .UseSnakeCaseNamingConvention());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDataProtection().SetApplicationName("syncora").PersistKeysToDbContext<AppDbContext>();

// ---------- Identity & auth (ADR-003) ----------
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = Limits.PasswordMin;
        o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 1;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddClaimsPrincipalFactory<AppClaimsFactory>()
    .AddPasswordValidator<PasswordPolicyValidator>()
    .AddDefaultTokenProviders();
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
var secureCookies = config.GetValue("Security:SecureCookies", !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"));
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, o =>
    {
        o.Cookie.Name = secureCookies ? "__Host-syncora" : "syncora.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.Events.OnRedirectToLogin = ctx => ProblemWriter.WriteAsync(ctx.HttpContext, 401, "UNAUTHENTICATED", "Autenticação necessária.");
        o.Events.OnRedirectToAccessDenied = ctx => ProblemWriter.WriteAsync(ctx.HttpContext, 403, "FORBIDDEN", "Acesso negado.");
        o.Events.OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync;
    });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.Name = "syncora.af";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = secureCookies ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
});

// ---------- Rate limiting (NFR-SEC-006) ----------
var rateLimitingEnabled = config.GetValue("RateLimiting:Enabled", true);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.RequestServices.GetRequiredService<Telemetry>().RateLimited.Add(1);
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
            ctx.HttpContext.Response.Headers.RetryAfter = ((int)retry.TotalSeconds).ToString();
        await ProblemWriter.WriteAsync(ctx.HttpContext, 429, "RATE_LIMITED", "Muitas requisições. Tente novamente em instantes.");
    };
    PartitionedRateLimiter<HttpContext> Fixed(Func<HttpContext, string> key, int permits, TimeSpan window) =>
        PartitionedRateLimiter.Create<HttpContext, string>(ctx => rateLimitingEnabled
            ? RateLimitPartition.GetFixedWindowLimiter(key(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window })
            : RateLimitPartition.GetNoLimiter("off"));
    static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    static string UserOrIp(HttpContext c) => c.User.Identity?.IsAuthenticated == true ? CurrentUser.IdOf(c.User).ToString() : Ip(c);
    o.AddPolicy("auth", ctx => rateLimitingEnabled
        ? RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })
        : RateLimitPartition.GetNoLimiter("off"));
    o.AddPolicy("signup", ctx => rateLimitingEnabled
        ? RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1) })
        : RateLimitPartition.GetNoLimiter("off"));
    o.AddPolicy("search", ctx => rateLimitingEnabled
        ? RateLimitPartition.GetFixedWindowLimiter(UserOrIp(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) })
        : RateLimitPartition.GetNoLimiter("off"));
    o.GlobalLimiter = Fixed(ctx => HttpMethods.IsGet(ctx.Request.Method) ? "get:" + UserOrIp(ctx) : "mut:" + UserOrIp(ctx),
        permits: 120, window: TimeSpan.FromMinutes(1));
});

// ---------- Realtime (SPEC-RT) ----------
builder.Services.AddSignalR(o =>
{
    o.MaximumReceiveMessageSize = 32 * 1024;
    o.KeepAliveInterval = TimeSpan.FromSeconds(15);
    o.ClientTimeoutInterval = TimeSpan.FromSeconds(45);
    o.EnableDetailedErrors = builder.Environment.IsDevelopment();
}).AddJsonProtocol(o =>
{
    o.PayloadSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
});
builder.Services.AddSingleton<ConnectionRegistry>();
builder.Services.AddSingleton(new PresenceOptions());
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddSingleton<RealtimeAccessControl>();
builder.Services.AddHostedService<PresenceSweeper>();

// ---------- Commands & outbox (ADR-008/009/015) ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ProjectAccess>();
builder.Services.AddScoped<CommandRunner>();
builder.Services.AddSingleton<OutboxSignal>();
builder.Services.Configure<OutboxOptions>(config.GetSection("Outbox"));
builder.Services.AddScoped<IEventPublisher, HubEventPublisher>();
builder.Services.AddSingleton<OutboxDispatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
builder.Services.AddHostedService<MaintenanceService>();

// ---------- HTTP ----------
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
});
// Forwarded headers are trusted only behind a known reverse proxy (PaaS edge). Otherwise any client could spoof
// X-Forwarded-For and dodge the per-IP rate limits on auth (NFR-SEC-005). ForwardLimit (Proxy:ForwardLimit, default 1) → only the hops our own proxies appended.
var trustForwarded = config.GetValue("Proxy:TrustForwardedHeaders", false);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = Math.Clamp(config.GetValue("Proxy:ForwardLimit", 1), 1, 5);
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"])
    .AddCheck<DispatcherHealthCheck>("outbox", tags: ["ready"]);
builder.Services.AddOpenApi();
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 256 * 1024);

var app = builder.Build();

if (config.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (trustForwarded) app.UseForwardedHeaders();
app.UseMiddleware<ProblemMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.Use(async (ctx, next) =>
{
    // Allows the idempotency filter to hash the raw body after model binding.
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method)) ctx.Request.EnableBuffering();
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = _ => { } });
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous().DisableRateLimiting();
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous().DisableRateLimiting();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

var allowedOrigins = config.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [];
app.MapHub<CollabHub>("/hubs/collab");
app.Use(async (ctx, next) =>
{
    // Origin check on the hub handshake (NFR-SEC-007). Requests without Origin (non-browser) are allowed.
    if (ctx.Request.Path.StartsWithSegments("/hubs") && ctx.Request.Headers.Origin is { Count: > 0 } origin)
    {
        var self = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
        if (origin.ToString() != self && !allowedOrigins.Contains(origin.ToString()))
        {
            await ProblemWriter.WriteAsync(ctx, 403, "ORIGIN_NOT_ALLOWED", "Origem não permitida.");
            return;
        }
    }
    await next();
});

var api = app.MapGroup("/api").AddEndpointFilter<AntiforgeryFilter>();
AuthEndpoints.Map(api);
ModuleEndpoints.Map(api);

app.MapFallbackToFile("index.html").AllowAnonymous();

await app.RunAsync();
return 0;

public partial class Program;

/// <summary>CSRF protection for all mutations (FR-AUTH-012).</summary>
internal sealed class AntiforgeryFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !HttpMethods.IsOptions(http.Request.Method))
        {
            var af = http.RequestServices.GetRequiredService<IAntiforgery>();
            try { await af.ValidateRequestAsync(http); }
            catch (AntiforgeryValidationException)
            {
                throw new ApiProblem(403, "CSRF_TOKEN_INVALID", "Token antiforgery ausente ou inválido. Recarregue a página.");
            }
        }
        return await next(context);
    }
}

internal sealed class DispatcherHealthCheck(OutboxDispatcher dispatcher, TimeProvider clock) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(clock.GetUtcNow() - dispatcher.LastHeartbeat < TimeSpan.FromSeconds(10)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Outbox dispatcher heartbeat is stale."));
}

internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h.XFrameOptions = "DENY";
        h.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        return next(ctx);
    }
}
