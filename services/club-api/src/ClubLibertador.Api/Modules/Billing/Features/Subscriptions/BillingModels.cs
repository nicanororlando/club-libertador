using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>Start a subscription or a plan change.</summary>
public sealed record CheckoutRequest(string? Plan);

/// <summary>Where to send the member to pay: Mercado Pago's checkout (or the local fake one).</summary>
public sealed record CheckoutResponse(string CheckoutId, string CheckoutUrl);

/// <summary>Pause the active subscription for 1 to 12 calendar months.</summary>
public sealed record PauseRequest(int? Months);

/// <summary>The member's subscription as billing sees it.</summary>
public sealed record SubscriptionResponse(
    string Id,
    BillingSubscriptionStatus Status,
    PlanCode Plan,
    int AmountArs,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? PausedUntil,
    DateTimeOffset? PaidThrough,
    DateTimeOffset? AccessUntil,
    DateTimeOffset? NextPaymentDate);

public sealed record PaymentResponse(string Id, int AmountArs, BillingPaymentStatus Status, PlanCode Plan, DateTimeOffset PaidAt);

internal static class BillingErrorCodes
{
    public const string SubscriptionActive = "subscription_active";
    public const string SubscriptionNotActive = "subscription_not_active";
    public const string SubscriptionNotPaused = "subscription_not_paused";
    public const string NoActiveSubscription = "no_active_subscription";
    public const string ConcurrentUpdate = "concurrent_update";
    public const string InvalidSignature = "invalid_signature";
    public const string PreapprovalNotFound = "preapproval_not_found";
    public const string PreapprovalNotPending = "preapproval_not_pending";
}

internal static class BillingLimits
{
    public const int MinPauseMonths = 1;
    public const int MaxPauseMonths = 12;
}

internal sealed class CheckoutRequestValidator : AbstractValidator<CheckoutRequest>
{
    public CheckoutRequestValidator() =>
        RuleFor(r => r.Plan)
            .Must(plan => UpperSnakeNames.TryParse<PlanCode>(plan, out _))
            .WithMessage("The plan must be CUSTOMER, BUSINESS or PREMIUM.");
}

internal sealed class PauseRequestValidator : AbstractValidator<PauseRequest>
{
    public PauseRequestValidator() =>
        RuleFor(r => r.Months).NotNull().InclusiveBetween(BillingLimits.MinPauseMonths, BillingLimits.MaxPauseMonths);
}

internal static class BillingMapper
{
    public static SubscriptionResponse ToResponse(BillingSubscriptionDocument s) => new(
        s.PublicId,
        s.Status,
        s.Plan,
        s.AmountArs,
        Utc(s.TrialEndsAt),
        Utc(s.PausedUntil),
        Utc(s.PaidThrough),
        Utc(s.AccessUntil),
        Utc(s.NextPaymentDate));

    public static PaymentResponse ToResponse(BillingPaymentDocument p) => new(p.PublicId, p.AmountArs, p.Status, p.Plan, Utc(p.PaidAt));

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static DateTimeOffset? Utc(DateTime? value) => value is { } v ? Utc(v) : null;
}
