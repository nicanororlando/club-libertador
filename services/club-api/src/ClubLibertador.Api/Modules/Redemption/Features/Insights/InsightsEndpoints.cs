using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Redemption.Features.Insights;

/// <summary>
/// Redemption insights (spec 19): the owner's <c>GET /api/v1/businesses/me/analytics</c> (policy <c>Business</c>, own business, counts only)
/// and the admin report, its CSV and today's counts under <c>/api/v1/admin</c> (policy <c>Admin</c>).
/// </summary>
internal static class InsightsEndpoints
{
    public const string AnalyticsPath = "/api/v1/businesses/me/analytics";
    public const string AdminRedemptionsPath = "/api/v1/admin/redemptions";
    public const string ExportPath = AdminRedemptionsPath + "/export";
    public const string StatsPath = "/api/v1/admin/stats/redemptions";
    public const string SortRedeemedAt = "redeemedAt";

    private static readonly PagingOptions ReportPaging = new(
        DefaultLimit: 20,
        MaxLimit: 100,
        SortFields: [SortRedeemedAt],
        DefaultSort: "-" + SortRedeemedAt);

    public static IEndpointRouteBuilder MapInsightsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(AnalyticsPath, GetAnalyticsAsync)
            .WithTags("Businesses")
            .WithName("getMyBusinessAnalytics")
            .WithSummary("Returns the views and redemptions (today, 7 and 30 business days, daily series) of the caller's business")
            .RequireAuthorization(Policies.Business)
            .ProducesErrors(
                StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests);

        var admin = app.MapGroup("/api/v1/admin")
            .WithTags("Admin redemptions")
            .RequireAuthorization(Policies.Admin)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        admin.MapGet("/redemptions", ListAsync)
            .WithName("listAdminRedemptions")
            .WithSummary("Lists redemptions newest first: business days from..to (inclusive, at most 366) and business filters, paging")
            .WithPaging(ReportPaging)
            .Validate<AdminRedemptionSearch>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        admin.MapGet("/redemptions/export", ExportAsync)
            .WithName("exportAdminRedemptions")
            .WithSummary("Downloads the filtered redemptions as CSV for Spanish Excel (UTF-8 BOM, ';'), at most 10,000 rows")
            .RequireRateLimit(RateLimitPolicies.RedemptionsExport)
            .Validate<AdminRedemptionSearch>()
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status503ServiceUnavailable);

        admin.MapGet("/stats/redemptions", GetStatsAsync)
            .WithName("getRedemptionStats")
            .WithSummary("Counts redemptions today and over the last 7 and 30 business days");
        return app;
    }

    private static async Task<Ok<ApiResponse<BusinessAnalytics>>> GetAnalyticsAsync(
        ICurrentUser user, InsightsQueries queries, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await queries.BusinessAnalyticsAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<IReadOnlyList<AdminRedemptionResponse>>>> ListAsync(
        [AsParameters] AdminRedemptionSearch search, PageRequest page, InsightsQueries queries, HttpRequest request, CancellationToken cancellationToken)
    {
        var (items, total) = await queries.ListAsync(search, page, cancellationToken);
        return TypedResults.Ok(ApiResponse.Page(items, page.Offset, page.Limit, total, request));
    }

    private static async Task<FileContentHttpResult> ExportAsync(
        [AsParameters] AdminRedemptionSearch search, InsightsQueries queries, CancellationToken cancellationToken) =>
        TypedResults.File(await queries.ExportAsync(search, cancellationToken), "text/csv; charset=utf-8", queries.ExportFileName(search));

    private static async Task<Ok<ApiResponse<RedemptionStatsResponse>>> GetStatsAsync(InsightsQueries queries, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await queries.StatsAsync(cancellationToken)));
}
