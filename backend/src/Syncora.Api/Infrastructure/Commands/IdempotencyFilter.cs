using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;

namespace Syncora.Api.Infrastructure.Commands;

/// <summary>FR-X-002 / ADR-009: validates Idempotency-Key, replays stored responses, rejects reuse with another payload.</summary>
public sealed class IdempotencyFilter(bool required) : IEndpointFilter
{
    public const string Header = "Idempotency-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)) return await next(context);

        var key = http.Request.Headers[Header].ToString();
        if (string.IsNullOrWhiteSpace(key))
        {
            if (required) throw ApiProblem.BadRequest("IDEMPOTENCY_KEY_REQUIRED", "O header Idempotency-Key é obrigatório.");
            return await next(context);
        }
        if (key.Length > 100) throw ApiProblem.BadRequest("IDEMPOTENCY_KEY_INVALID", "Idempotency-Key muito longa.");

        var user = http.RequestServices.GetRequiredService<CurrentUser>();
        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        var hash = await HashAsync(http.Request);
        var existing = await db.IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(k => k.UserId == user.Id && k.Key == key);
        if (existing is not null) return Replay(existing, hash);

        http.Items[CommandRunner.IdempotencyItemKey] = new IdempotencyRequest(key, hash);
        try
        {
            return await next(context);
        }
        catch (IdempotentReplayException replay)
        {
            return Replay(replay.Record, hash);
        }
    }

    private static IResult Replay(IdempotencyRecord record, string hash)
    {
        if (record.RequestHash != hash)
            throw ApiProblem.Unprocessable("IDEMPOTENCY_KEY_REUSED", "Idempotency-Key já usada com outro conteúdo.");
        return new ReplayResult(record);
    }

    private static async Task<string> HashAsync(HttpRequest request)
    {
        request.EnableBuffering();
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Position = 0;
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{request.Method} {request.Path}\n{body}"));
        return Convert.ToHexStringLower(bytes);
    }

    private sealed class ReplayResult(IdempotencyRecord record) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = record.StatusCode;
            httpContext.Response.ContentType = "application/json; charset=utf-8";
            httpContext.Response.Headers["Idempotent-Replayed"] = "true";
            await httpContext.Response.WriteAsync(record.ResponseBody);
        }
    }
}
