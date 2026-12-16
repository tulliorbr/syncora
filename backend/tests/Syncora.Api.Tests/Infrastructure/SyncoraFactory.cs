using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Syncora.Api.Infrastructure.Outbox;
using Testcontainers.PostgreSql;

namespace Syncora.Api.Tests.Infrastructure;

/// <summary>
/// Boots the real API against a real PostgreSQL 17 container (ADR-012). Outbox timings are shortened and the publisher
/// is wrapped so tests can inject failures (SPEC-EVT §4).
/// </summary>
public sealed class SyncoraFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder(Environment.GetEnvironmentVariable("TEST_POSTGRES_IMAGE") ?? "postgres:17-alpine")
        .WithDatabase("syncora_tests")
        .WithUsername("syncora")
        .WithPassword("syncora")
        .Build();

    public PublisherFaults Faults { get; } = new();
    public LogSink Logs { get; } = new();
    public string ConnectionString => _db.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        _ = Server; // force host start (applies migrations)
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseSetting("Admin:Enabled", "true");
        builder.UseSetting("Outbox:PollInterval", "00:00:00.050");
        builder.UseSetting("Outbox:BaseBackoff", "00:00:00.050");
        builder.UseSetting("Outbox:MaxBackoff", "00:00:00.200");
        builder.UseSetting("Outbox:MaxAttempts", "5");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Faults);
            services.AddSingleton<ILoggerProvider>(Logs);
            services.RemoveAll<IEventPublisher>();
            services.AddScoped<HubEventPublisher>();
            services.AddScoped<IEventPublisher>(sp => new FaultyPublisher(sp.GetRequiredService<HubEventPublisher>(), Faults));
        });
    }

    public TestUser NewUser() => new(this);
}

/// <summary>Programmable publisher failures: fail the next N publishes, or always, for a given project.</summary>
public sealed class PublisherFaults
{
    private readonly ConcurrentDictionary<Guid, int> _remaining = new();
    public ConcurrentQueue<(Guid ProjectId, long Seq)> Published { get; } = new();

    public void FailNext(Guid projectId, int times) => _remaining[projectId] = times;
    public void FailAlways(Guid projectId) => _remaining[projectId] = int.MaxValue;
    public void Clear(Guid projectId) => _remaining.TryRemove(projectId, out _);

    public bool ShouldFail(Guid projectId)
    {
        while (_remaining.TryGetValue(projectId, out var n) && n > 0)
            if (_remaining.TryUpdate(projectId, n == int.MaxValue ? n : n - 1, n)) return true;
        return false;
    }
}

public sealed class FaultyPublisher(IEventPublisher inner, PublisherFaults faults) : IEventPublisher
{
    public async Task PublishAsync(EventEnvelope envelope, IReadOnlyList<(Guid UserId, NotificationDto Notification)> notifications, CancellationToken ct)
    {
        if (faults.ShouldFail(envelope.ProjectId)) throw new InvalidOperationException("Injected publish failure");
        await inner.PublishAsync(envelope, notifications, ct);
        faults.Published.Enqueue((envelope.ProjectId, envelope.Seq));
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<SyncoraFactory>
{
    public const string Name = "api";
}

/// <summary>Captures every formatted log message of the test host (used to assert no secrets reach logs).</summary>
public sealed class LogSink : ILoggerProvider
{
    public ConcurrentQueue<string> Messages { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Sink(this);
    public void Dispose() { }

    private sealed class Sink(LogSink owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.Messages.Enqueue(formatter(state, exception) + (exception is null ? "" : " " + exception));
    }
}
