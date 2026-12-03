using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ClubLibertador.Api.Modules.Catalog.Features.Discovery;

/// <summary>A promotion card: <see cref="Description"/> is cut to 160 characters, <see cref="ImageUrl"/> is 600 px wide.</summary>
public sealed record PromotionSummary(
    string Id,
    string Title,
    string Description,
    string? ImageUrl,
    string BusinessId,
    string BusinessName,
    string CategoryId,
    string CategoryName,
    DateTimeOffset ExpiresAt);

/// <summary>A promotion's page: the full description, a 1200 px image and the business's contact data.</summary>
public sealed record PromotionDetail(
    string Id,
    string Title,
    string Description,
    string? ImageUrl,
    string BusinessId,
    string BusinessName,
    string CategoryId,
    string CategoryName,
    DateTimeOffset ExpiresAt,
    string BusinessAddress,
    string BusinessPhone,
    IReadOnlyDictionary<string, string> BusinessHours,
    long ViewCount,
    RedemptionLimit RedemptionLimit);

/// <summary>The feed's filters: a category and a search text (promotion title or business name, ignoring case and accents).</summary>
public sealed class FeedQuery
{
    [FromQuery(Name = "categoryId")]
    public string? CategoryId { get; init; }

    [FromQuery(Name = "q")]
    public string? Q { get; init; }
}

internal sealed class FeedQueryValidator : AbstractValidator<FeedQuery>
{
    public const int CategoryIdMaxLength = 64;
    public const int QueryMaxLength = 100;

    public FeedQueryValidator()
    {
        RuleFor(q => q.CategoryId).MaximumLength(CategoryIdMaxLength);
        RuleFor(q => q.Q).MaximumLength(QueryMaxLength);
    }
}

/// <summary><c>discovery_search_total</c>: feed requests with a search text.</summary>
internal sealed class DiscoveryMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _searches = meter.Meter.CreateCounter<long>(
        "club_api.discovery.search", description: "Promotion feed requests with a search text");

    public void Searched() => _searches.Add(1);
}

/// <summary>
/// The member's promotion feed and detail (spec 15): only visible promotions (the single rule of spec 14), newest first, filtered by category
/// and an escaped, length-limited search over title and business name; the detail counts a view.
/// </summary>
internal sealed partial class DiscoveryService(
    IPromotionsRepository promotions, IImageStorage storage, DiscoveryMetrics metrics, TimeProvider timeProvider, ILogger<DiscoveryService> logger)
{
    public const int SummaryDescriptionLength = 160;

    public async Task<(IReadOnlyList<PromotionSummary> Items, long Total)> ListAsync(
        FeedQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        var search = NormalizeQuery(query.Q);
        if (search is not null)
        {
            metrics.Searched();
        }

        var filter = new FeedFilter(
            timeProvider.GetUtcNow().UtcDateTime, string.IsNullOrWhiteSpace(query.CategoryId) ? null : query.CategoryId.Trim(), search);
        var (items, total) = await promotions.ListVisibleAsync(filter, page.Offset, page.Limit, cancellationToken);
        return ([.. items.Select(ToSummary)], total);
    }

    public async Task<PromotionDetail> GetAsync(string promotionId, CancellationToken cancellationToken)
    {
        var promotion = await promotions.FindVisibleAsync(promotionId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken)
            ?? throw new NotFoundException(PromotionErrorCodes.NotFound, "The promotion doesn't exist or isn't available.");
        try
        {
            await promotions.IncrementViewsAsync(promotion.PublicId, cancellationToken);
            promotion.ViewCount++;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogViewNotCounted(logger, exception, promotion.PublicId);
        }

        var business = promotion.Business;
        return new PromotionDetail(
            promotion.PublicId,
            promotion.Title,
            promotion.Description,
            ImageUrl(promotion, ImageRules.DetailWidth),
            promotion.BusinessId,
            business.Name,
            business.CategoryId,
            business.CategoryName,
            PromotionsService.Utc(promotion.ExpiresAt),
            business.Address,
            business.Phone,
            business.Hours,
            promotion.ViewCount,
            promotion.RedemptionLimit);
    }

    /// <summary>Lowercase, accents removed, trimmed, inner spaces collapsed; <c>null</c> when nothing is left.</summary>
    public static string? NormalizeQuery(string? q)
    {
        var normalized = Spaces().Replace(SearchKey.Normalize(q), " ").Trim();
        return normalized.Length == 0 ? null : normalized;
    }

    private PromotionSummary ToSummary(PromotionDocument promotion) => new(
        promotion.PublicId,
        promotion.Title,
        promotion.Description.Length <= SummaryDescriptionLength ? promotion.Description : promotion.Description[..SummaryDescriptionLength],
        ImageUrl(promotion, ImageRules.CardWidth),
        promotion.BusinessId,
        promotion.Business.Name,
        promotion.Business.CategoryId,
        promotion.Business.CategoryName,
        PromotionsService.Utc(promotion.ExpiresAt));

    private string? ImageUrl(PromotionDocument promotion, int width) =>
        promotion.Image is { } image ? storage.DeliveryUrl(image.StorageId, width) : null;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [LoggerMessage(Level = LogLevel.Warning, Message = "A promotion view wasn't counted; PromotionId={PromotionId}")]
    private static partial void LogViewNotCounted(ILogger logger, Exception exception, string promotionId);
}

/// <summary><c>/api/v1/promotions</c>: what entitled members (or admins) browse; hidden promotions answer 404.</summary>
internal static class DiscoveryEndpoints
{
    public const string Path = "/api/v1/promotions";
    public static readonly PagingOptions Paging = new(DefaultLimit: 20, MaxLimit: 50);

    public static IEndpointRouteBuilder MapDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Path)
            .WithTags("Discovery")
            .RequireAuthorization(Policies.Subscriber)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        group.MapGet(string.Empty, ListAsync)
            .WithName("listPromotions")
            .WithSummary("Lists the visible promotions, newest first, by category and search text (title or business name, accents ignored)")
            .WithPaging(Paging)
            .Validate<FeedQuery>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        group.MapGet("/{promotionId}", GetAsync)
            .WithName("getPromotion")
            .WithSummary("Returns a visible promotion with its business's contact data, and counts the view")
            .ProducesErrors(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Ok<ApiResponse<IReadOnlyList<PromotionSummary>>>> ListAsync(
        [AsParameters] FeedQuery query, PageRequest page, HttpRequest request, DiscoveryService service, CancellationToken cancellationToken)
    {
        var (items, total) = await service.ListAsync(query, page, cancellationToken);
        return TypedResults.Ok(ApiResponse.Page(items, page.Offset, page.Limit, total, request));
    }

    private static async Task<Ok<ApiResponse<PromotionDetail>>> GetAsync(
        string promotionId, DiscoveryService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(promotionId, cancellationToken)));
}
