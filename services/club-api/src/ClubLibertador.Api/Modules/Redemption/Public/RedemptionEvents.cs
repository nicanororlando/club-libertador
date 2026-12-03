using ClubLibertador.Api.Infrastructure.Outbox;

namespace ClubLibertador.Api.Modules.Redemption.Public;

/// <summary>A counter device recorded a redemption (spec 18); carries ids only.</summary>
public sealed record RedemptionRecorded(string RedemptionId, string BusinessId, string PromotionId) : IDomainEvent;
