using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Catalog.Features.Admin;

/// <summary><c>/api/v1/admin/businesses</c>, <c>/api/v1/admin/promotions</c> and the catalog stats (spec 16); policy <c>Admin</c>.</summary>
internal static class AdminCatalogEndpoints
{
    public const string BusinessesPath = "/api/v1/admin/businesses";
    public const string PromotionsPath = "/api/v1/admin/promotions";
    public const string StatsPath = "/api/v1/admin/stats/catalog";

    private static readonly PagingOptions BusinessesPaging = new(
        DefaultLimit: 20,
        MaxLimit: 100,
        SortFields: [AdminCatalogQueries.SortCreatedAt, AdminCatalogQueries.SortName],
        DefaultSort: "-" + AdminCatalogQueries.SortCreatedAt);

    private static readonly PagingOptions PromotionsPaging = new(
        DefaultLimit: 20,
        MaxLimit: 100,
        SortFields: [AdminCatalogQueries.SortCreatedAt],
        DefaultSort: "-" + AdminCatalogQueries.SortCreatedAt);

    public static IEndpointRouteBuilder MapAdminCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin")
            .WithTags("Admin catalog")
            .RequireAuthorization(Policies.Admin)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        MapBusinesses(admin.MapGroup("/businesses"));
        MapPromotions(admin.MapGroup("/promotions"));

