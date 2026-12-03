using System.Net;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class RateLimitingTests : IAsyncLifetime
{
    private static readonly Uri Health = new("/api/health", UriKind.Relative);
    private readonly string _database = MongoServer.NewDatabaseName();
    private readonly ApiFactory _first;
    private readonly ApiFactory _second;

    public RateLimitingTests()
    {
        _first = ApiFactory.SharingDatabase(_database).WithSetting("RateLimiting:Policies:default:PermitLimit", "3");
        _second = ApiFactory.SharingDatabase(_database).WithSetting("RateLimiting:Policies:default:PermitLimit", "3");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _first.InitializeAsync();
        await _second.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _first.DisposeAsync();
        await _second.DisposeAsync();
    }

    [Fact]
    public async Task Limit_IsSharedAcrossTwoAppInstances()
    {
        var first = _first.CreateClient();
        var second = _second.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync(Health, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync(Health, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync(Health, Ct)).StatusCode);
        var limited = await second.GetAsync(Health, Ct);

        await HttpAssert.ErrorAsync(limited, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(60), limited.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Limit_ResetsInTheNextWindow()
    {
        var client = _first.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            await client.GetAsync(Health, Ct);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync(Health, Ct)).StatusCode);
        _first.Time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Health, Ct)).StatusCode);
    }

    [Fact]
    public async Task AuthenticatedCallers_ArePartitionedByMember()
    {
        var route = new Uri("/api/v1/anything", UriKind.Relative);
        var busy = _first.CreateClientAs("auth0|busy");
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await busy.GetAsync(route, Ct)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await busy.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _first.CreateClientAs("auth0|quiet").GetAsync(route, Ct)).StatusCode);
    }

    [Fact]
    public async Task SensitivePolicy_AllowsFivePerMinute()
    {
        var limiter = _first.Services.GetRequiredService<IRateLimiter>();

        for (var i = 0; i < 5; i++)
        {
            Assert.True((await limiter.TryAcquireAsync(RateLimitPolicies.Sensitive, "ip:203.0.113.9", Ct)).IsAllowed);
        }

        var denied = await limiter.TryAcquireAsync(RateLimitPolicies.Sensitive, "ip:203.0.113.9", Ct);
        Assert.False(denied.IsAllowed);
        Assert.True(denied.RetryAfter > TimeSpan.Zero);
    }

    [Fact]
    public async Task Reserve_NeverCountsPastTheLimit_AndAReleasedPermitCanBeTakenAgain()
    {
        var limiter = _first.Services.GetRequiredService<IRateLimiter>();
        var key = $"device:{Guid.NewGuid():N}";
        var held = new List<RateLimitReservation>();
        for (var i = 0; i < 5; i++)
        {
            held.Add(await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct));
        }

        var full = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct);
        await limiter.ReleaseAsync(full, Ct);
        var stillFull = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct);
        await limiter.ReleaseAsync(held[0], Ct);
        var afterRelease = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct);

        Assert.All(held, permit => Assert.True(permit.IsAllowed));
        Assert.False(full.IsAllowed);
        Assert.True(full.RetryAfter > TimeSpan.Zero && full.RetryAfter <= TimeSpan.FromMinutes(10));
        Assert.False(stillFull.IsAllowed);
        Assert.True(afterRelease.IsAllowed);
    }

    [Fact]
    public async Task Reserve_InParallelFromTwoAppInstances_GrantsExactlyTheLimit()
    {
        var limiters = new[] { _first.Services.GetRequiredService<IRateLimiter>(), _second.Services.GetRequiredService<IRateLimiter>() };
        var key = $"business:{Guid.NewGuid():N}";

        var reservations = await Task.WhenAll(
            Enumerable.Range(0, 60).Select(i => limiters[i % 2].TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, key, Ct)));

        Assert.Equal(20, reservations.Count(r => r.IsAllowed));
    }

    [Fact]
    public async Task Release_AfterTheWindowEnded_LeavesTheNewWindowAlone()
    {
        var limiter = _first.Services.GetRequiredService<IRateLimiter>();
        var key = $"device:{Guid.NewGuid():N}";
        var before = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct);
        _first.Time.Advance(TimeSpan.FromMinutes(10));
        for (var i = 0; i < 5; i++)
        {
            await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct);
        }

        await limiter.ReleaseAsync(before, Ct);

        Assert.False((await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, key, Ct)).IsAllowed);
    }

    [Fact]
    public async Task UnknownPolicy_Throws()
    {
        var limiter = _first.Services.GetRequiredService<IRateLimiter>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => limiter.TryAcquireAsync("missing", "ip:x", Ct));
    }
}
