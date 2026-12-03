using ClubLibertador.Api.Infrastructure.Outbox;

namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>
/// A billing fact the members module applies to the member's <c>subscription</c> (spec 09). Billing publishes them through the outbox;
/// <see cref="OccurredAt"/> then <see cref="Sequence"/> order one member's events, so an older event never overwrites a newer state.
/// </summary>
public interface IBillingEvent : IDomainEvent
{
    string MemberId { get; }

    PlanCode Plan { get; }

    DateTime OccurredAt { get; }

    long Sequence { get; }
}

/// <summary>The subscription is authorized: <c>ACTIVE</c>, with the trial end when it started with free months (then <c>trialUsed</c>).</summary>
public sealed record SubscriptionActivated(
    string MemberId, PlanCode Plan, DateTime? TrialEndsAt, DateTime? PaidThrough, DateTime OccurredAt, long Sequence) : IBillingEvent;

public sealed record SubscriptionPaused(string MemberId, PlanCode Plan, DateTime PausedUntil, DateTime OccurredAt, long Sequence) : IBillingEvent;

public sealed record SubscriptionResumed(string MemberId, PlanCode Plan, DateTime OccurredAt, long Sequence) : IBillingEvent;

/// <summary>A charge was approved; access is paid until <see cref="PaidThrough"/>.</summary>
public sealed record PaymentSucceeded(string MemberId, PlanCode Plan, DateTime PaidThrough, DateTime OccurredAt, long Sequence) : IBillingEvent;

/// <summary>A charge was rejected: <c>PAST_DUE</c> until a later payment succeeds or Mercado Pago cancels.</summary>
public sealed record PaymentFailed(string MemberId, PlanCode Plan, DateTime OccurredAt, long Sequence) : IBillingEvent;

/// <summary>Cancelled; the member keeps access until <see cref="AccessUntil"/> (what was paid or the trial already granted).</summary>
public sealed record SubscriptionCancelled(string MemberId, PlanCode Plan, DateTime AccessUntil, DateTime OccurredAt, long Sequence) : IBillingEvent;

/// <summary>
/// Until when the member holds a BUSINESS or PREMIUM plan changed (spec 13): <see cref="DateTime.MaxValue"/> while a paid subscription is
/// active, a date for cancelled or complimentary access, <c>null</c> without one. Consumers compare it with "now" on every read.
/// </summary>
public sealed record BusinessEntitlementChanged(string MemberId, DateTime? BusinessPlanUntil) : IDomainEvent;