        admin.MapGet("/stats/catalog", GetStatsAsync)
            .WithName("getCatalogStats")
            .WithSummary("Counts all, visible and suspended businesses, and visible promotions");
        return app;
    }

    private static void MapBusinesses(RouteGroupBuilder businesses)
    {
        businesses.MapGet(string.Empty, ListBusinessesAsync)
            .WithName("listAdminBusinesses")
            .WithSummary("Lists businesses: name prefix search (case and accent insensitive), status filter, paging")
            .WithPaging(BusinessesPaging)
            .Validate<AdminBusinessSearch>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        businesses.MapGet("/{businessId}", GetBusinessAsync)
            .WithName("getAdminBusiness")
            .WithSummary("Returns one business with its owner, the owner's business plan end and the suspension")
            .ProducesErrors(StatusCodes.Status404NotFound);

        businesses.MapPut("/{businessId}", UpdateBusinessAsync)
            .WithName("updateAdminBusiness")
            .WithSummary("Edits a business's profile (also while suspended)")
            .Validate<BusinessRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        businesses.MapPost("/{businessId}/suspend", SuspendAsync)
            .WithName("suspendBusiness")
            .WithSummary("Suspends a business: its promotion leaves the feed at once and the owner can't edit until reactivated")
            .Validate<SuspendBusinessRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        businesses.MapPost("/{businessId}/activate", ActivateAsync)
            .WithName("activateBusiness")
            .WithSummary("Reactivates a suspended business; its promotion is visible again while the owner's business plan runs")
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);
    }

    private static void MapPromotions(RouteGroupBuilder promotions)
    {
        promotions.MapGet(string.Empty, ListPromotionsAsync)
            .WithName("listAdminPromotions")
            .WithSummary("Lists promotions of every business: status and business filters, newest first, paging")
            .WithPaging(PromotionsPaging)
            .Validate<AdminPromotionSearch>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        promotions.MapPost(string.Empty, CreatePromotionAsync)
            .WithName("createAdminPromotion")
            .WithSummary("Publishes a promotion on behalf of a business (still one active per business)")
            .Validate<AdminPromotionCreateRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        promotions.MapGet("/{promotionId}", GetPromotionAsync)
            .WithName("getAdminPromotion")
            .WithSummary("Returns one promotion with its business")
            .ProducesErrors(StatusCodes.Status404NotFound);

        promotions.MapPut("/{promotionId}", UpdatePromotionAsync)
            .WithName("updateAdminPromotion")
            .WithSummary("Edits an active promotion; the owner sees it as edited by the administration")
            .Validate<PromotionRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        promotions.MapDelete("/{promotionId}", DeletePromotionAsync)
            .WithName("deleteAdminPromotion")
            .WithSummary("Deletes a promotion and its image")
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        promotions.MapPost("/{promotionId}/image-uploads", CreateUploadAsync)
            .WithName("createAdminPromotionImageUpload")
            .WithSummary("Issues a signed ticket to upload an active promotion's image directly to the image storage (10 minutes, single use)")
            .RequireRateLimit(RateLimitPolicies.ImageUploads)
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        promotions.MapPut("/{promotionId}/image", ConfirmImageAsync)
            .WithName("confirmAdminPromotionImage")
            .WithSummary("Attaches the uploaded image after checking it (JPEG, PNG or WebP, up to 5 MB, at least 800 px wide, 16:9)")
            .Validate<PromotionImageRequest>()
            .ProducesErrors(
                StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<Ok<ApiResponse<IReadOnlyList<AdminBusinessResponse>>>> ListBusinessesAsync(
        [AsParameters] AdminBusinessSearch search,
        PageRequest page,
        AdminCatalogQueries queries,
        ICategoriesRepository categories,
        TimeProvider timeProvider,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var (items, total) = await queries.ListBusinessesAsync(search, page, cancellationToken);
        var names = (await categories.ListAsync(cancellationToken)).ToDictionary(c => c.PublicId, c => c.Name, StringComparer.Ordinal);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var responses = items
            .Select(business => AdminCatalogMapper.ToResponse(business, names.GetValueOrDefault(business.CategoryId, string.Empty), now))
            .ToList();
        return TypedResults.Ok(ApiResponse.Page<AdminBusinessResponse>(responses, page.Offset, page.Limit, total, request));
    }

    private static async Task<Ok<ApiResponse<AdminBusinessResponse>>> GetBusinessAsync(
        string businessId, AdminBusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(businessId, cancellationToken)));

    private static async Task<Ok<ApiResponse<AdminBusinessResponse>>> UpdateBusinessAsync(
        string businessId, BusinessRequest request, ICurrentUser user, AdminBusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.UpdateAsync(businessId, request, user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<AdminBusinessResponse>>> SuspendAsync(
        string businessId, SuspendBusinessRequest request, ICurrentUser user, AdminBusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.SuspendAsync(businessId, request.Reason!, user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<AdminBusinessResponse>>> ActivateAsync(
        string businessId, ICurrentUser user, AdminBusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.ActivateAsync(businessId, user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<IReadOnlyList<AdminPromotionResponse>>>> ListPromotionsAsync(
        [AsParameters] AdminPromotionSearch search,
        PageRequest page,
        AdminCatalogQueries queries,
        AdminPromotionsService service,
        TimeProvider timeProvider,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var (items, total) = await queries.ListPromotionsAsync(search, page, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        var responses = items.Select(service.ToResponse).ToList();
        return TypedResults.Ok(ApiResponse.Page<AdminPromotionResponse>(responses, page.Offset, page.Limit, total, request));
    }

    private static async Task<Created<ApiResponse<AdminPromotionResponse>>> CreatePromotionAsync(
        AdminPromotionCreateRequest request, ICurrentUser user, AdminPromotionsService service, CancellationToken cancellationToken)
    {
        var promotion = await service.CreateAsync(request, user.MemberId!, cancellationToken);
        return TypedResults.Created($"{PromotionsPath}/{promotion.Id}", ApiResponse.Of(promotion));
    }

    private static async Task<Ok<ApiResponse<AdminPromotionResponse>>> GetPromotionAsync(
        string promotionId, AdminPromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(promotionId, cancellationToken)));

    private static async Task<Ok<ApiResponse<AdminPromotionResponse>>> UpdatePromotionAsync(
        string promotionId, PromotionRequest request, ICurrentUser user, AdminPromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.UpdateAsync(promotionId, request, user.MemberId!, cancellationToken)));

    private static async Task<NoContent> DeletePromotionAsync(
        string promotionId, ICurrentUser user, AdminPromotionsService service, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(promotionId, user.MemberId!, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<ApiResponse<UploadTicket>>> CreateUploadAsync(
        string promotionId, ICurrentUser user, AdminPromotionsService service, CancellationToken cancellationToken)
    {
        var ticket = await service.CreateUploadTicketAsync(promotionId, user.MemberId!, cancellationToken);
        return TypedResults.Created($"{PromotionsPath}/{promotionId}/image", ApiResponse.Of(ticket));
    }

    private static async Task<Ok<ApiResponse<PromotionImageResponse>>> ConfirmImageAsync(
        string promotionId, PromotionImageRequest request, ICurrentUser user, AdminPromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.ConfirmImageAsync(promotionId, request.StorageId!, user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<CatalogStatsResponse>>> GetStatsAsync(
        AdminCatalogQueries queries, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await queries.StatsAsync(timeProvider.GetUtcNow().UtcDateTime, cancellationToken)));
}
