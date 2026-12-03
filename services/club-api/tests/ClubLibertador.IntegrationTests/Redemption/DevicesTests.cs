using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.RedemptionData;

namespace ClubLibertador.IntegrationTests.Redemption;

/// <summary>Counter devices with the outbox dispatched by the tests and a high <c>sensitive</c> limit (pairing is tested on its own).</summary>
public sealed class DevicesFactory : ApiFactory
{
    public DevicesFactory() => WithSetting("RateLimiting:Policies:sensitive:PermitLimit", "1000")
        .WithSetting($"RateLimiting:Policies:{RateLimitPolicies.DevicePairingCodes}:PermitLimit", "1000")
        .WithoutHostedService<OutboxBackgroundService>();
}

public sealed class DevicesTests(DevicesFactory factory) : IClassFixture<DevicesFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreatePairingCode_Owner_Returns201WithAOneTimeCode_StoringOnlyItsHash()
    {
        var shop = await factory.ShopAsync();
        var now = factory.Time.GetUtcNow();

        var response = await shop.Client.PostAsync(PairingCodes, null, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        HttpAssert.HasSecurityHeaders(response);
        var code = await ApiJson.ContentAsync<PairingCodeResponse>(response);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", code.Code);
        Assert.Equal(now.AddMinutes(10), code.ExpiresAt);
        var stored = await factory.Database.GetCollection<BsonDocument>(DeviceCollections.PairingCodes)
            .Find(new BsonDocument("businessId", shop.Business.Id)).SingleAsync(Ct);
        Assert.Equal(DeviceSecrets.Hash(code.Code.Replace("-", string.Empty, StringComparison.Ordinal)), stored["codeHash"].AsString);
        Assert.DoesNotContain(code.Code.Replace("-", string.Empty, StringComparison.Ordinal), stored.ToJson(), StringComparison.Ordinal);
        Assert.Equal(shop.Member.PublicId, stored["createdByMemberId"].AsString);
    }

    [Fact]
    public async Task CreatePairingCode_WithoutBusiness_Returns404_Suspended409_NoBusinessPlan403_Anonymous401()
    {
        var (withoutBusiness, _) = await factory.OwnerAsync();
        var (customer, _) = await factory.OwnerAsync(PlanCode.Customer);
        var shop = await factory.ShopAsync();
        await factory.SuspendAsync(shop.Business.Id);

        await HttpAssert.ErrorAsync(await withoutBusiness.PostAsync(PairingCodes, null, Ct), HttpStatusCode.NotFound, DeviceErrorCodes.BusinessNotFound);
        await HttpAssert.ErrorAsync(await shop.Client.PostAsync(PairingCodes, null, Ct), HttpStatusCode.Conflict, DeviceErrorCodes.BusinessSuspended);
        await HttpAssert.ErrorAsync(await customer.PostAsync(PairingCodes, null, Ct), HttpStatusCode.Forbidden, AccessCodes.BusinessPlanRequired);
        await HttpAssert.ErrorAsync(await factory.CreateClient().PostAsync(PairingCodes, null, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Pair_ValidCode_Returns201AndAHostOnlyStrictCookie_StoringOnlyTheTokenHash()
    {
        var shop = await factory.ShopAsync("Ferretería Los Andes");
        var code = await PairingCodeAsync(shop.Client);

        var response = await factory.CreateCounterClient().PostAsJsonAsync(Devices, new { code = code.ToLowerInvariant(), name = "  Caja 1 " }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(DevicesEndpoints.CurrentPath, response.Headers.Location?.OriginalString);
        var paired = await ApiJson.ContentAsync<PairedDeviceResponse>(response);
        Assert.Equal("Ferretería Los Andes", paired.BusinessName);
        var setCookie = SetCookie(response)!.ToLowerInvariant();
        Assert.Contains("secure", setCookie, StringComparison.Ordinal);
        Assert.Contains("httponly", setCookie, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", setCookie, StringComparison.Ordinal);
        Assert.Contains("path=/", setCookie, StringComparison.Ordinal);
        Assert.Contains("max-age=31536000", setCookie, StringComparison.Ordinal);
        Assert.DoesNotContain("domain=", setCookie, StringComparison.Ordinal);
        var cookie = DeviceCookie(response)!;
        var device = await factory.CounterDevices().Find(d => d.PublicId == paired.DeviceId).SingleAsync(Ct);
        Assert.Equal(
            (shop.Business.Id, shop.Member.PublicId, "Caja 1", DeviceSecrets.Hash(cookie), (DateTime?)null),
            (device.BusinessId, device.OwnerMemberId, device.Name, device.TokenHash, device.RevokedAt));
    }

    [Fact]
    public async Task Pair_UsedExpiredOrUnknownCode_Returns404()
    {
        var shop = await factory.ShopAsync();
        var used = await PairingCodeAsync(shop.Client);
        Assert.Equal(HttpStatusCode.Created, (await Pair(used)).StatusCode);
        var expired = await PairingCodeAsync(shop.Client);
        factory.Time.Advance(TimeSpan.FromMinutes(10));

        await HttpAssert.ErrorAsync(await Pair(used), HttpStatusCode.NotFound, DeviceErrorCodes.InvalidPairingCode);
        await HttpAssert.ErrorAsync(await Pair(expired), HttpStatusCode.NotFound, DeviceErrorCodes.InvalidPairingCode);
        await HttpAssert.ErrorAsync(await Pair("ZZZZ-ZZZZ"), HttpStatusCode.NotFound, DeviceErrorCodes.InvalidPairingCode);
        await HttpAssert.ErrorAsync(await Pair("ÑÑÑÑ-ÑÑÑÑ"), HttpStatusCode.NotFound, DeviceErrorCodes.InvalidPairingCode);
    }

    [Fact]
    public async Task Pair_InvalidBody_Returns400_WithoutOrigin403()
    {
        var shop = await factory.ShopAsync();
        var code = await PairingCodeAsync(shop.Client);

        var noName = await factory.CreateCounterClient().PostAsJsonAsync(Devices, new { code, name = "x" }, Ct);
        var noOrigin = await factory.CreateCounterClient(withOrigin: false).PostAsJsonAsync(Devices, new { code, name = "Caja" }, Ct);

        Assert.Equal("name", (await HttpAssert.ErrorAsync(noName, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
        await HttpAssert.ErrorAsync(noOrigin, HttpStatusCode.Forbidden, ErrorCodes.OriginNotAllowed);
        Assert.Equal(HttpStatusCode.Created, (await Pair(code)).StatusCode);
    }

    [Fact]
    public async Task Pair_SuspendedBusiness_Returns409_AndTwentyDevicesIsTheLimit()
    {
        var suspended = await factory.ShopAsync();
        var code = await PairingCodeAsync(suspended.Client);
        await factory.SuspendAsync(suspended.Business.Id);
        var full = await factory.ShopAsync();
        for (var i = 0; i < DevicesService.MaxDevices; i++)
        {
            await factory.PairAsync(full.Client, $"Caja {i}");
        }

        await HttpAssert.ErrorAsync(await Pair(code), HttpStatusCode.Conflict, DeviceErrorCodes.BusinessSuspended);
        await HttpAssert.ErrorAsync(await Pair(await PairingCodeAsync(full.Client)), HttpStatusCode.Conflict, DeviceErrorCodes.DeviceLimitReached);
    }

    [Fact]
    public async Task CurrentDevice_ShowsTheDeviceBusinessAndPromotion()
    {
        var shop = await factory.ShopAsync("Café del Parque");
        var device = await factory.PairAsync(shop.Client, "Mostrador");

        var response = await device.Client.GetAsync(CurrentDevice, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var current = await ApiJson.ContentAsync<CurrentDeviceResponse>(response);
        Assert.Equal(("Mostrador", "Café del Parque", "20% de descuento"), (current.DeviceName, current.BusinessName, current.Promotion?.Title));
    }

    [Fact]
    public async Task CurrentDevice_UnknownOrMissingCookie_Returns401DeviceNotPaired_AndClearsTheCookie()
    {
        var missing = await factory.CreateCounterClient().GetAsync(CurrentDevice, Ct);
        var unknown = await factory.CreateCounterClient("not-a-device").GetAsync(CurrentDevice, Ct);
        var tooLong = await factory.CreateCounterClient(new string('a', 100)).GetAsync(CurrentDevice, Ct);

        await HttpAssert.ErrorAsync(missing, HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        await HttpAssert.ErrorAsync(unknown, HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        await HttpAssert.ErrorAsync(tooLong, HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        Assert.Null(SetCookie(missing));
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(unknown), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CurrentDevice_MemberBearerIsNotADevice_Returns401()
    {
        var shop = await factory.ShopAsync();

        await HttpAssert.ErrorAsync(await shop.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
    }

    [Fact]
    public async Task CurrentDevice_HiddenBusiness_Returns403BusinessNotVisible()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        await factory.SuspendAsync(shop.Business.Id);

        await HttpAssert.ErrorAsync(await device.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Forbidden, CounterDeviceAuth.BusinessNotVisible);
    }

    [Fact]
    public async Task ListAndRevoke_OwnerSeesOwnDevices_RevokedOnesStopWorking()
    {
        var shop = await factory.ShopAsync();
        var first = await factory.PairAsync(shop.Client, "Caja 1");
        factory.Time.Advance(TimeSpan.FromSeconds(1));
        var second = await factory.PairAsync(shop.Client, "Caja 2");
        var other = await factory.ShopAsync();
        var foreign = await factory.PairAsync(other.Client);

        var envelope = await ApiJson.EnvelopeAsync<IReadOnlyList<DeviceResponse>>(await shop.Client.GetAsync(OwnDevices, Ct));
        var listed = envelope.Content;
        Assert.Equal((2, null), (envelope.Metadata.ContentItemCount, envelope.Metadata.Pagination));
        var revoked = await shop.Client.DeleteAsync(new Uri($"{DevicesEndpoints.OwnerPath}/{first.DeviceId}", UriKind.Relative), Ct);
        var again = await shop.Client.DeleteAsync(new Uri($"{DevicesEndpoints.OwnerPath}/{first.DeviceId}", UriKind.Relative), Ct);
        var notOwned = await shop.Client.DeleteAsync(new Uri($"{DevicesEndpoints.OwnerPath}/{foreign.DeviceId}", UriKind.Relative), Ct);

        Assert.Equal([second.DeviceId, first.DeviceId], listed.Select(d => d.Id));
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        await HttpAssert.ErrorAsync(again, HttpStatusCode.NotFound, DeviceErrorCodes.DeviceNotFound);
        await HttpAssert.ErrorAsync(notOwned, HttpStatusCode.NotFound, DeviceErrorCodes.DeviceNotFound);
        await HttpAssert.ErrorAsync(await first.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        Assert.Equal(HttpStatusCode.OK, (await foreign.Client.GetAsync(CurrentDevice, Ct)).StatusCode);
        var remaining = await ApiJson.ContentAsync<IReadOnlyList<DeviceResponse>>(await shop.Client.GetAsync(OwnDevices, Ct));
        Assert.Equal([second.DeviceId], remaining.Select(d => d.Id));
        var stored = await factory.CounterDevices().Find(d => d.PublicId == first.DeviceId).SingleAsync(Ct);
        Assert.Equal(DeviceRevokedReasons.Owner, stored.RevokedReason);
    }

    [Fact]
    public async Task List_WithoutBusiness_Returns404()
    {
        var (owner, _) = await factory.OwnerAsync();

        await HttpAssert.ErrorAsync(await owner.GetAsync(OwnDevices, Ct), HttpStatusCode.NotFound, DeviceErrorCodes.BusinessNotFound);
    }

    [Fact]
    public async Task Unpair_TheDeviceItself_Returns204_ClearsTheCookie_AndNeedsTheOrigin()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var withoutOrigin = factory.CreateCounterClient(device.Cookie, withOrigin: false);

        await HttpAssert.ErrorAsync(await withoutOrigin.DeleteAsync(CurrentDevice, Ct), HttpStatusCode.Forbidden, ErrorCodes.OriginNotAllowed);
        var response = await device.Client.DeleteAsync(CurrentDevice, Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(response), StringComparison.OrdinalIgnoreCase);
        await HttpAssert.ErrorAsync(await device.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
    }

    [Fact]
    public async Task BusinessSuspended_RevokesAllItsDevices()
    {
        var shop = await factory.ShopAsync();
        var first = await factory.PairAsync(shop.Client, "Caja 1");
        var second = await factory.PairAsync(shop.Client, "Caja 2");
        var other = await factory.PairAsync((await factory.ShopAsync()).Client);
        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);

        var suspended = await factory.CreateClientAs(admin).PostAsJsonAsync(
            new Uri($"/api/v1/admin/businesses/{shop.Business.Id}/suspend", UriKind.Relative), new { reason = "Prueba" }, Ct);
        await factory.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        await HttpAssert.ErrorAsync(await first.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        await HttpAssert.ErrorAsync(await second.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        Assert.Equal(HttpStatusCode.OK, (await other.Client.GetAsync(CurrentDevice, Ct)).StatusCode);
        var reasons = await factory.CounterDevices().Find(d => d.BusinessId == shop.Business.Id).Project(d => d.RevokedReason).ToListAsync(Ct);
        Assert.All(reasons, r => Assert.Equal(DeviceRevokedReasons.BusinessSuspended, r));
    }

    [Fact]
    public async Task LastSeenAt_IsWrittenAtMostOncePerHour()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var pairedAt = (await factory.CounterDevices().Find(d => d.PublicId == device.DeviceId).SingleAsync(Ct)).LastSeenAt;

        factory.Time.Advance(TimeSpan.FromMinutes(59));
        await device.Client.GetAsync(CurrentDevice, Ct);
        var early = (await factory.CounterDevices().Find(d => d.PublicId == device.DeviceId).SingleAsync(Ct)).LastSeenAt;
        factory.Time.Advance(TimeSpan.FromMinutes(2));
        await device.Client.GetAsync(CurrentDevice, Ct);
        var late = (await factory.CounterDevices().Find(d => d.PublicId == device.DeviceId).SingleAsync(Ct)).LastSeenAt;

        Assert.Equal(pairedAt, early);
        Assert.Equal(factory.Time.GetUtcNow().UtcDateTime, late, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public void Routes_UseTheirRateLimitPolicies()
    {
        _ = factory.Server;
        var endpoints = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.Equal(RateLimitPolicies.DevicePairingCodes, Policy(endpoints, DevicesEndpoints.OwnerPath + "/pairing-codes"));
        Assert.Equal(RateLimitPolicies.Sensitive, Policy(endpoints, DevicesEndpoints.DevicesPath));
    }

    [Fact]
    public async Task Indexes_ExistOnPairingCodesAndDevices()
    {
        _ = factory.Server;
        var codes = await IndexesAsync(DeviceCollections.PairingCodes);
        var devices = await IndexesAsync(DeviceCollections.CounterDevices);

        Assert.True(codes["codeHash_unique"]["unique"].AsBoolean);
        Assert.Equal(3600, codes[DevicesIndexes.PairingCodeTtl]["expireAfterSeconds"].ToInt32());
        Assert.True(devices["tokenHash_unique"]["unique"].AsBoolean);
        Assert.True(devices["publicId_unique"]["unique"].AsBoolean);
        Assert.Contains(DevicesIndexes.ByBusiness, devices.Keys);
        Assert.Equal(90 * 24 * 3600, devices[DevicesIndexes.RevokedTtl]["expireAfterSeconds"].ToInt32());
    }

    private static string? Policy(List<RouteEndpoint> endpoints, string pattern) =>
        endpoints.Single(e => e.RoutePattern.RawText?.TrimEnd('/') == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("POST") == true)
            .Metadata.GetMetadata<RateLimitMetadata>()?.Policy;

    private async Task<Dictionary<string, BsonDocument>> IndexesAsync(string collection) =>
        (await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct))
            .ToDictionary(i => i["name"].AsString);

    private Task<HttpResponseMessage> Pair(string code) =>
        factory.CreateCounterClient().PostAsJsonAsync(Devices, new { code, name = "Caja" }, Ct);
}

/// <summary>Pairing is anonymous: 5 attempts per minute per IP (<c>sensitive</c>), so codes can't be brute-forced.</summary>
public sealed class DevicePairingLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Pair_SixthAttemptInAMinute_Returns429()
    {
        var client = factory.CreateCounterClient();
        factory.Time.Advance(TimeSpan.FromSeconds(60 - (factory.Time.GetUtcNow().ToUnixTimeSeconds() % 60)));
        for (var i = 0; i < 5; i++)
        {
            var attempt = await client.PostAsJsonAsync(Devices, new { code = "ZZZZ-ZZZZ", name = "Caja" }, TestContext.Current.CancellationToken);
            await HttpAssert.ErrorAsync(attempt, HttpStatusCode.NotFound, DeviceErrorCodes.InvalidPairingCode);
        }

        var limited = await client.PostAsJsonAsync(Devices, new { code = "ZZZZ-ZZZZ", name = "Caja" }, TestContext.Current.CancellationToken);

        await HttpAssert.ErrorAsync(limited, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }
}
