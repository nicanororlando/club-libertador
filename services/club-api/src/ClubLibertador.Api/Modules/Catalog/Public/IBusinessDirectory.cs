using ClubLibertador.Api.Infrastructure.Outbox;

namespace ClubLibertador.Api.Modules.Catalog.Public;

/// <summary>A business as other modules may show it (spec 13).</summary>
public sealed record BusinessSummary(string BusinessId, string OwnerMemberId, string Name, bool Visible);

/// <summary>How often each member may redeem a promotion (spec 21); <see cref="None"/> by default (DEC-001).</summary>
public enum RedemptionLimit
{
    None,

    /// <summary>Once per member per business day (Buenos Aires).</summary>
    OncePerDay,

    /// <summary>Once per member for the whole promotion.</summary>
    OncePerPromotion,
}

/// <summary>A business's promotion that members can see now (spec 14), for redemption (spec 18) with its limit (spec 21).</summary>
public sealed record VisiblePromotion(string PromotionId, string Title, DateTimeOffset ExpiresAt, RedemptionLimit RedemptionLimit = RedemptionLimit.None);

/// <summary>
/// The business's current promotion as its owner sees it (spec 19): the active one, else the newest ended one, with its views;
/// <see cref="Status"/> is <c>ACTIVE</c> or <c>ENDED</c> (an active one past its expiry is already ended).
/// </summary>
public sealed record BusinessPromotionSummary(string PromotionId, string Title, long ViewCount, string Status);

/// <summary>A business published a new promotion (spec 14); notifications (spec 20) tell the members interested in its category.</summary>
public sealed record PromotionPublished(string PromotionId, string BusinessId, string CategoryId) : IDomainEvent;

public interface IBusinessDirectory
{
    /// <summary>The business when it exists and is visible now (active, and its owner holds a business plan), else <c>null</c>.</summary>
    Task<BusinessSummary?> GetVisibleAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>The member's business, visible or not, or <c>null</c> when they have none.</summary>
    Task<BusinessSummary?> GetByOwnerAsync(string memberId, CancellationToken cancellationToken);

    /// <summary>
    /// The business's promotion when members can see it now (active, not expired, business not suspended, owner's business plan running),
    /// else <c>null</c>.
    /// </summary>
    Task<VisiblePromotion?> GetVisiblePromotionAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>The business's active promotion, else its newest ended one, with views (spec 19); <c>null</c> when it has none.</summary>
    Task<BusinessPromotionSummary?> GetCurrentPromotionAsync(string businessId, CancellationToken cancellationToken);
}
