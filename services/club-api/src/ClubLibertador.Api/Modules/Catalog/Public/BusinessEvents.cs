using ClubLibertador.Api.Infrastructure.Outbox;

namespace ClubLibertador.Api.Modules.Catalog.Public;

/// <summary>An admin suspended the business (spec 16): its promotion is hidden; redemption revokes its counter devices (spec 18).</summary>
public sealed record BusinessSuspended(string BusinessId) : IDomainEvent;

/// <summary>An admin reactivated a suspended business (spec 16); its promotion is visible again while the owner's plan runs.</summary>
public sealed record BusinessActivated(string BusinessId) : IDomainEvent;
