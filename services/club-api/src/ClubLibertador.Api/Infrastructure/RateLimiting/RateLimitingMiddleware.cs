using System.Globalization;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.RateLimiting;

/// <summary>
/// Applies the route's rate-limit policy (<c>default</c> for any <c>/api</c> route without one) and answers 429.
/// When MongoDB doesn't answer in time, a policy with <see cref="RateLimitPolicyOptions.FailClosed"/> answers
/// 503 <c>dependency_unavailable</c> (abuse-prone routes stay protected); the others fail open, so an outage
/// doesn't turn into a wall of errors on ordinary routes.
/// </summary>
internal sealed partial class RateLimitingMiddleware(RequestDelegate next, ILogger<RateLimitingMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context, IRateLimiter limiter, IOptions<RateLimitingOptions> options, ICurrentUser currentUser)
    {
        var policy = ResolvePolicy(context);
        if (policy == RateLimitPolicies.None)
        {
            await next(context);
            return;
        }

        options.Value.Policies.TryGetValue(policy, out var settings);
        var partition = settings?.Partition == RateLimitPartition.MemberOrIp && currentUser.AuthSubject is { } subject
            ? $"member:{subject}"
            : $"ip:{ClientIp.Resolve(context)}";

        var decision = await TryAcquireAsync(context, limiter, policy, partition, options.Value.StoreTimeout);
        if (decision is null)
        {
            if (settings?.FailClosed == true)
            {
                await ApiErrors.WriteAsync(
                    context,
                    StatusCodes.Status503ServiceUnavailable,
                    ApiErrors.Single(ErrorCodes.DependencyUnavailable, "A dependency is unavailable. Try again later."));
                return;
            }

            LogFailOpen(logger, policy);
        }
        else if (!decision.IsAllowed)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(decision.RetryAfter.TotalSeconds));
            context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status429TooManyRequests,
                ApiErrors.Single(ErrorCodes.RateLimited, "Too many requests. Try again later."));
            return;
        }

        await next(context);
    }

    internal static string ResolvePolicy(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<RateLimitMetadata>();
        if (metadata is not null)
        {
            return metadata.Policy;
        }

        return context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            ? RateLimitPolicies.Default
            : RateLimitPolicies.None;
    }

    /// <summary>The limiter's decision, or <c>null</c> when it didn't answer in time.</summary>
    private async Task<RateLimitDecision?> TryAcquireAsync(
        HttpContext context, IRateLimiter limiter, string policy, string partition, TimeSpan storeTimeout)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        timeout.CancelAfter(storeTimeout);
        try
        {
            return await limiter.TryAcquireAsync(policy, partition, timeout.Token);
        }
        catch (Exception exception) when (
            exception is MongoException or TimeoutException
            || (exception is OperationCanceledException && !context.RequestAborted.IsCancellationRequested))
        {
            LogUnavailable(logger, exception, policy);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rate limiter unavailable; Policy={Policy}")]
    private static partial void LogUnavailable(ILogger logger, Exception exception, string policy);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rate limiter unavailable, request allowed (fail open); Policy={Policy}")]
    private static partial void LogFailOpen(ILogger logger, string policy);
}
