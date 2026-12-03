using System.Text.Json.Serialization;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ClubLibertador.Api.Infrastructure.Health;

public enum HealthState
{
    Up,
    Down,
}

/// <summary>The delivery health contract: a bare object outside the envelope; the probes return only <c>status</c>.</summary>
public sealed record HealthResponse(
    HealthState Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Version = null);

public static class HealthEndpoints
{
    public const string HealthPath = "/api/health";
    public const string LivePath = "/api/health/live";
    public const string ReadyPath = "/api/health/ready";

    public static IServiceCollection AddClubHealth(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<MongoHealthCheck>("mongo", tags: [MongoHealthCheck.ReadyTag]);
        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(HealthPath, GetHealthAsync)
            .WithTags("Health")
            .WithName("getHealth")
            .WithSummary("Status and deployed version; 503 when MongoDB doesn't answer")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Default)
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable)
            .Produces<ApiErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ApiErrorResponse>(StatusCodes.Status429TooManyRequests);

        app.MapGet(LivePath, GetLive)
            .WithTags("Health")
            .WithName("getLiveness")
            .WithSummary("Platform liveness probe; no dependencies")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.None);

        app.MapGet(ReadyPath, GetReadyAsync)
            .WithTags("Health")
            .WithName("getReadiness")
            .WithSummary("Platform readiness probe; 503 when MongoDB doesn't answer")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Default)
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable)
            .Produces<ApiErrorResponse>(StatusCodes.Status429TooManyRequests);

        return app;
    }

    private static async Task<Results<Ok<HealthResponse>, JsonHttpResult<HealthResponse>>> GetHealthAsync(
        HealthCheckService health, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(cancellationToken);
        return ToResult(report.Status, AppVersion.Current);
    }

    private static Ok<HealthResponse> GetLive() => TypedResults.Ok(new HealthResponse(HealthState.Up));

    private static async Task<Results<Ok<HealthResponse>, JsonHttpResult<HealthResponse>>> GetReadyAsync(
        HealthCheckService health, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(r => r.Tags.Contains(MongoHealthCheck.ReadyTag), cancellationToken);
        return ToResult(report.Status, version: null);
    }

    private static Results<Ok<HealthResponse>, JsonHttpResult<HealthResponse>> ToResult(HealthStatus status, string? version) =>
        status == HealthStatus.Healthy
            ? TypedResults.Ok(new HealthResponse(HealthState.Up, version))
            : TypedResults.Json(new HealthResponse(HealthState.Down, version), statusCode: StatusCodes.Status503ServiceUnavailable);
}
