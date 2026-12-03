using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>
/// The billing jobs (spec 09), each under a job lock, in batches of <see cref="BatchSize"/>: at 00:00 (business time) the pauses that ended
/// are resumed; at 03:00 every open subscription is reconciled with Mercado Pago and checkouts pending for over a day expire. A failing
/// subscription is logged and skipped; the next run retries it.
/// </summary>
internal sealed partial class BillingJobs(
    IBillingSubscriptionsRepository subscriptions,
    IMercadoPagoGateway gateway,
    BillingService billing,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<BillingJobs> logger)
{
    public const int BatchSize = 100;
    public const string ResumeLock = "billing-resume-paused";
    public const string ReconcileLock = "billing-reconcile";
    public static readonly TimeOnly ResumeAt = new(0, 0);
    public static readonly TimeOnly ReconcileAt = new(3, 0);
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(30);

    private static readonly BillingSubscriptionStatus[] Reconciled =
        [BillingSubscriptionStatus.Active, BillingSubscriptionStatus.PastDue, BillingSubscriptionStatus.Paused, BillingSubscriptionStatus.Pending];

    /// <summary>Resumes every subscription whose pause ended; returns how many were resumed, or <c>null</c> when another instance runs it.</summary>
    public Task<int?> ResumePauseEndedAsync(CancellationToken cancellationToken) => LockedAsync(ResumeLock, async () =>
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var resumed = 0;
        (DateTime, string)? cursor = null;
        while (true)
        {
            var batch = await subscriptions.ListPauseEndedAsync(now, cursor, BatchSize, cancellationToken);
            foreach (var paused in batch)
            {
                resumed += await TryAsync(paused, () => billing.ResumePauseEndedAsync(paused, cancellationToken)) ? 1 : 0;
            }

            if (batch.Count < BatchSize)
            {
                return resumed;
            }

            cursor = (batch[^1].PausedUntil!.Value, batch[^1].PublicId);
        }
    });

    /// <summary>Re-reads every open subscription from Mercado Pago; returns how many were checked, or <c>null</c> when locked elsewhere.</summary>
    public Task<int?> ReconcileAsync(CancellationToken cancellationToken) => LockedAsync(ReconcileLock, async () =>
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var checkedCount = 0;
        foreach (var status in Reconciled)
        {
            var createdBefore = status == BillingSubscriptionStatus.Pending ? now : DateTime.MaxValue;
            (DateTime, string)? cursor = null;
            while (true)
            {
                var batch = await subscriptions.ListByStatusAsync(status, createdBefore, cursor, BatchSize, cancellationToken);
                foreach (var subscription in batch)
                {
                    checkedCount += await TryAsync(subscription, () => ReconcileOneAsync(subscription, now, cancellationToken)) ? 1 : 0;
                }

                if (batch.Count < BatchSize)
                {
                    break;
                }

                cursor = (batch[^1].CreatedAt, batch[^1].PublicId);
            }
        }

        return checkedCount;
    });

    /// <summary>The next <paramref name="at"/> on the club's wall clock strictly after <paramref name="now"/>, in UTC.</summary>
    public static DateTimeOffset NextRun(DateTimeOffset now, TimeOnly at) => BusinessTime.NextRun(now, at);

    private async Task ReconcileOneAsync(BillingSubscriptionDocument subscription, DateTime now, CancellationToken cancellationToken)
    {
        var remote = subscription.MpPreapprovalId is { } id
            ? await gateway.GetPreapprovalAsync(id, cancellationToken)
            : await gateway.FindPreapprovalAsync(subscription.PublicId, cancellationToken);
        var expired = subscription.Status == BillingSubscriptionStatus.Pending && subscription.CreatedAt <= now - PendingLifetime;
        if (expired && remote?.Status is null or PreapprovalStatus.Pending)
        {
            var known = remote is null ? subscription : WithPreapproval(subscription, remote.Id);
            await billing.EndPendingAsync(known, BillingSubscriptionStatus.Expired, cancellationToken);
            return;
        }

        if (remote is not null)
        {
            await billing.ApplyPreapprovalAsync(remote, cancellationToken);
        }
    }

    private static BillingSubscriptionDocument WithPreapproval(BillingSubscriptionDocument subscription, string preapprovalId)
    {
        subscription.MpPreapprovalId ??= preapprovalId;
        return subscription;
    }

    private async Task<bool> TryAsync(BillingSubscriptionDocument subscription, Func<Task> work)
    {
        try
        {
            await work();
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogSubscriptionFailed(logger, exception, subscription.PublicId);
            return false;
        }
    }

    private async Task<int?> LockedAsync(string lockName, Func<Task<int>> work)
    {
        if (!await jobLock.TryAcquireAsync(lockName, Lease, CancellationToken.None))
        {
            return null;
        }

        try
        {
            var count = await work();
            LogRan(logger, lockName, count);
            return count;
        }
        finally
        {
            await jobLock.ReleaseAsync(lockName, CancellationToken.None);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Billing job ran; Job={Job} Count={Count}")]
    private static partial void LogRan(ILogger logger, string job, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Billing job skipped a subscription after an error; CheckoutId={CheckoutId}")]
    private static partial void LogSubscriptionFailed(ILogger logger, Exception exception, string checkoutId);
}

/// <summary>Runs <see cref="BillingJobs"/> at 00:00 and 03:00 business time.</summary>
internal sealed partial class BillingJobsHostedService(BillingJobs jobs, TimeProvider timeProvider, ILogger<BillingJobsHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            var resumeAt = BillingJobs.NextRun(now, BillingJobs.ResumeAt);
            var reconcileAt = BillingJobs.NextRun(now, BillingJobs.ReconcileAt);
            var next = resumeAt < reconcileAt ? resumeAt : reconcileAt;
            await Task.Delay(next - now, timeProvider, stoppingToken);
            try
            {
                _ = next == resumeAt
                    ? await jobs.ResumePauseEndedAsync(stoppingToken)
                    : await jobs.ReconcileAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Billing job failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
