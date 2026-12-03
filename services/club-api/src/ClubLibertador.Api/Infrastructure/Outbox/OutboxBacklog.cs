using System.Diagnostics.Metrics;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Outbox;

/// <summary>
/// The gauge <c>club_api.outbox.pending</c>: outbox messages with a handler still to complete (including those waiting on backoff),
/// as of the last <see cref="SampleAsync"/>. Scrapes read the cached count, never the database; until the first sample there is no
/// measurement. Every instance reports the same collection-wide count, so dashboards aggregate it with <c>max</c>.
/// </summary>
internal sealed class OutboxBacklog
{
    public const string InstrumentName = "club_api.outbox.pending";

    /// <summary>Counting stops here: enough to alert on, and it bounds the query when the backlog is huge.</summary>
    internal const long MaxCounted = 100_000;

    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(5);

    private readonly IMongoCollection<OutboxMessage> _messages;
    private long _pending = -1;

    public OutboxBacklog(IMongoDatabase database, ClubApiMeter meter)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(meter);
        _messages = database.GetCollection<OutboxMessage>(InfrastructureCollections.Outbox);
        meter.Meter.CreateObservableGauge(
            InstrumentName, Observe, unit: "{message}", description: "Outbox messages not yet delivered to every handler (sampled every 30 s)");
    }

    public async Task SampleAsync(CancellationToken cancellationToken)
    {
        var pending = await _messages.CountDocumentsAsync(
            m => m.CompletedAt == null && m.FailedAt == null,
            new CountOptions { Limit = MaxCounted, MaxTime = QueryTimeout },
            cancellationToken);
        Interlocked.Exchange(ref _pending, pending);
    }

    private IEnumerable<Measurement<long>> Observe()
    {
        var pending = Interlocked.Read(ref _pending);
        return pending < 0 ? [] : [new Measurement<long>(pending)];
    }
}

/// <summary>Refreshes <see cref="OutboxBacklog"/> every <see cref="SampleInterval"/> on every instance; a failed sample keeps the last value.</summary>
internal sealed partial class OutboxBacklogService(
    OutboxBacklog backlog,
    TimeProvider timeProvider,
    ILogger<OutboxBacklogService> logger) : BackgroundService
{
    public static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SampleInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await backlog.SampleAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSampleFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox backlog sample failed")]
    private static partial void LogSampleFailed(ILogger logger, Exception exception);
}
