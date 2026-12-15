using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Syncora.Api.Infrastructure.Observability;

/// <summary>Custom traces and metrics (SPEC-OBS §2).</summary>
public sealed class Telemetry : IDisposable
{
    public const string Name = "Syncora";
    public static readonly ActivitySource Source = new(Name);

    private readonly Meter _meter;
    public Counter<long> Connects { get; }
    public Counter<long> Disconnects { get; }
    public UpDownCounter<long> ActiveConnections { get; }
    public Counter<long> JoinDenied { get; }
    public Histogram<double> CommandDuration { get; }
    public Counter<long> Conflicts { get; }
    public Histogram<double> OutboxLag { get; }
    public Counter<long> OutboxPublished { get; }
    public Counter<long> OutboxFailures { get; }
    public Counter<long> OutboxDeadLetters { get; }
    public Counter<long> RateLimited { get; }

    public Telemetry(IMeterFactory factory)
    {
        _meter = factory.Create(Name);
        Connects = _meter.CreateCounter<long>("syncora.realtime.connects");
        Disconnects = _meter.CreateCounter<long>("syncora.realtime.disconnects");
        ActiveConnections = _meter.CreateUpDownCounter<long>("syncora.realtime.connections.active");
        JoinDenied = _meter.CreateCounter<long>("syncora.realtime.join.denied");
        CommandDuration = _meter.CreateHistogram<double>("syncora.commands.duration", "ms");
        Conflicts = _meter.CreateCounter<long>("syncora.commands.conflicts");
        OutboxLag = _meter.CreateHistogram<double>("syncora.outbox.lag", "ms");
        OutboxPublished = _meter.CreateCounter<long>("syncora.outbox.published");
        OutboxFailures = _meter.CreateCounter<long>("syncora.outbox.failures");
        OutboxDeadLetters = _meter.CreateCounter<long>("syncora.outbox.dead_letters");
        RateLimited = _meter.CreateCounter<long>("syncora.ratelimit.rejected");
    }

    public void Dispose() => _meter.Dispose();
}
