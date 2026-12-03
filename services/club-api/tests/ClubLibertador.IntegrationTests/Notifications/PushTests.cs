using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Notifications.Features.NewPromotions;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Notifications;

public sealed class NotificationsFactory : ApiFactory
{
    public NotificationsFactory() => WithoutHostedService<OutboxBackgroundService>();
}

public sealed class PushTests(NotificationsFactory factory) : IClassFixture<NotificationsFactory>
{
    private static readonly Uri PublicKey = new(PushEndpoints.PublicKeyPath, UriKind.Relative);
    private static readonly Uri Subscriptions = new(PushEndpoints.SubscriptionsPath, UriKind.Relative);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicKey_Anonymous_ReturnsTheConfiguredKey()
    {
        var response = await factory.CreateClient().GetAsync(PublicKey, Ct);

        Assert.Equal(ApiFactory.TestVapidKeys.PublicKey, (await ApiJson.ContentAsync<PushPublicKeyResponse>(response)).PublicKey);
    }

    [Fact]
    public async Task Subscribe_Returns201WithOnlyThePushServiceHost_AndStoresIt()
    {
        var (client, member) = await MemberAsync();
        var endpoint = Endpoint();

        var response = await client.PostAsJsonAsync(Subscriptions, Subscription(endpoint), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ApiJson.ContentAsync<PushSubscriptionResponse>(response);
        Assert.Equal("fcm.googleapis.com", created.PushService);
        var stored = await Stored(endpoint);
        Assert.Equal((member.PublicId, created.Id, 0), (stored.MemberId, stored.PublicId, stored.Failures));
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/fcm/send/x")]
    [InlineData("https://evil.example.com/fcm/send/x")]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/x")]
    [InlineData("https://fcm.googleapis.com.evil.example/x")]
    [InlineData("https://push.apple.com/x")]
    [InlineData("not a url")]
    public async Task Subscribe_EndpointNotAnAllowlistedHttpsPushService_Returns400(string endpoint)
    {
        var (client, _) = await MemberAsync();

        var error = await HttpAssert.ErrorAsync(
            await client.PostAsJsonAsync(Subscriptions, Subscription(endpoint), Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);

        Assert.Equal("endpoint", error.Errors[0].Field);
    }

    [Fact]
    public async Task Subscribe_InvalidKeys_Returns400PerKey()
    {
        var (client, _) = await MemberAsync();
        var notOnCurve = Base64Url.EncodeToString([0x04, .. new byte[64]]);

        var response = await client.PostAsJsonAsync(Subscriptions, new { endpoint = Endpoint(), keys = new { p256dh = notOnCurve, auth = "short" } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct))!.Errors;
        Assert.Equal(["keys.auth", "keys.p256dh"], errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Subscribe_AnEndpointAnotherMemberRegistered_ReassignsItToTheCaller()
    {
        var (first, _) = await MemberAsync();
        var (second, secondMember) = await MemberAsync();
        var endpoint = Endpoint();
        await first.PostAsJsonAsync(Subscriptions, Subscription(endpoint), Ct);

        Assert.Equal(HttpStatusCode.Created, (await second.PostAsJsonAsync(Subscriptions, Subscription(endpoint), Ct)).StatusCode);

        Assert.Equal(secondMember.PublicId, (await Stored(endpoint)).MemberId);
        await HttpAssert.ErrorAsync(await DeleteAsync(first, endpoint), HttpStatusCode.NotFound, NotificationsErrorCodes.SubscriptionNotFound);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(second, endpoint)).StatusCode);
        Assert.False(await Collection().Find(s => s.Endpoint == endpoint).AnyAsync(Ct));
    }

    [Fact]
    public async Task Unsubscribe_WithoutABody_Returns400()
    {
        var (client, _) = await MemberAsync();

        await HttpAssert.ErrorAsync(await client.DeleteAsync(Subscriptions, Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Routes_Anonymous_Return401_AndUnverified_Return403()
    {
        await HttpAssert.ErrorAsync(
            await factory.CreateClient().PostAsJsonAsync(Subscriptions, Subscription(Endpoint()), Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var unverified = TestIdentity.NewMember(emailVerified: false);
        await factory.SeedMemberAsync(identity: unverified);

        await HttpAssert.ErrorAsync(
            await factory.CreateClientAs(unverified).PostAsJsonAsync(Subscriptions, Subscription(Endpoint()), Ct),
            HttpStatusCode.Forbidden,
            AccessCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Subscribe_ElevenTimesInAnHour_Returns429()
    {
        var (client, _) = await MemberAsync();
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Subscriptions, Subscription(Endpoint()), Ct)).StatusCode);
        }

        await HttpAssert.ErrorAsync(
            await client.PostAsJsonAsync(Subscriptions, Subscription(Endpoint()), Ct), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Fact]
    public async Task Subscribe_BeyondTen_KeepsTheTenMostRecentlyActive()
    {
        var member = await factory.SeedMemberAsync();
        var service = factory.Get<PushSubscriptionsService>();
        var endpoints = new List<string>();
        for (var i = 0; i < 11; i++)
        {
            endpoints.Add(Endpoint());
            await service.SubscribeAsync(member.PublicId, Request(endpoints[^1]), "Mozilla/5.0", Ct);
            factory.Time.Advance(TimeSpan.FromSeconds(1));
        }

        var kept = await Collection().Find(s => s.MemberId == member.PublicId).Project(s => s.Endpoint).ToListAsync(Ct);

        Assert.Equal(endpoints.Skip(1).Order(StringComparer.Ordinal), kept.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Repository_FiveFailedSends_DeleteTheSubscription_AndASuccessResetsTheCount()
    {
        var member = await factory.SeedMemberAsync();
        var created = await factory.Get<PushSubscriptionsService>().SubscribeAsync(member.PublicId, Request(Endpoint()), null, Ct);
        var repository = factory.Get<IPushSubscriptionsRepository>();

        for (var i = 0; i < 4; i++)
        {
            Assert.False(await repository.MarkFailedAsync(created.Id, Ct));
        }

        await repository.MarkDeliveredAsync(created.Id, factory.Time.GetUtcNow().UtcDateTime, Ct);
        Assert.Equal(0, (await Collection().Find(s => s.PublicId == created.Id).SingleAsync(Ct)).Failures);
        for (var i = 0; i < 4; i++)
        {
            await repository.MarkFailedAsync(created.Id, Ct);
        }

        Assert.True(await repository.MarkFailedAsync(created.Id, Ct));
        Assert.False(await Collection().Find(s => s.PublicId == created.Id).AnyAsync(Ct));
    }

    [Fact]
    public async Task PromotionPublished_NotifiesFansOncePerDay_WithTheBusinessAndTitle()
    {
        var category = await NewCategoryAsync();
        var fan = await FanAsync(category);
        var otherFan = await FanAsync(await NewCategoryAsync());
        var (owner, _, _) = await factory.OwnerWithBusinessAsync("Café del Parque", category);

        var promotion = await factory.PublishAsync(owner, "2x1 en café");
        await factory.DrainOutboxAsync();

        var message = Assert.Single(factory.Push.SentTo(fan.Endpoint));
        Assert.Equal(new PushMessage("Café del Parque publicó una promoción", "2x1 en café", $"/promociones/{promotion.Id}"), message);
        Assert.Empty(factory.Push.SentTo(otherFan.Endpoint));
        Assert.NotNull((await Stored(fan.Endpoint)).LastSuccessAt);
        var logged = await factory.Database.GetCollection<NotificationLogDocument>("notificationLog").Find(l => l.MemberId == fan.MemberId).SingleAsync(Ct);
        Assert.Equal((promotion.Id, "2099-01-01"), (logged.PromotionId, logged.Day));

        var (secondOwner, _, _) = await factory.OwnerWithBusinessAsync("Panadería", category);
        await factory.PublishAsync(secondOwner, "Medialunas");
        await factory.DrainOutboxAsync();

        Assert.Single(factory.Push.SentTo(fan.Endpoint));
    }

    [Fact]
    public async Task PromotionPublished_PushServiceSaysGone_DeletesTheSubscription()
    {
        var category = await NewCategoryAsync();
        var fan = await FanAsync(category);
        factory.Push.Answer(fan.Endpoint, PushOutcome.Gone);
        var (owner, _, _) = await factory.OwnerWithBusinessAsync("Kiosco", category);

        await factory.PublishAsync(owner, "Golosinas");
        await factory.DrainOutboxAsync();

        Assert.Single(factory.Push.SentTo(fan.Endpoint));
        Assert.False(await Collection().Find(s => s.Endpoint == fan.Endpoint).AnyAsync(Ct));
    }

    [Fact]
    public async Task PromotionPublished_PromotionNoLongerVisible_NotifiesNobody()
    {
        var category = await NewCategoryAsync();
        var fan = await FanAsync(category);
        var (owner, _, business) = await factory.OwnerWithBusinessAsync("Ferretería", category);
        await factory.PublishAsync(owner, "Tornillos");
        await factory.SuspendAsync(business.Id);

        await factory.DrainOutboxAsync();

        Assert.Empty(factory.Push.SentTo(fan.Endpoint));
    }

    [Fact]
    public async Task PersonalData_ExportsHostsAndNotifications_AndErasingDeletesThem()
    {
        var category = await NewCategoryAsync();
        var fan = await FanAsync(category);
        var (owner, _, _) = await factory.OwnerWithBusinessAsync("Librería", category);
        await factory.PublishAsync(owner, "Cuadernos");
        await factory.DrainOutboxAsync();
        var source = factory.Get<IEnumerable<IPersonalDataSource>>().Single(s => s.Name == "notifications");

        var export = JsonNode.Parse(JsonSerializer.Serialize(await source.ExportAsync(fan.MemberId, Ct), JsonOptions))!;
        await source.EraseAsync(fan.MemberId, Ct);

        Assert.Equal("fcm.googleapis.com", export["pushSubscriptions"]![0]!["pushService"]!.GetValue<string>());
        Assert.DoesNotContain(fan.Endpoint, export.ToJsonString(), StringComparison.Ordinal);
        Assert.Single(export["notifications"]!.AsArray());
        Assert.Null(await source.ExportAsync(fan.MemberId, Ct));
    }

    [Fact]
    public async Task Indexes_ExistOnSubscriptionsAndTheLog()
    {
        _ = factory.Server;

        Assert.Superset(new HashSet<string> { "endpoint_unique", "memberId_activeAt", "activeAt" }, await IndexNamesAsync("pushSubscriptions"));
        Assert.Superset(new HashSet<string> { "memberId_day_unique", "sentAt_ttl" }, await IndexNamesAsync("notificationLog"));
    }

    internal static string Endpoint() => $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}";

    internal static (string P256dh, string Auth) BrowserKeys()
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = key.ExportParameters(false).Q;
        return (Base64Url.EncodeToString([0x04, .. q.X!, .. q.Y!]), Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)));
    }

    private static object Subscription(string endpoint)
    {
        var (p256dh, auth) = BrowserKeys();
        return new { endpoint, expirationTime = (object?)null, keys = new { p256dh, auth } };
    }

    private static PushSubscriptionRequest Request(string endpoint)
    {
        var (p256dh, auth) = BrowserKeys();
        return new PushSubscriptionRequest(endpoint, new PushSubscriptionKeys(p256dh, auth));
    }

    private async Task<HashSet<string>> IndexNamesAsync(string collection) =>
        [.. (await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct)).Select(i => i["name"].AsString)];

    private async Task<(string MemberId, string Endpoint)> FanAsync(string categoryId)
    {
        var member = await factory.SeedMemberAsync(m =>
        {
            m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer };
            m.Preferences = new MemberPreferences { FavoriteCategoryIds = [categoryId], NotifyNewPromotions = true };
        });
        var endpoint = Endpoint();
        await factory.Get<PushSubscriptionsService>().SubscribeAsync(member.PublicId, Request(endpoint), null, Ct);
        return (member.PublicId, endpoint);
    }

    private async Task<string> NewCategoryAsync() =>
        (await factory.Get<CategoriesService>().CreateAsync(new CategoryRequest($"Rubro {Guid.NewGuid():N}"[..30], 600), Ct)).Id;

    private async Task<(HttpClient Client, MemberDocument Member)> MemberAsync()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        return (factory.CreateClientAs(identity), member);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string endpoint) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, Subscriptions) { Content = JsonContent.Create(new { endpoint }) }, Ct);

