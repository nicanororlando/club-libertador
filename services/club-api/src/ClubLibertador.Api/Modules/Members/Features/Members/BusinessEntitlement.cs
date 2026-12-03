using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>
/// Until when a member holds a BUSINESS or PREMIUM plan (spec 13): the latest end among the entitlement branches with such a plan — paid
/// <c>ACTIVE</c>/<c>PAST_DUE</c> → open-ended (<see cref="DateTime.MaxValue"/>), paid <c>CANCELLED</c> → <c>accessUntil</c>, complimentary →
/// <c>until</c>; none → <c>null</c>. Not filtered by "now": consumers compare the date with the current time on every read.
/// </summary>
internal static class BusinessPlanRule
{
    public static DateTime? Compute(SubscriptionState? subscription, ComplimentaryAccess? complimentary)
    {
        DateTime? until = null;
        if (subscription is not null && IsBusinessPlan(subscription.Plan))
        {
            until = subscription.Status switch
            {
                SubscriptionStatus.Active or SubscriptionStatus.PastDue => DateTime.MaxValue,
                SubscriptionStatus.Cancelled => subscription.AccessUntil,
                _ => null,
            };
        }

        if (complimentary is not null && IsBusinessPlan(complimentary.Plan) && (until is null || complimentary.Until > until))
        {
            until = complimentary.Until;
        }

        return until;
    }

    public static DateTime? Compute(MemberDocument member) => Compute(member.Subscription, member.Complimentary);

    public static bool IsBusinessPlan(PlanCode plan) => plan is PlanCode.Business or PlanCode.Premium;
}

/// <summary>
/// Recomputes <see cref="MemberDocument.BusinessPlanUntil"/> inside the caller's transaction and publishes
/// <see cref="BusinessEntitlementChanged"/> only when the value changed (after billing events, complimentary grants and ends).
/// </summary>
internal sealed class BusinessEntitlementSync(IMembersRepository members, IOutbox outbox)
{
    /// <summary>Returns whether the value changed (and the event was published).</summary>
    public async Task<bool> SyncAsync(string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, session, cancellationToken);
        if (member is null || member.DeletionRequestedAt is not null)
        {
            return false;
        }

        var until = BusinessPlanRule.Compute(member);
        if (until == member.BusinessPlanUntil)
        {
            return false;
        }

        await members.SetBusinessPlanUntilAsync(memberId, until, now, session, cancellationToken);
        await outbox.AddAsync(new BusinessEntitlementChanged(memberId, until), session, cancellationToken);
        return true;
    }
}
