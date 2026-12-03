namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>A plan's commercial terms, for billing (spec 09).</summary>
public sealed record PlanInfo(PlanCode Code, string DisplayName, int PriceArs, int FreeMonths, bool Active);

public interface IPlanCatalog
{
    /// <summary>The plan, also when it is no longer offered (<see cref="PlanInfo.Active"/> false), or <c>null</c> if it was never seeded.</summary>
    Task<PlanInfo?> GetAsync(PlanCode code, CancellationToken cancellationToken);
}
