using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Members.Features.Admin;

internal static class AdminMembersEndpoints
{
    private static readonly PagingOptions MembersPaging = new(
        DefaultLimit: 20,
        MaxLimit: 100,
        SortFields: [AdminMembersQueries.SortCreatedAt, AdminMembersQueries.SortEmail],
        DefaultSort: "-" + AdminMembersQueries.SortCreatedAt);

    public static IEndpointRouteBuilder MapAdminMembersEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin")
            .WithTags("Admin members")
            .RequireAuthorization(Policies.Admin)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        var members = admin.MapGroup("/members");

        members.MapGet(string.Empty, ListAsync)
            .WithName("listAdminMembers")
            .WithSummary("Lists members: prefix search on name or email (case and accent insensitive), status filter, paging")
            .WithPaging(MembersPaging)
            .Validate<AdminMemberSearch>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        members.MapGet("/{memberId}", GetAsync)
            .WithName("getAdminMember")
            .WithSummary("Returns one member with subscription and complimentary access")
            .ProducesErrors(StatusCodes.Status404NotFound);

        members.MapPost("/{memberId}/complimentary", GrantComplimentaryAsync)
            .WithName("grantComplimentaryAccess")
            .WithSummary("Grants or extends complimentary access by 1–24 calendar months of a plan")
            .Validate<ComplimentaryRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        members.MapDelete("/{memberId}/complimentary", EndComplimentaryAsync)
            .WithName("endComplimentaryAccess")
            .WithSummary("Ends the member's complimentary access")
            .ProducesErrors(StatusCodes.Status404NotFound);

        members.MapPut("/{memberId}/roles/admin", GrantAdminAsync)
            .WithName("grantAdminRole")
            .WithSummary("Makes the member an admin (Auth0 then requires MFA at their next sign-in)")
            .ProducesErrors(StatusCodes.Status404NotFound);

        members.MapDelete("/{memberId}/roles/admin", RevokeAdminAsync)
            .WithName("revokeAdminRole")
            .WithSummary("Removes the member's admin role; applies on their next request")
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        admin.MapGet("/stats/members", GetStatsAsync)
            .WithName("getMemberStats")
            .WithSummary("Counts all, entitled, paying and complimentary members");

        return app;
    }

    private static async Task<Ok<ApiResponse<IReadOnlyList<AdminMemberSummary>>>> ListAsync(
        [AsParameters] AdminMemberSearch search,
        PageRequest page,
        AdminMembersQueries queries,
        TimeProvider timeProvider,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (items, total) = await queries.SearchAsync(search, page, now, cancellationToken);
        var summaries = items.Select(member => AdminMemberMapper.ToSummary(member, now)).ToList();
        return TypedResults.Ok(ApiResponse.Page<AdminMemberSummary>(summaries, page.Offset, page.Limit, total, request));
    }

    private static async Task<Ok<ApiResponse<AdminMemberDetail>>> GetAsync(
        string memberId, AdminMembersService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(memberId, cancellationToken)));

    private static async Task<Ok<ApiResponse<AdminMemberDetail>>> GrantComplimentaryAsync(
        string memberId, ComplimentaryRequest request, ICurrentUser user, AdminMembersService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GrantComplimentaryAsync(memberId, request, user.MemberId!, cancellationToken)));

    private static async Task<NoContent> EndComplimentaryAsync(
        string memberId, ICurrentUser user, AdminMembersService service, CancellationToken cancellationToken)
    {
        await service.EndComplimentaryAsync(memberId, user.MemberId!, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> GrantAdminAsync(
        string memberId, ICurrentUser user, AdminMembersService service, CancellationToken cancellationToken)
    {
        await service.SetAdminAsync(memberId, isAdmin: true, user.MemberId!, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RevokeAdminAsync(
        string memberId, ICurrentUser user, AdminMembersService service, CancellationToken cancellationToken)
    {
        await service.SetAdminAsync(memberId, isAdmin: false, user.MemberId!, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<ApiResponse<MemberStatsResponse>>> GetStatsAsync(
        AdminMembersQueries queries, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await queries.StatsAsync(timeProvider.GetUtcNow(), cancellationToken)));

}
