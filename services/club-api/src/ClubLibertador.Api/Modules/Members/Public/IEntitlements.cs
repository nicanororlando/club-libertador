namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>What a member may use right now; the single source of the entitlement rule for every module.</summary>
public sealed record MemberEntitlement(string MemberId, bool Entitled, PlanCode? EffectivePlan, bool IsAdmin)
{
    /// <summary>Until when the member holds a BUSINESS or PREMIUM plan (<see cref="DateTime.MaxValue"/> while paying), or <c>null</c> (spec 13).</summary>
    public DateTime? BusinessPlanUntil { get; init; }
}

public interface IEntitlements
{
    /// <summary>The member's current entitlement, or <c>null</c> when there is no such member.</summary>
    Task<MemberEntitlement?> GetAsync(string memberId, CancellationToken cancellationToken);
}
