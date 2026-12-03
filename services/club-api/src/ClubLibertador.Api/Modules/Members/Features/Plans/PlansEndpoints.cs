using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http.HttpResults;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Plans;

/// <summary>A plan offered on the pricing page; <c>features</c> is the exact Spanish copy of DEC-001.</summary>
public sealed record PlanResponse(
    PlanCode Code,
    string DisplayName,
    int PriceArs,
    string Currency,
    int FreeMonths,
    IReadOnlyList<string> Features,
    bool Highlighted);

internal sealed class PlanCatalog(IMongoDatabase database) : IPlanCatalog
{
    private const int MaxPlans = 20;

    private readonly IMongoCollection<PlanDocument> _plans = database.GetCollection<PlanDocument>(PlansCollections.Plans);

    public async Task<PlanInfo?> GetAsync(PlanCode code, CancellationToken cancellationToken)
    {
        var name = UpperSnakeNames.Of(code);
        var plan = await _plans.Find(p => p.Code == name).FirstOrDefaultAsync(cancellationToken);
        return plan is null ? null : new PlanInfo(code, plan.DisplayName, plan.PriceArs, plan.FreeMonths, plan.Active);
    }

    public async Task<IReadOnlyList<PlanResponse>> ListActiveAsync(CancellationToken cancellationToken)
    {
        var plans = await _plans.Find(p => p.Active)
            .SortBy(p => p.SortOrder)
            .Limit(MaxPlans)
            .ToListAsync(cancellationToken);
        var result = new List<PlanResponse>(plans.Count);
        foreach (var plan in plans)
        {
            if (UpperSnakeNames.TryParse<PlanCode>(plan.Code, out var code))
            {
                result.Add(new PlanResponse(
                    code, plan.DisplayName, plan.PriceArs, plan.Currency, plan.FreeMonths, plan.Features, plan.Highlighted));
            }
        }

        return result;
    }
}

internal static class PlansEndpoints
{
    public const string Path = "/api/v1/plans";
    public const string CacheControl = "public, max-age=300";

    public static IEndpointRouteBuilder MapPlansEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path, ListAsync)
            .WithTags("Plans")
            .WithName("listPlans")
            .WithSummary("Lists the plans on offer, in display order (public pricing, cacheable for 5 minutes)")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Default)
            .ProducesErrors(StatusCodes.Status429TooManyRequests);
        return app;
    }

    private static async Task<Ok<ApiResponse<IReadOnlyList<PlanResponse>>>> ListAsync(
        PlanCatalog catalog, HttpResponse response, CancellationToken cancellationToken)
    {
        var plans = await catalog.ListActiveAsync(cancellationToken);
        response.Headers.CacheControl = CacheControl;
        return TypedResults.Ok(ApiResponse.List(plans));
    }
}
