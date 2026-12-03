using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class RateLimitingMiddlewareTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<Exception> LimiterFailures => new()
    {
        new TimeoutException("no answer"),
        new MongoClientException("unreachable"),
        new OperationCanceledException("limiter timeout"),
    };

    [Theory]
    [MemberData(nameof(LimiterFailures))]
    public async Task Invoke_DefaultPolicyAndLimiterUnavailable_FailsOpen(Exception failure)
    {
        var (context, nextCalled) = await InvokeAsync(RateLimitPolicies.Default, failure, Ct);

        Assert.True(nextCalled());
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(LimiterFailures))]
    public async Task Invoke_SensitivePolicyAndLimiterUnavailable_FailsClosedWith503(Exception failure)
    {
        var (context, nextCalled) = await InvokeAsync(RateLimitPolicies.Sensitive, failure, Ct);

        Assert.False(nextCalled());
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Equal(ErrorCodes.DependencyUnavailable, await ReadCodeAsync(context));
    }

    [Fact]
    public async Task Invoke_RequestAbortedByTheClient_IsNotTreatedAsAnOutage()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => InvokeAsync(RateLimitPolicies.Sensitive, new OperationCanceledException(aborted.Token), aborted.Token));
    }

    [Fact]
    public async Task Invoke_LimitExceeded_Returns429WithRetryAfter()
    {
        var limiter = Substitute.For<IRateLimiter>();
        limiter.TryAcquireAsync(default!, default!, Ct)
            .ReturnsForAnyArgs(new RateLimitDecision(false, TimeSpan.FromSeconds(1.2)));

        var (context, nextCalled) = await InvokeAsync(RateLimitPolicies.Sensitive, limiter, Ct);

        Assert.False(nextCalled());
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("2", context.Response.Headers.RetryAfter.ToString());
        Assert.Equal(ErrorCodes.RateLimited, await ReadCodeAsync(context));
    }

    [Fact]
    public async Task Invoke_LimiterSlowerThanTheStoreTimeout_FailsClosedWith503()
    {
        var limiter = Substitute.For<IRateLimiter>();
        limiter.TryAcquireAsync(default!, default!, Ct).ReturnsForAnyArgs(async call =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, call.Arg<CancellationToken>());
            return RateLimitDecision.Allowed;
        });
        var options = new RateLimitingOptions { StoreTimeout = TimeSpan.FromMilliseconds(1) };

        var (context, nextCalled) = await InvokeAsync(RateLimitPolicies.Sensitive, limiter, Ct, options);

        Assert.False(nextCalled());
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    }

    [Fact]
    public void Options_OnlyAbuseProneDefaultsFailClosed()
    {
        var policies = new RateLimitingOptions().Policies;

        Assert.False(policies[RateLimitPolicies.Default].FailClosed);
        Assert.True(policies[RateLimitPolicies.Sensitive].FailClosed);
    }

    private static Task<(HttpContext Context, Func<bool> NextCalled)> InvokeAsync(
        string policy, Exception failure, CancellationToken aborted)
    {
        var limiter = Substitute.For<IRateLimiter>();
        limiter.TryAcquireAsync(default!, default!, Ct).ThrowsAsyncForAnyArgs(failure);
        return InvokeAsync(policy, limiter, aborted);
    }

    private static async Task<(HttpContext Context, Func<bool> NextCalled)> InvokeAsync(
        string policy, IRateLimiter limiter, CancellationToken aborted, RateLimitingOptions? options = null)
    {
        var called = false;
        var middleware = new RateLimitingMiddleware(
            _ =>
            {
                called = true;
                return Task.CompletedTask;
            },
            NullLogger<RateLimitingMiddleware>.Instance);

        var context = new DefaultHttpContext { RequestAborted = aborted };
        context.Request.Path = "/api/v1/things";
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new RateLimitMetadata(policy)), "test"));

        await middleware.InvokeAsync(context, limiter, Options.Create(options ?? new RateLimitingOptions()), Substitute.For<ICurrentUser>());
        return (context, () => called);
    }

    private static async Task<string> ReadCodeAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: Ct);
        return document.RootElement.GetProperty("errors")[0].GetProperty("code").GetString()!;
    }
}
