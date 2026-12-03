using ClubLibertador.Api.Infrastructure.Jobs;

namespace ClubLibertador.Api.Infrastructure.Outbox;

/// <summary>Polls the outbox every 2 seconds on the instance that holds the dispatcher's job lock.</summary>
internal sealed partial class OutboxBackgroundService(
    OutboxDispatcher dispatcher,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<OutboxBackgroundService> logger) : BackgroundService
{
    public const string LockName = "outbox-dispatcher";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }

    /// <summary>One pass under the job lock, renewing the lease before each message so a long pass keeps it.</summary>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await jobLock.TryAcquireAsync(LockName, Lease, cancellationToken))
            {
                await dispatcher.DispatchPendingAsync(
                    token => jobLock.TryAcquireAsync(LockName, Lease, token), cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPassFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch pass failed")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);
}
