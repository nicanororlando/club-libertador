using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using Microsoft.AspNetCore.Mvc.Testing;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>A paired counter phone: its client sends the device cookie and the app's <c>Origin</c>, never a member's identity.</summary>
internal sealed record PairedDevice(HttpClient Client, string DeviceId, string Cookie);

/// <summary>An owner whose business is visible and has an active promotion.</summary>
internal sealed record ShopOwner(HttpClient Client, MemberDocument Member, BusinessResponse Business, string PromotionId);

/// <summary>Owners, counter devices and live credentials for the redemption tests.</summary>
internal static class RedemptionData
{
    public static readonly Uri PairingCodes = new(DevicesEndpoints.OwnerPath + "/pairing-codes", UriKind.Relative);
    public static readonly Uri Devices = new(DevicesEndpoints.DevicesPath, UriKind.Relative);
    public static readonly Uri CurrentDevice = new(DevicesEndpoints.CurrentPath, UriKind.Relative);
    public static readonly Uri OwnDevices = new(DevicesEndpoints.OwnerPath, UriKind.Relative);
    public static readonly Uri Redemptions = new(RedemptionsEndpoints.Path, UriKind.Relative);
    public static readonly Uri Credential = new(CredentialsEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static IMongoCollection<RedemptionDocument> RedemptionRecords(this ApiFactory factory) =>
        factory.Database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

    public static IMongoCollection<CounterDeviceDocument> CounterDevices(this ApiFactory factory) =>
        factory.Database.GetCollection<CounterDeviceDocument>(DeviceCollections.CounterDevices);

    /// <summary>A client without automatic cookies (the test server is http, the device cookie is Secure) that sends the app's Origin.</summary>
    public static HttpClient CreateCounterClient(this ApiFactory factory, string? cookie = null, bool withOrigin = true)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (withOrigin)
        {
            client.DefaultRequestHeaders.Add("Origin", ApiFactory.AppPublicUrl);
        }

        if (cookie is not null)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"{CounterDeviceAuth.CookieName}={cookie}");
        }

        return client;
    }

    public static async Task<ShopOwner> ShopAsync(this ApiFactory factory, string name = "Panadería San Martín", string? limit = null)
    {
        var (client, member, business) = await factory.OwnerWithBusinessAsync(name);
        var request = new
        {
            title = "20% de descuento",
            description = "Mostrá tu credencial.",
            expiresAt = factory.Time.GetUtcNow().AddDays(30),
            redemptionLimit = limit,
        };
        var response = await client.PostAsJsonAsync(PromotionsData.Promotion, request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var promotion = await ApiJson.ContentAsync<OwnPromotionResponse>(response);
        return new ShopOwner(client, member, business, promotion.Id);
    }

    public static async Task<string> PairingCodeAsync(HttpClient owner)
    {
        var response = await owner.PostAsync(PairingCodes, null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ApiJson.ContentAsync<PairingCodeResponse>(response)).Code;
    }

    public static async Task<PairedDevice> PairAsync(this ApiFactory factory, HttpClient owner, string name = "Caja 1")
    {
        var response = await factory.CreateCounterClient().PostAsJsonAsync(Devices, new { code = await PairingCodeAsync(owner), name }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var cookie = DeviceCookie(response) ?? throw new InvalidOperationException("No device cookie.");
        var device = await ApiJson.ContentAsync<PairedDeviceResponse>(response);
        return new PairedDevice(factory.CreateCounterClient(cookie), device.DeviceId, cookie);
    }

    /// <summary>The value of the <c>__Host-cl_device</c> cookie set by the response, or <c>null</c>.</summary>
    public static string? DeviceCookie(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return SetCookie(response) is { } header ? header.Split(';')[0][(CounterDeviceAuth.CookieName.Length + 1)..] : null;
    }

    public static string? SetCookie(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(CounterDeviceAuth.CookieName + "=", StringComparison.Ordinal))
            : null;
    }

    /// <summary>An entitled member (CUSTOMER) and their client.</summary>
    public static async Task<(HttpClient Client, MemberDocument Member)> MemberAsync(this ApiFactory factory, string name = "Socio de Prueba")
    {
        var identity = TestIdentity.NewMember(name);
        var member = await factory.SeedMemberAsync(
            m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer }, identity);
        return (factory.CreateClientAs(identity), member);
    }

    public static async Task<CredentialResponse> CredentialAsync(HttpClient member)
    {
        var response = await member.PostAsync(Credential, null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<CredentialResponse>(response);
    }

    public static string Token(CredentialResponse credential) => credential.QrUrl.AbsolutePath["/r/".Length..];

    public static Task<HttpResponseMessage> RedeemAsync(this PairedDevice device, CredentialResponse credential) =>
        device.Client.PostAsJsonAsync(Redemptions, new { token = Token(credential) }, Ct);

    public static Task<HttpResponseMessage> RedeemWordsAsync(this PairedDevice device, params string[] words) =>
        device.Client.PostAsJsonAsync(Redemptions, new { words }, Ct);
}
