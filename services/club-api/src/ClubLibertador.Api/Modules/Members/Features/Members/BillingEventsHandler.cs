using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>
/// Applies billing's six events (spec 09) to the member's <c>subscription</c> and <c>trialUsed</c>, then recomputes the business entitlement,
/// in one transaction. Idempotent and ordered: an event older than the last applied one (by <c>occurredAt</c>, then <c>sequence</c>) or a
/// redelivery changes nothing.
/// </summary>
internal sealed partial class BillingEventsHandler(
    IMembersRepository members,
    BusinessEntitlementSync businessEntitlement,
    IMongoUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<BillingEventsHandler> logger) :
    IEventHandler<SubscriptionActivated>,
    IEventHandler<SubscriptionPaused>,
    IEventHandler<SubscriptionResumed>,
    IEventHandler<PaymentSucceeded>,
    IEventHandler<PaymentFailed>,
    IEventHandler<SubscriptionCancelled>
{
    public Task HandleAsync(SubscriptionActivated domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(
            domainEvent,
            _ => new SubscriptionState
            {
                Status = SubscriptionStatus.Active,
                Plan = domainEvent.Plan,
                TrialEndsAt = domainEvent.TrialEndsAt,
                PaidThrough = domainEvent.PaidThrough,
            },
            trialUsed: domainEvent.TrialEndsAt is not null,
            cancellationToken);
    }

    public Task HandleAsync(SubscriptionPaused domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(
            domainEvent, s => With(s, domainEvent, SubscriptionStatus.Paused, pausedUntil: domainEvent.PausedUntil), trialUsed: false, cancellationToken);
    }

    public Task HandleAsync(SubscriptionResumed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(domainEvent, s => With(s, domainEvent, SubscriptionStatus.Active), trialUsed: false, cancellationToken);
    }

    public Task HandleAsync(PaymentSucceeded domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(
            domainEvent,
            s =>
            {
                var next = With(s, domainEvent, SubscriptionStatus.Active);
                next.PaidThrough = domainEvent.PaidThrough;
                return next;
            },
            trialUsed: false,
            cancellationToken);
    }

    public Task HandleAsync(PaymentFailed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(domainEvent, s => With(s, domainEvent, SubscriptionStatus.PastDue), trialUsed: false, cancellationToken);
    }

    public Task HandleAsync(SubscriptionCancelled domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ApplyAsync(
            domainEvent,
            s =>
            {
                var next = With(s, domainEvent, SubscriptionStatus.Cancelled);
                next.AccessUntil = domainEvent.AccessUntil;
                return next;
            },
            trialUsed: false,
            cancellationToken);
    }

    /// <summary>The current state with the event's status and plan; <c>pausedUntil</c> only while paused, <c>accessUntil</c> only once cancelled.</summary>
    private static SubscriptionState With(
        SubscriptionState? current, IBillingEvent domainEvent, SubscriptionStatus status, DateTime? pausedUntil = null) => new()
        {
            Status = status,
            Plan = domainEvent.Plan,
            TrialEndsAt = current?.TrialEndsAt,
            PaidThrough = current?.PaidThrough,
            PausedUntil = pausedUntil,
        };

    private async Task ApplyAsync(
        IBillingEvent domainEvent, Func<SubscriptionState?, SubscriptionState> next, bool trialUsed, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var applied = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                applied = false;
                var member = await members.FindByIdAsync(domainEvent.MemberId, session, cancellationToken);
                if (member is null)
                {
                    return;
                }

                var update = Builders<MemberDocument>.Update.Set(m => m.Subscription, next(member.Subscription));
                if (trialUsed)
                {
                    update = update.Set(m => m.TrialUsed, true);
                }

                applied = await members.ApplySubscriptionEventAsync(
                    domainEvent.MemberId, domainEvent.OccurredAt, domainEvent.Sequence, update, now, session, cancellationToken);
                if (applied)
                {
                    await businessEntitlement.SyncAsync(domainEvent.MemberId, now, session, cancellationToken);
                }
            },
            cancellationToken);

        if (!applied)
        {
            LogSkipped(logger, domainEvent.GetType().Name, domainEvent.MemberId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Billing event not applied: stale, repeated, or the member is gone; Event={EventType} MemberId={MemberId}")]
    private static partial void LogSkipped(ILogger logger, string eventType, string memberId);
}
