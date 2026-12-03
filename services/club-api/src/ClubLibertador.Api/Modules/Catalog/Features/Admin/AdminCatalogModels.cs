using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace ClubLibertador.Api.Modules.Catalog.Features.Admin;

/// <summary>
/// A business as admins see it (spec 16): the owner's view plus its owner, the owner's business plan end (<c>9999-12-31T23:59:59.999Z</c>
/// while a paid subscription runs, <c>null</c> without a plan) and the suspension.
/// </summary>
public sealed record AdminBusinessResponse(
    string Id,
    string Name,
    string CategoryId,
    string CategoryName,
    string Address,
    string Phone,
    IReadOnlyDictionary<string, string> Hours,
    BusinessStatus Status,
    bool Visible,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string OwnerMemberId,
    DateTimeOffset? OwnerBusinessPlanUntil,
    string? SuspendedReason,
    DateTimeOffset? SuspendedAt);

/// <summary>A promotion as admins see it (spec 16): the owner's view plus its business.</summary>
public sealed record AdminPromotionResponse(
    string Id,
    string Title,
    string Description,
    string? ImageUrl,
    DateTimeOffset ExpiresAt,
    PromotionStatus Status,
    long ViewCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool LastEditedByAdmin,
    string BusinessId,
    string BusinessName,
    RedemptionLimit RedemptionLimit);

public sealed record CatalogStatsResponse(long TotalBusinesses, long VisibleBusinesses, long SuspendedBusinesses, long VisiblePromotions);

/// <summary>Filters of <c>GET /admin/businesses</c>: name prefix (case and accent insensitive) and status.</summary>
public sealed record AdminBusinessSearch([FromQuery(Name = "q")] string? Q, [FromQuery(Name = "status")] string? Status);

/// <summary>Filters of <c>GET /admin/promotions</c>: status as the owner sees it (an active one past its expiry is <c>ENDED</c>) and business.</summary>
public sealed record AdminPromotionSearch([FromQuery(Name = "status")] string? Status, [FromQuery(Name = "businessId")] string? BusinessId);

public sealed record SuspendBusinessRequest(string? Reason);

/// <summary>A promotion an admin publishes for a business; the same content rules as the owner's (one active per business).</summary>
public sealed record AdminPromotionCreateRequest(
    string? BusinessId, string? Title, string? Description, DateTimeOffset? ExpiresAt, string? RedemptionLimit = null)
    : IPromotionContent;

internal static class AdminCatalogLimits
{
    public const int MaxQueryLength = 100;
    public const int IdMaxLength = 64;
}

internal sealed class AdminBusinessSearchValidator : AbstractValidator<AdminBusinessSearch>
{
    private static readonly string[] Statuses = [.. Enum.GetValues<BusinessStatus>().Select(UpperSnakeNames.Of)];

    public AdminBusinessSearchValidator()
    {
        RuleFor(s => s.Q).MaximumLength(AdminCatalogLimits.MaxQueryLength);
        RuleFor(s => s.Status)
            .Must(status => status is null || Statuses.Contains(status, StringComparer.Ordinal))
            .WithMessage($"status must be one of: {string.Join(", ", Statuses)}");
    }
}

internal sealed class AdminPromotionSearchValidator : AbstractValidator<AdminPromotionSearch>
{
    private static readonly string[] Statuses = [.. Enum.GetValues<PromotionStatus>().Select(UpperSnakeNames.Of)];

    public AdminPromotionSearchValidator()
    {
        RuleFor(s => s.BusinessId).MaximumLength(AdminCatalogLimits.IdMaxLength);
        RuleFor(s => s.Status)
            .Must(status => status is null || Statuses.Contains(status, StringComparer.Ordinal))
            .WithMessage($"status must be one of: {string.Join(", ", Statuses)}");
    }
}

internal sealed class SuspendBusinessRequestValidator : AbstractValidator<SuspendBusinessRequest>
{
    public SuspendBusinessRequestValidator() =>
        RuleFor(r => r.Reason)
            .Must(reason => reason?.Trim().Length is > 0 and <= BusinessDocument.SuspendedReasonMaxLength)
            .WithMessage($"The reason must have 1 to {BusinessDocument.SuspendedReasonMaxLength} characters.");
}

internal sealed class AdminPromotionCreateRequestValidator : PromotionContentValidator<AdminPromotionCreateRequest>
{
    public AdminPromotionCreateRequestValidator(TimeProvider timeProvider)
        : base(timeProvider) =>
        RuleFor(r => r.BusinessId).NotEmpty().MaximumLength(AdminCatalogLimits.IdMaxLength);
}
