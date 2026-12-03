using ClubLibertador.Api.Modules.Members.Public;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>The members module's public read side: entitlements and member summaries for other modules.</summary>
internal sealed class MemberDirectory(IMembersRepository members, TimeProvider timeProvider) : IEntitlements, IMemberDirectory
{
    async Task<MemberEntitlement?> IEntitlements.GetAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, cancellationToken);
        if (member is null)
        {
            return null;
        }

        var entitlement = EntitlementRule.Evaluate(member, timeProvider.GetUtcNow());
        return new MemberEntitlement(member.PublicId, entitlement.Entitled, entitlement.EffectivePlan, member.IsAdmin)
        {
            BusinessPlanUntil = BusinessPlanRule.Compute(member),
        };
    }

    public async Task<MemberBillingProfile?> GetBillingProfileAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, cancellationToken);
        return member is null || member.DeletionRequestedAt is not null
            ? null
            : new MemberBillingProfile(member.PublicId, member.Email, member.DisplayName, member.TrialUsed);
    }

    async Task<MemberSummary?> IMemberDirectory.GetAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, cancellationToken);
        return member is null ? null : ToSummary(member, timeProvider.GetUtcNow());
    }

    public async Task<IReadOnlyList<MemberSummary>> GetManyAsync(IReadOnlyCollection<string> memberIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        if (memberIds.Count > IMemberDirectory.MaxBatch)
        {
            throw new ArgumentException($"At most {IMemberDirectory.MaxBatch} member ids per call.", nameof(memberIds));
        }

        var now = timeProvider.GetUtcNow();
        var found = await members.FindManyAsync([.. memberIds.Distinct(StringComparer.Ordinal)], cancellationToken);
        return [.. found.Select(member => ToSummary(member, now))];
    }

    private static MemberSummary ToSummary(MemberDocument member, DateTimeOffset now)
    {
        var entitlement = EntitlementRule.Evaluate(member, now);
        return new MemberSummary(member.PublicId, member.Email, member.DisplayName, entitlement.EffectivePlan, entitlement.Entitled);
    }
}
