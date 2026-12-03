using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary><c>/api/v1/businesses/me/promotion</c>: the caller's own business's promotion only, so another business's is never reachable.</summary>
internal static class PromotionsEndpoints
{
    public const string Path = BusinessesEndpoints.MinePath + "/promotion";
    public const string ImageUploadsPath = Path + "/image-uploads";
    public const string ImagePath = Path + "/image";

    public static IEndpointRouteBuilder MapPromotionsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Path)
            .WithTags("Promotions")
            .RequireAuthorization(Policies.Business)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests);

        group.MapGet(string.Empty, GetAsync)
            .WithName("getMyPromotion")
            .WithSummary("Returns the business's active promotion, or its most recent ended one");

        group.MapPost(string.Empty, CreateAsync)
            .WithName("createMyPromotion")
            .WithSummary("Publishes the business's promotion (one active per business, on every plan)")
            .Validate<PromotionRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        group.MapPut(string.Empty, UpdateAsync)
            .WithName("updateMyPromotion")
            .WithSummary("Edits the business's active promotion")
            .Validate<PromotionRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        group.MapDelete(string.Empty, DeleteAsync)
            .WithName("deleteMyPromotion")
            .WithSummary("Deletes the business's active promotion and its image")
            .ProducesErrors(StatusCodes.Status409Conflict);

        group.MapPost("/image-uploads", CreateUploadAsync)
            .WithName("createMyPromotionImageUpload")
            .WithSummary("Issues a signed ticket to upload the promotion's image directly to the image storage (10 minutes, single use)")
            .RequireRateLimit(RateLimitPolicies.ImageUploads)
            .ProducesErrors(StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        group.MapPut("/image", ConfirmImageAsync)
            .WithName("confirmMyPromotionImage")
            .WithSummary("Attaches the uploaded image after checking it (JPEG, PNG or WebP, up to 5 MB, at least 800 px wide, 16:9)")
            .Validate<PromotionImageRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Ok<ApiResponse<OwnPromotionResponse>>> GetAsync(
        ICurrentUser user, PromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetMineAsync(user.MemberId!, cancellationToken)));

    private static async Task<Created<ApiResponse<OwnPromotionResponse>>> CreateAsync(
        PromotionRequest request, ICurrentUser user, PromotionsService service, CancellationToken cancellationToken)
    {
        var promotion = await service.CreateAsync(user.MemberId!, request, cancellationToken);
        return TypedResults.Created(Path, ApiResponse.Of(promotion));
    }

    private static async Task<Ok<ApiResponse<OwnPromotionResponse>>> UpdateAsync(
        PromotionRequest request, ICurrentUser user, PromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.UpdateAsync(user.MemberId!, request, cancellationToken)));

    private static async Task<NoContent> DeleteAsync(ICurrentUser user, PromotionsService service, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(user.MemberId!, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<ApiResponse<UploadTicket>>> CreateUploadAsync(
        ICurrentUser user, PromotionsService service, CancellationToken cancellationToken)
    {
        var ticket = await service.CreateUploadTicketAsync(user.MemberId!, cancellationToken);
        return TypedResults.Created(ImagePath, ApiResponse.Of(ticket));
    }

    private static async Task<Ok<ApiResponse<PromotionImageResponse>>> ConfirmImageAsync(
        PromotionImageRequest request, ICurrentUser user, PromotionsService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.ConfirmImageAsync(user.MemberId!, request.StorageId!, cancellationToken)));
}
