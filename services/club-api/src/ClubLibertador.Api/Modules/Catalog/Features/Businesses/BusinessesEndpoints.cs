using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Catalog.Features.Businesses;

/// <summary><c>/api/v1/businesses/me</c>: the caller's own business only, so another owner's business is never reachable.</summary>
internal static class BusinessesEndpoints
{
    public const string Path = "/api/v1/businesses";
    public const string MinePath = Path + "/me";

    public static IEndpointRouteBuilder MapBusinessesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Path)
            .WithTags("Businesses")
            .RequireAuthorization(Policies.Member)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        group.MapPost(string.Empty, RegisterAsync)
            .WithName("registerBusiness")
            .WithSummary("Registers the caller's business (one per owner; BUSINESS or PREMIUM plan)")
            .RequireAuthorization(Policies.Business)
            .Validate<BusinessRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/me", GetMineAsync)
            .WithName("getMyBusiness")
            .WithSummary("Returns the caller's business and whether members can see it now")
            .ProducesErrors(StatusCodes.Status404NotFound);

        group.MapPut("/me", UpdateMineAsync)
            .WithName("updateMyBusiness")
            .WithSummary("Edits the caller's business profile")
            .RequireAuthorization(Policies.Business)
            .Validate<BusinessRequest>()
            .ProducesErrors(
                StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Created<ApiResponse<BusinessResponse>>> RegisterAsync(
        BusinessRequest request, ICurrentUser user, BusinessesService service, CancellationToken cancellationToken)
    {
        var business = await service.RegisterAsync(user.MemberId!, request, cancellationToken);
        return TypedResults.Created(MinePath, ApiResponse.Of(business));
    }

    private static async Task<Ok<ApiResponse<BusinessResponse>>> GetMineAsync(
        ICurrentUser user, BusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetMineAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<BusinessResponse>>> UpdateMineAsync(
        BusinessRequest request, ICurrentUser user, BusinessesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.UpdateMineAsync(user.MemberId!, request, cancellationToken)));
}