    private IMongoCollection<PushSubscriptionDocument> Collection() =>
        factory.Database.GetCollection<PushSubscriptionDocument>("pushSubscriptions");

    private Task<PushSubscriptionDocument> Stored(string endpoint) => Collection().Find(s => s.Endpoint == endpoint).SingleAsync(Ct);
}

/// <summary>Push not configured outside Development: the public key and subscribing answer 503, and nothing is sent.</summary>
public sealed class PushOffFactory : ApiFactory
{
    public PushOffFactory() => WithSetting("WebPush:PublicKey", string.Empty).WithoutHostedService<OutboxBackgroundService>();
}

public sealed class PushOffTests(PushOffFactory factory) : IClassFixture<PushOffFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicKeyAndSubscribe_Return503PushUnavailable()
    {
        var identity = TestIdentity.NewMember();
        await factory.SeedMemberAsync(identity: identity);
        var (p256dh, auth) = PushTests.BrowserKeys();

        await HttpAssert.ErrorAsync(
            await factory.CreateClient().GetAsync(new Uri(PushEndpoints.PublicKeyPath, UriKind.Relative), Ct),
            HttpStatusCode.ServiceUnavailable,
            NotificationsErrorCodes.PushUnavailable);
        await HttpAssert.ErrorAsync(
            await factory.CreateClientAs(identity).PostAsJsonAsync(
                new Uri(PushEndpoints.SubscriptionsPath, UriKind.Relative), new { endpoint = PushTests.Endpoint(), keys = new { p256dh, auth } }, Ct),
            HttpStatusCode.ServiceUnavailable,
            NotificationsErrorCodes.PushUnavailable);
        Assert.Contains(factory.Logs.Entries, e => e.Message.Contains("web push notifications are off", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Handler_PushOff_SendsNothing()
    {
        _ = factory.Server;
        using var scope = factory.Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<PromotionPublishedHandler>().HandleAsync(new PromotionPublished("p-1", "b-1", "c-1"), Ct);

        Assert.Empty(factory.Push.Sent);
    }
}

/// <summary>Development without VAPID keys: a local pair is generated once and kept in <c>devVapidKeys</c> (DEC-010 brief §5).</summary>
public sealed class DevVapidKeysTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicKey_IsTheGeneratedPairStoredInTheDatabase()
    {
        var response = await factory.CreateClient().GetAsync(new Uri(PushEndpoints.PublicKeyPath, UriKind.Relative), Ct);

        var publicKey = (await ApiJson.ContentAsync<PushPublicKeyResponse>(response)).PublicKey;
        var stored = await factory.Database.GetCollection<DevVapidKeyDocument>(VapidKeyProvider.DevKeysCollection)
            .Find(FilterDefinition<DevVapidKeyDocument>.Empty).SingleAsync(Ct);
        Assert.Equal(stored.PublicKey, publicKey);
        Assert.True(new VapidKeyPair(stored.PublicKey, stored.PrivateKey).IsValid());
        Assert.Contains(factory.Logs.Entries, e => e.Message.Contains("devVapidKeys", StringComparison.Ordinal));
    }
}
