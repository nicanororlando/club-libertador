using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>The billing section of the personal-data export (spec 10).</summary>
public sealed record BillingDataExport(IReadOnlyList<SubscriptionResponse> Subscriptions, IReadOnlyList<PaymentResponse> Payments);

/// <summary>
/// Billing's personal data (spec 10): exports the member's subscriptions and payments; erasing cancels every open Mercado Pago preapproval
/// (so no further charge happens) and anonymizes the records, which are kept for accounting (<c>security.md</c> §3). Idempotent: a retry
/// skips preapprovals already cancelled.
/// </summary>
internal sealed partial class BillingPersonalDataSource(
    IBillingSubscriptionsRepository subscriptions,
    IBillingPaymentsRepository payments,
    IMercadoPagoGateway gateway,
    TimeProvider timeProvider,
    ILogger<BillingPersonalDataSource> logger) : IPersonalDataSource
{
    private static readonly BillingSubscriptionStatus[] Open =
        [BillingSubscriptionStatus.Pending, BillingSubscriptionStatus.Active, BillingSubscriptionStatus.PastDue, BillingSubscriptionStatus.Paused];

    public string Name => "billing";

    public async Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var subs = await subscriptions.ListForMemberAsync(memberId, IBillingSubscriptionsRepository.MaxPerMember, cancellationToken);
        var (charges, _) = await payments.ListForMemberAsync(memberId, 0, IBillingPaymentsRepository.MaxExport, cancellationToken);
        return subs.Count == 0 && charges.Count == 0
            ? null
            : new BillingDataExport([.. subs.Select(BillingMapper.ToResponse)], [.. charges.Select(BillingMapper.ToResponse)]);
    }

    public async Task EraseAsync(string memberId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var subscription in await subscriptions.FindForMemberAsync(memberId, Open, cancellationToken))
        {
            if (subscription.MpPreapprovalId is { } id
                && await gateway.GetPreapprovalAsync(id, cancellationToken) is { Status: not PreapprovalStatus.Cancelled })
            {
                await gateway.UpdatePreapprovalStatusAsync(id, PreapprovalStatus.Cancelled, cancellationToken);
            }

            await subscriptions.TryUpdateAsync(
                subscription.PublicId,
                subscription.Version,
                Builders<BillingSubscriptionDocument>.Update
                    .Set(s => s.Status, BillingSubscriptionStatus.Cancelled)
                    .Set(s => s.AccessUntil, now)
                    .Set(s => s.PausedUntil, null),
                now,
                null,
                cancellationToken);
        }

        await subscriptions.AnonymizeMemberAsync(memberId, now, cancellationToken);
        await payments.AnonymizeMemberAsync(memberId, now, cancellationToken);
        LogErased(logger, memberId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Billing data erased: preapprovals cancelled, records anonymized; MemberId={MemberId}")]
    private static partial void LogErased(ILogger logger, string memberId);
}

/// <summary>
/// Local seed (Fake mode only): the demo accounts with a plan (socio, comercio, premium) get an active subscription in the fake Mercado Pago,
/// with one approved charge, so pause, resume and cancel work right away; members carries their state from its own contributor.
/// </summary>
internal sealed class BillingSeedContributor(
    IBillingSubscriptionsRepository subscriptions,
    IMercadoPagoGateway gateway,
    IPlanCatalog plans,
    IMongoUnitOfWork unitOfWork,
    IBillingPaymentsRepository payments,
    IOptions<MercadoPagoOptions> options) : ISeedContributor
{
    private static readonly BillingSubscriptionStatus[] Live =
        [BillingSubscriptionStatus.Active, BillingSubscriptionStatus.PastDue, BillingSubscriptionStatus.Paused];

    private static readonly (DemoAccount Account, PlanCode Plan)[] Demo =
        [(DemoAccounts.Socio, PlanCode.Customer), (DemoAccounts.Comercio, PlanCode.Business), (DemoAccounts.Premium, PlanCode.Premium)];

    public string Name => "billing";

    public int Order => SeedOrder.Billing;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.Value.IsFake)
        {
            return 0;
        }

        var created = 0;
        foreach (var (account, plan) in Demo)
        {
            if (context.GetId(DemoAccounts.MemberKey(account)) is not { } memberId
                || (await subscriptions.FindForMemberAsync(memberId, Live, cancellationToken)).Count > 0
                || await plans.GetAsync(plan, cancellationToken) is not { } terms)
            {
                continue;
            }

            await SeedActiveAsync(memberId, account, terms, context.Now, cancellationToken);
            created++;
        }

        return created;
    }

    private async Task SeedActiveAsync(string memberId, DemoAccount account, PlanInfo terms, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var checkoutId = Guid.CreateVersion7(now).ToString();
        var preapproval = await gateway.CreatePreapprovalAsync(
            new PreapprovalRequest(checkoutId, $"Club Libertador – {terms.DisplayName}", account.Email, string.Empty, terms.PriceArs, now),
            checkoutId,
            cancellationToken);
        await gateway.UpdatePreapprovalStatusAsync(preapproval.Id, PreapprovalStatus.Authorized, cancellationToken);

        var paidThrough = BusinessTime.AddMonths(now, 1).UtcDateTime;
        await subscriptions.InsertAsync(
            new BillingSubscriptionDocument
            {
                PublicId = checkoutId,
                MemberId = memberId,
                Plan = terms.Code,
                AmountArs = terms.PriceArs,
                MpPreapprovalId = preapproval.Id,
                Status = BillingSubscriptionStatus.Active,
                PaidThrough = paidThrough,
                NextPaymentDate = paidThrough,
                CreatedAt = now.UtcDateTime,
                UpdatedAt = now.UtcDateTime,
            },
            cancellationToken);
        await unitOfWork.RunAsync(
            session => payments.UpsertAsync(
                new BillingPaymentDocument
                {
                    PublicId = Guid.CreateVersion7(now).ToString(),
                    MemberId = memberId,
                    SubscriptionId = checkoutId,
                    MpPaymentId = $"seed-{checkoutId}",
                    Plan = terms.Code,
                    AmountArs = terms.PriceArs,
                    Status = BillingPaymentStatus.Approved,
                    PaidAt = now.UtcDateTime,
                    CreatedAt = now.UtcDateTime,
                    UpdatedAt = now.UtcDateTime,
                },
                session,
                cancellationToken),
            cancellationToken);
    }
}
