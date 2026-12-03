using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>
/// The member's subscription flows (spec 09): checkout with the free trial once per member, plan change, pause, resume, cancel and sync.
/// Every state change is written with a version check together with the members event (outbox) in one transaction; Mercado Pago is called
/// before, so a failure there (503 <c>payments_unavailable</c>) leaves our state untouched.
/// </summary>
internal sealed partial class BillingService(
    IBillingSubscriptionsRepository subscriptions,
    IBillingPaymentsRepository payments,
    IMercadoPagoGateway gateway,
    IMemberDirectory directory,
    IPlanCatalog plans,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    IOptions<AppOptions> app,
    BillingMetrics metrics,
    TimeProvider timeProvider,
    ILogger<BillingService> logger)
{
    public const string CheckoutReturnPath = "/membresia";

    private static readonly BillingSubscriptionStatus[] Open =
        [BillingSubscriptionStatus.Pending, BillingSubscriptionStatus.Active, BillingSubscriptionStatus.PastDue, BillingSubscriptionStatus.Paused];

    private static readonly UpdateDefinitionBuilder<BillingSubscriptionDocument> Update = Builders<BillingSubscriptionDocument>.Update;

    public async Task<CheckoutResponse> CheckoutAsync(string memberId, PlanCode plan, CancellationToken cancellationToken)
    {
        var profile = await directory.GetBillingProfileAsync(memberId, cancellationToken)
            ?? throw new NotFoundException("member_not_found", "Member not found.");
        var terms = await plans.GetAsync(plan, cancellationToken);
        if (terms is not { Active: true })
        {
            throw new ValidationException([new ValidationFailure("plan", "The plan is not offered.")]);
        }

        var open = await subscriptions.FindForMemberAsync(memberId, Open, cancellationToken);
        if (open.Any(s => s.IsLive && s.Plan == plan))
        {
            throw new ConflictException(BillingErrorCodes.SubscriptionActive, "The member already has this plan.");
        }

        foreach (var pending in open.Where(s => s.Status == BillingSubscriptionStatus.Pending))
        {
            await EndPendingAsync(pending, BillingSubscriptionStatus.Cancelled, cancellationToken);
        }

        var replaced = open.FirstOrDefault(s => s.IsLive);
        var now = timeProvider.GetUtcNow();
        var trial = replaced is null && !profile.TrialUsed && terms.FreeMonths > 0;
        var startDate = trial ? BusinessTime.AddMonths(now, terms.FreeMonths) : now;
        var checkout = new BillingSubscriptionDocument
        {
            PublicId = Guid.NewGuid().ToString(),
            MemberId = memberId,
            Plan = plan,
            AmountArs = terms.PriceArs,
            Status = BillingSubscriptionStatus.Pending,
            TrialEndsAt = trial ? startDate.UtcDateTime : null,
            ReplacesSubscriptionId = replaced?.PublicId,
            CreatedAt = now.UtcDateTime,
            UpdatedAt = now.UtcDateTime,
        };
        await subscriptions.InsertAsync(checkout, cancellationToken);

        var preapproval = await CallAsync(() => gateway.CreatePreapprovalAsync(
            new PreapprovalRequest(
                checkout.PublicId,
                $"Club Libertador – {terms.DisplayName}",
                profile.Email,
                $"{app.Value.Origin}{CheckoutReturnPath}?checkout={checkout.PublicId}",
                terms.PriceArs,
                startDate),
            checkout.PublicId,
            cancellationToken));
        if (string.IsNullOrEmpty(preapproval.InitPoint))
        {
            throw MercadoPagoRegistration.Unavailable();
        }

        await subscriptions.SetPreapprovalAsync(checkout.PublicId, preapproval.Id, preapproval.InitPoint, now.UtcDateTime, cancellationToken);
        await CancelIfAccountDeletedAsync(memberId, checkout.PublicId, cancellationToken);
        LogCheckout(logger, memberId, checkout.PublicId, trial);
        return new CheckoutResponse(checkout.PublicId, preapproval.InitPoint);
    }

    /// <summary>
    /// The account may have been deleted while Mercado Pago created the preapproval: billing's erase can have run before the preapproval
    /// existed, so nothing else would cancel it and a completed checkout would be charged every month with no account. Cancels it and
    /// answers as if the member had been gone from the start.
    /// </summary>
    private async Task CancelIfAccountDeletedAsync(string memberId, string checkoutId, CancellationToken cancellationToken)
    {
        if (await directory.GetBillingProfileAsync(memberId, cancellationToken) is not null)
        {
            return;
        }

        var orphan = await subscriptions.FindAsync(checkoutId, cancellationToken)
            ?? throw new InvalidOperationException("The checkout disappeared after it was created.");
        await EndPendingAsync(orphan, BillingSubscriptionStatus.Cancelled, cancellationToken);
        LogCheckoutOfDeletedAccount(logger, checkoutId);
        throw new NotFoundException("member_not_found", "Member not found.");
    }

    /// <summary>Re-reads the member's open subscriptions from Mercado Pago and applies what changed; returns the current subscription.</summary>
    public async Task<SubscriptionResponse?> SyncAsync(string memberId, CancellationToken cancellationToken)
    {
        foreach (var listed in await subscriptions.FindForMemberAsync(memberId, Open, cancellationToken))
        {
            // Re-read: applying an earlier one (a plan change) may have closed this one meanwhile.
            var subscription = await subscriptions.FindAsync(listed.PublicId, cancellationToken);
            if (subscription is null || !Open.Contains(subscription.Status))
            {
                continue;
            }

            var remote = subscription.MpPreapprovalId is { } id
                ? await CallAsync(() => gateway.GetPreapprovalAsync(id, cancellationToken))
                : await CallAsync(() => gateway.FindPreapprovalAsync(subscription.PublicId, cancellationToken));
            if (remote is not null)
            {
                await ApplyAsync(subscription, remote, cancellationToken);
            }
        }

        return await CurrentAsync(memberId, cancellationToken);
    }

    public async Task<SubscriptionResponse?> CurrentAsync(string memberId, CancellationToken cancellationToken)
    {
        var recent = await subscriptions.ListForMemberAsync(memberId, IBillingSubscriptionsRepository.MaxPerMember, cancellationToken);
        var current = recent.FirstOrDefault(s => s.IsLive) ?? recent.FirstOrDefault(s => s.Status != BillingSubscriptionStatus.Pending);
        return current is null ? null : BillingMapper.ToResponse(current);
    }

    public async Task<SubscriptionResponse> PauseAsync(string memberId, int months, CancellationToken cancellationToken)
    {
        var live = await LiveAsync(memberId, cancellationToken);
        if (live?.Status != BillingSubscriptionStatus.Active)
        {
            throw new ConflictException(BillingErrorCodes.SubscriptionNotActive, "Only an active subscription can be paused.");
        }

        await SetRemoteStatusAsync(live, PreapprovalStatus.Paused, cancellationToken);
        var pausedUntil = BusinessTime.AddMonths(timeProvider.GetUtcNow(), months).UtcDateTime;
        return await PauseLocallyAsync(live, pausedUntil, cancellationToken);
    }

    public async Task<SubscriptionResponse> ResumeAsync(string memberId, CancellationToken cancellationToken)
    {
        var live = await LiveAsync(memberId, cancellationToken);
        if (live?.Status != BillingSubscriptionStatus.Paused)
        {
            throw new ConflictException(BillingErrorCodes.SubscriptionNotPaused, "The subscription is not paused.");
        }

        await SetRemoteStatusAsync(live, PreapprovalStatus.Authorized, cancellationToken);
        return await ResumeLocallyAsync(live, cancellationToken);
    }

    public async Task<SubscriptionResponse> CancelAsync(string memberId, CancellationToken cancellationToken)
    {
        var live = await LiveAsync(memberId, cancellationToken)
            ?? throw new ConflictException(BillingErrorCodes.NoActiveSubscription, "There is no subscription to cancel.");

        await SetRemoteStatusAsync(live, PreapprovalStatus.Cancelled, cancellationToken);
        return await CancelLocallyAsync(live, cancellationToken);
    }

    public async Task<(IReadOnlyList<PaymentResponse> Items, long Total)> ListPaymentsAsync(
        string memberId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (items, total) = await payments.ListForMemberAsync(memberId, page.Offset, page.Limit, cancellationToken);
        return ([.. items.Select(BillingMapper.ToResponse)], total);
    }

    /// <summary>Applies a preapproval read from Mercado Pago (webhook, sync, reconciliation) to the checkout it belongs to.</summary>
    public async Task ApplyPreapprovalAsync(Preapproval remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        var local = await subscriptions.FindByPreapprovalIdAsync(remote.Id, cancellationToken)
            ?? (remote.ExternalReference.Length > 0 ? await subscriptions.FindAsync(remote.ExternalReference, cancellationToken) : null);
        if (local is null)
        {
            LogUnknownPreapproval(logger);
            return;
        }

        await ApplyAsync(local, remote, cancellationToken);
    }

    /// <summary>Records a charge read from Mercado Pago and moves the subscription to <c>ACTIVE</c> or <c>PAST_DUE</c> when it changed.</summary>
    public async Task ApplyAuthorizedPaymentAsync(AuthorizedPayment remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(remote);
        if (remote.Status == AuthorizedPaymentStatus.Pending)
        {
            return;
        }

        var local = await subscriptions.FindByPreapprovalIdAsync(remote.PreapprovalId, cancellationToken);
        if (local is null)
        {
            LogUnknownPreapproval(logger);
            return;
        }

        var status = remote.Status switch
        {
            AuthorizedPaymentStatus.Approved => BillingPaymentStatus.Approved,
            AuthorizedPaymentStatus.Rejected => BillingPaymentStatus.Rejected,
            _ => BillingPaymentStatus.Refunded,
        };
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var payment = new BillingPaymentDocument
        {
            PublicId = Guid.NewGuid().ToString(),
            MemberId = local.MemberId,
            SubscriptionId = local.PublicId,
            MpPaymentId = remote.Id,
            Plan = local.Plan,
            AmountArs = remote.AmountArs,
            Status = status,
            PaidAt = remote.Date.UtcDateTime,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await unitOfWork.RunAsync(
            async session =>
            {
                var before = await payments.UpsertAsync(payment, session, cancellationToken);
                if (before == status)
                {
                    return;
                }

                if (status == BillingPaymentStatus.Approved)
                {
                    await PaymentSucceededAsync(local, payment.PaidAt, now, session, cancellationToken);
                }
                else if (status == BillingPaymentStatus.Rejected && local.Status == BillingSubscriptionStatus.Active)
                {
                    await PaymentFailedAsync(local, now, session, cancellationToken);
                }
            },
            cancellationToken);
    }

    /// <summary>A pending checkout that never completes: cancelled at Mercado Pago (when created there) and closed locally.</summary>
    public async Task EndPendingAsync(BillingSubscriptionDocument pending, BillingSubscriptionStatus outcome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (pending.MpPreapprovalId is { } id)
        {
            await CallAsync(() => gateway.UpdatePreapprovalStatusAsync(id, PreapprovalStatus.Cancelled, cancellationToken));
        }

        await subscriptions.TryUpdateAsync(
            pending.PublicId, pending.Version, Update.Set(s => s.Status, outcome), timeProvider.GetUtcNow().UtcDateTime, null, cancellationToken);
    }

    /// <summary>The end of a pause: resumed at Mercado Pago and locally (the 00:00 job).</summary>
    public async Task ResumePauseEndedAsync(BillingSubscriptionDocument paused, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paused);
        await SetRemoteStatusAsync(paused, PreapprovalStatus.Authorized, cancellationToken);
        await ResumeLocallyAsync(paused, cancellationToken);
    }

    private async Task ApplyAsync(BillingSubscriptionDocument local, Preapproval remote, CancellationToken cancellationToken)
    {
        switch (remote.Status, local.Status)
        {
            case (PreapprovalStatus.Authorized, BillingSubscriptionStatus.Pending):
                await ActivateAsync(local, remote, cancellationToken);
                break;
            case (PreapprovalStatus.Authorized, BillingSubscriptionStatus.Paused):
                await ResumeLocallyAsync(local, cancellationToken);
                break;
            case (PreapprovalStatus.Paused, BillingSubscriptionStatus.Active or BillingSubscriptionStatus.PastDue):
                await PauseLocallyAsync(local, BusinessTime.AddMonths(timeProvider.GetUtcNow(), 1).UtcDateTime, cancellationToken);
                break;
            case (PreapprovalStatus.Cancelled, BillingSubscriptionStatus.Pending):
                await subscriptions.TryUpdateAsync(
                    local.PublicId,
                    local.Version,
                    Update.Set(s => s.Status, BillingSubscriptionStatus.Cancelled).Set(s => s.MpPreapprovalId, remote.Id),
                    timeProvider.GetUtcNow().UtcDateTime,
                    null,
                    cancellationToken);
                break;
            case (PreapprovalStatus.Cancelled, BillingSubscriptionStatus.Active or BillingSubscriptionStatus.PastDue or BillingSubscriptionStatus.Paused):
                await CancelLocallyAsync(local, cancellationToken);
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// <c>PENDING</c> → <c>ACTIVE</c> with <see cref="SubscriptionActivated"/>; a plan change also cancels the replaced subscription (at Mercado
    /// Pago first, then locally with <c>accessUntil = now</c> and no event: the new activation wins).
    /// </summary>
    private async Task ActivateAsync(BillingSubscriptionDocument local, Preapproval remote, CancellationToken cancellationToken)
    {
        var replaced = local.ReplacesSubscriptionId is { } replacedId ? await subscriptions.FindAsync(replacedId, cancellationToken) : null;
        if (replaced is { IsLive: true })
        {
            await SetRemoteStatusAsync(replaced, PreapprovalStatus.Cancelled, cancellationToken);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var trialEndsAt = local.TrialEndsAt > now ? local.TrialEndsAt : null;
        await WriteAsync(
            local,
            Update.Set(s => s.Status, BillingSubscriptionStatus.Active)
                .Set(s => s.MpPreapprovalId, remote.Id)
                .Set(s => s.TrialEndsAt, trialEndsAt)
                .Set(s => s.NextPaymentDate, remote.NextPaymentDate?.UtcDateTime),
            sequence => new SubscriptionActivated(local.MemberId, local.Plan, trialEndsAt, local.PaidThrough, now, sequence),
            async session =>
            {
                if (replaced is { IsLive: true })
                {
                    await subscriptions.TryUpdateAsync(
                        replaced.PublicId,
                        replaced.Version,
                        Update.Set(s => s.Status, BillingSubscriptionStatus.Cancelled).Set(s => s.AccessUntil, now).Set(s => s.PausedUntil, null),
                        now,
                        session,
                        cancellationToken);
                }
            },
            cancellationToken);
        LogActivated(logger, local.MemberId, local.PublicId);
    }

    private async Task<SubscriptionResponse> PauseLocallyAsync(
        BillingSubscriptionDocument local, DateTime pausedUntil, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return await WriteAsync(
            local,
            Update.Set(s => s.Status, BillingSubscriptionStatus.Paused).Set(s => s.PausedUntil, pausedUntil),
            sequence => new SubscriptionPaused(local.MemberId, local.Plan, pausedUntil, now, sequence),
            cancellationToken: cancellationToken);
    }

    private async Task<SubscriptionResponse> ResumeLocallyAsync(BillingSubscriptionDocument local, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return await WriteAsync(
            local,
            Update.Set(s => s.Status, BillingSubscriptionStatus.Active).Set(s => s.PausedUntil, null),
            sequence => new SubscriptionResumed(local.MemberId, local.Plan, now, sequence),
            cancellationToken: cancellationToken);
    }

    /// <summary><c>accessUntil</c> = the later of the trial end and the paid period, or now when neither is in the future.</summary>
    private async Task<SubscriptionResponse> CancelLocallyAsync(BillingSubscriptionDocument local, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var accessUntil = AccessUntil(local, now);
        return await WriteAsync(
            local,
            Update.Set(s => s.Status, BillingSubscriptionStatus.Cancelled).Set(s => s.AccessUntil, accessUntil).Set(s => s.PausedUntil, null),
            sequence => new SubscriptionCancelled(local.MemberId, local.Plan, accessUntil, now, sequence),
            cancellationToken: cancellationToken);
    }

    internal static DateTime AccessUntil(BillingSubscriptionDocument subscription, DateTime now)
    {
        var until = new[] { subscription.TrialEndsAt, subscription.PaidThrough }.Max();
        return until > now ? until.Value : now;
    }

    private async Task PaymentSucceededAsync(
        BillingSubscriptionDocument local, DateTime paidAt, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var covered = BusinessTime.AddMonths(new DateTimeOffset(DateTime.SpecifyKind(paidAt, DateTimeKind.Utc)), 1).UtcDateTime;
        var paidThrough = local.PaidThrough > covered ? local.PaidThrough.Value : covered;
        if (!local.IsLive)
        {
            await UpdateOrConflictAsync(local, Update.Set(s => s.PaidThrough, paidThrough), now, session, cancellationToken);
            return;
        }

        var status = local.Status == BillingSubscriptionStatus.PastDue ? BillingSubscriptionStatus.Active : local.Status;
        await UpdateOrConflictAsync(local, Update.Set(s => s.PaidThrough, paidThrough).Set(s => s.Status, status), now, session, cancellationToken);
        if (status != BillingSubscriptionStatus.Paused)
        {
            await outbox.AddAsync(
                new PaymentSucceeded(local.MemberId, local.Plan, paidThrough, now, local.Version + 1), session, cancellationToken);
        }
    }

    private async Task PaymentFailedAsync(
        BillingSubscriptionDocument local, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        await UpdateOrConflictAsync(local, Update.Set(s => s.Status, BillingSubscriptionStatus.PastDue), now, session, cancellationToken);
        await outbox.AddAsync(new PaymentFailed(local.MemberId, local.Plan, now, local.Version + 1), session, cancellationToken);
        metrics.PaymentFailed();
    }

    /// <summary>Writes the change and its members event in one transaction (the event's sequence is the new version).</summary>
    private async Task<SubscriptionResponse> WriteAsync<TEvent>(
        BillingSubscriptionDocument local,
        UpdateDefinition<BillingSubscriptionDocument> update,
        Func<long, TEvent> createEvent,
        Func<IClientSessionHandle, Task>? alsoInTransaction = null,
        CancellationToken cancellationToken = default)
        where TEvent : IBillingEvent
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await unitOfWork.RunAsync(
            async session =>
            {
                await UpdateOrConflictAsync(local, update, now, session, cancellationToken);
                await outbox.AddAsync(createEvent(local.Version + 1), session, cancellationToken);
                if (alsoInTransaction is not null)
                {
                    await alsoInTransaction(session);
                }
            },
            cancellationToken);

        var written = await subscriptions.FindAsync(local.PublicId, cancellationToken)
            ?? throw new InvalidOperationException("The subscription disappeared after an update.");
        return BillingMapper.ToResponse(written);
    }

    private async Task UpdateOrConflictAsync(
        BillingSubscriptionDocument local,
        UpdateDefinition<BillingSubscriptionDocument> update,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken)
    {
        if (!await subscriptions.TryUpdateAsync(local.PublicId, local.Version, update, now, session, cancellationToken))
        {
            throw new ConflictException(BillingErrorCodes.ConcurrentUpdate, "The subscription changed meanwhile. Try again.");
        }
    }

    private async Task<BillingSubscriptionDocument?> LiveAsync(string memberId, CancellationToken cancellationToken)
    {
        var live = await subscriptions.FindForMemberAsync(
            memberId, [BillingSubscriptionStatus.Active, BillingSubscriptionStatus.PastDue, BillingSubscriptionStatus.Paused], cancellationToken);
        return live.Count > 0 ? live[0] : null;
    }

    private Task SetRemoteStatusAsync(BillingSubscriptionDocument subscription, PreapprovalStatus status, CancellationToken cancellationToken) =>
        subscription.MpPreapprovalId is { } id
            ? CallAsync(() => gateway.UpdatePreapprovalStatusAsync(id, status, cancellationToken))
            : Task.CompletedTask;

    private async Task CallAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (DependencyUnavailableException)
        {
            metrics.MercadoPagoError();
            throw;
        }
    }

    private async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (DependencyUnavailableException)
        {
            metrics.MercadoPagoError();
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Checkout started; MemberId={MemberId} CheckoutId={CheckoutId} Trial={Trial}")]
    private static partial void LogCheckout(ILogger logger, string memberId, string checkoutId, bool trial);

    [LoggerMessage(Level = LogLevel.Information, Message = "Subscription activated; MemberId={MemberId} CheckoutId={CheckoutId}")]
    private static partial void LogActivated(ILogger logger, string memberId, string checkoutId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago resource doesn't match any checkout; ignored")]
    private static partial void LogUnknownPreapproval(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checkout cancelled: the account was deleted while it was created; CheckoutId={CheckoutId}")]
    private static partial void LogCheckoutOfDeletedAccount(ILogger logger, string checkoutId);
}
