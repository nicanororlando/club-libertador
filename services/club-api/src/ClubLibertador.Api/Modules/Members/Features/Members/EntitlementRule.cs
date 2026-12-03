using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>Which branch of the entitlement rule holds, and the plan it gives.</summary>
internal readonly record struct EntitlementResult(bool Paid, bool Complimentary, PlanCode? EffectivePlan)
{
    public bool Entitled => Paid || Complimentary;
}

/// <summary>
/// The entitlement rule (spec 07), defined once:
/// <c>entitled = status ∈ {ACTIVE, PAST_DUE} || (status == CANCELLED &amp;&amp; accessUntil &gt; now) || complimentary.until &gt; now</c>;
/// the effective plan is the subscription's when the paid branch holds, else the complimentary one, else none.
/// </summary>
internal static class EntitlementRule
{
    public static EntitlementResult Evaluate(SubscriptionState? subscription, ComplimentaryAccess? complimentary, DateTimeOffset now)
    {
        var nowUtc = now.UtcDateTime;
        var paid = subscription is not null && subscription.Status switch
        {
            SubscriptionStatus.Active or SubscriptionStatus.PastDue => true,
            SubscriptionStatus.Cancelled => subscription.AccessUntil > nowUtc,
            _ => false,
        };
        var comp = complimentary is not null && complimentary.Until > nowUtc;

        PlanCode? plan = paid ? subscription!.Plan : comp ? complimentary!.Plan : null;
        return new EntitlementResult(paid, comp, plan);
    }

    public static EntitlementResult Evaluate(MemberDocument member, DateTimeOffset now) =>
        Evaluate(member.Subscription, member.Complimentary, now);

    /// <summary>The paid branch as a MongoDB filter (for counts and lists).</summary>
    public static FilterDefinition<MemberDocument> PaidFilter(DateTimeOffset now)
    {
        var filter = Builders<MemberDocument>.Filter;
        return filter.In(m => m.Subscription!.Status, [SubscriptionStatus.Active, SubscriptionStatus.PastDue])
            | (filter.Eq(m => m.Subscription!.Status, SubscriptionStatus.Cancelled) & filter.Gt(m => m.Subscription!.AccessUntil, now.UtcDateTime));
    }

    /// <summary>The complimentary branch as a MongoDB filter.</summary>
    public static FilterDefinition<MemberDocument> ComplimentaryFilter(DateTimeOffset now) =>
        Builders<MemberDocument>.Filter.Gt(m => m.Complimentary!.Until, now.UtcDateTime);
}
