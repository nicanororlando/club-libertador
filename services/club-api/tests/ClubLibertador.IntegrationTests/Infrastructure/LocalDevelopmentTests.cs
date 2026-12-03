using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Discovery;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>Signs in against the local identity provider (DEC-010) of a <see cref="DevAuthApiFactory"/>.</summary>
internal static class LocalSignIn
{
    public static async Task<HttpClient> SignInAsync(this DevAuthApiFactory factory, string email, string password)
    {
        var response = await DevClient(factory).PostAsJsonAsync(
            new Uri(DevAuthEndpoints.SignInPath, UriKind.Relative), new { email, password }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return factory.CreateClientWithToken((await ApiJson.ContentAsync<DevAccessToken>(response)).AccessToken);
    }

    public static async Task<HttpClient> SignUpAsync(this DevAuthApiFactory factory)
    {
        var response = await DevClient(factory).PostAsJsonAsync(
            new Uri(DevAuthEndpoints.SignUpPath, UriKind.Relative),
            new { email = $"local-{Guid.NewGuid():N}@example.test", password = "clave-segura-1", name = "Socia Local" },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return factory.CreateClientWithToken((await ApiJson.ContentAsync<DevAccessToken>(response)).AccessToken);
    }

    public static HttpClient DevClient(DevAuthApiFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Origin", DevAuthApiFactory.PublicUrl);
        return client;
    }
}

/// <summary>After <c>dotnet run</c> locally: the startup seed made the demo accounts, with their plans, businesses and fake subscriptions.</summary>
public sealed class LocalStartupTests(LocalStartupApiFactory factory) : IClassFixture<LocalStartupApiFactory>
{
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);
    private static readonly Uri MyBusiness = new(BusinessesEndpoints.MinePath, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DemoAccounts_HaveTheirPlansBusinessesAndSubscriptions_RightAfterStartup()
    {
        foreach (var (account, plan, hasBusiness, isAdmin) in new (DemoAccount, PlanCode?, bool, bool)[]
        {
            (DemoAccounts.Admin, null, false, true),
            (DemoAccounts.Socio, PlanCode.Customer, false, false),
            (DemoAccounts.Comercio, PlanCode.Business, true, false),
            (DemoAccounts.Premium, PlanCode.Premium, true, false),
            (DemoAccounts.Nuevo, null, false, false),
        })
        {
            var client = await factory.SignInAsync(account.Email, DevAuthApiFactory.DemoPassword);
            var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
            Assert.Equal((account.Email, plan, plan is not null, isAdmin), (me.Email, me.Plan, me.Entitled, me.IsAdmin));
            Assert.Equal(hasBusiness ? HttpStatusCode.OK : HttpStatusCode.NotFound, (await client.GetAsync(MyBusiness, Ct)).StatusCode);
        }

        var businesses = factory.Database.GetCollection<BusinessDocument>("businesses");
        Assert.Equal(BusinessesSeedContributor.SyntheticCount + 2, await businesses.CountDocumentsAsync(FilterDefinition<BusinessDocument>.Empty, cancellationToken: Ct));
        await AssertTheDemoSubscriptionWorksAsync();
    }

    [Fact]
    public async Task SeededBusinesses_HaveAnActivePromotionWithALocalImage_InTheFeed()
    {
        var promotions = factory.Database.GetCollection<PromotionDocument>("promotions");
        var active = await promotions.Find(p => p.Status == PromotionStatus.Active).ToListAsync(Ct);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount + 2, active.Count);
        Assert.All(active, p => Assert.Equal((1200, 675), (p.Image!.Width, p.Image.Height)));

        var owner = await factory.SignInAsync(DemoAccounts.Comercio.Email, DevAuthApiFactory.DemoPassword);
        var own = await ApiJson.ContentAsync<OwnPromotionResponse>(await owner.GetAsync(new Uri(PromotionsEndpoints.Path, UriKind.Relative), Ct));
        Assert.StartsWith("/api/dev/media/clublibertador/local/promotions/", own.ImageUrl, StringComparison.Ordinal);
        var image = await factory.CreateClient().GetAsync(new Uri(own.ImageUrl!, UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new ImageInfo("png", 1200, 675), ImageHeader.Read(await image.Content.ReadAsByteArrayAsync(Ct)));

        var socio = await factory.SignInAsync(DemoAccounts.Socio.Email, DevAuthApiFactory.DemoPassword);
        var feed = await ApiJson.EnvelopeAsync<IReadOnlyList<PromotionSummary>>(await socio.GetAsync(new Uri("/api/v1/promotions?limit=50", UriKind.Relative), Ct));
        Assert.Equal(BusinessesSeedContributor.SyntheticCount + 2, feed.Metadata.Pagination!.Total);
        Assert.Contains(feed.Content, p => p.BusinessName == "Panadería La Esquina");
    }

    /// <summary>The seeded subscription lives in the fake Mercado Pago, so it can be paused and resumed at once.</summary>
    private async Task AssertTheDemoSubscriptionWorksAsync()
    {
        var client = await factory.SignInAsync(DemoAccounts.Premium.Email, DevAuthApiFactory.DemoPassword);
        var current = await ApiJson.ContentAsync<SubscriptionResponse?>(await client.PostAsync(new Uri("/api/v1/users/me/subscription/sync", UriKind.Relative), null, Ct));
        Assert.Equal((BillingSubscriptionStatus.Active, PlanCode.Premium), (current!.Status, current.Plan));
        var payments = await ApiJson.ContentAsync<IReadOnlyList<PaymentResponse>>(await client.GetAsync(new Uri("/api/v1/users/me/payments", UriKind.Relative), Ct));
        Assert.Equal(13000, Assert.Single(payments).AmountArs);

        var paused = await client.PostAsJsonAsync(new Uri("/api/v1/users/me/subscription/pause", UriKind.Relative), new { months = 1 }, Ct);
        var resumed = await client.PostAsync(new Uri("/api/v1/users/me/subscription/resume", UriKind.Relative), null, Ct);

        Assert.Equal(BillingSubscriptionStatus.Paused, (await ApiJson.ContentAsync<SubscriptionResponse>(paused)).Status);
        Assert.Equal(BillingSubscriptionStatus.Active, (await ApiJson.ContentAsync<SubscriptionResponse>(resumed)).Status);
    }
}

/// <summary>The local checkout (<c>MercadoPago:Mode = Fake</c>): pay with the test card and the subscription goes through the webhook path.</summary>
public sealed class FakeCheckoutTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static readonly Uri Checkout = new("/api/v1/users/me/subscription/checkout", UriKind.Relative);
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checkout_OpensTheLocalPage_AndAuthorizingActivatesTheTrial()
    {
        var client = await factory.SignUpAsync();
        var checkout = await ApiJson.ContentAsync<CheckoutResponse>(await client.PostAsJsonAsync(Checkout, new { plan = "BUSINESS" }, Ct));
        Assert.StartsWith($"{DevAuthApiFactory.PublicUrl}{FakeMercadoPagoGateway.CheckoutPath}dev-", checkout.CheckoutUrl, StringComparison.Ordinal);
        var preapprovalId = checkout.CheckoutUrl[(checkout.CheckoutUrl.LastIndexOf('/') + 1)..];

        var page = await ApiJson.ContentAsync<DevPreapprovalResponse>(await client.GetAsync(Preapproval(preapprovalId), Ct));
        var authorized = await client.PostAsync(Preapproval(preapprovalId, "/authorize"), null, Ct);

        Assert.Equal((checkout.CheckoutId, PlanCode.Business, "Business", 9900, true, "pending"), (page.CheckoutId, page.Plan, page.PlanName, page.AmountArs, page.Trial, page.Status));
        Assert.Equal($"{DevAuthApiFactory.PublicUrl}/membresia?checkout={checkout.CheckoutId}", (await ApiJson.ContentAsync<DevCheckoutResult>(authorized)).BackUrl);
        var me = await EventuallyAsync(client, m => m.Entitled);
        Assert.Equal((PlanCode.Business, false), (me.Plan, me.TrialAvailable));
        await HttpAssert.ErrorAsync(await client.PostAsync(Preapproval(preapprovalId, "/authorize"), null, Ct), HttpStatusCode.Conflict, BillingErrorCodes.PreapprovalNotPending);
    }

    [Fact]
    public async Task Authorize_WithoutTrial_RecordsTheFirstPayment()
    {
        var client = await factory.SignUpAsync();
        var memberId = (await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct))).Id;
        await factory.Members().UpdateOneAsync(m => m.PublicId == memberId, Builders<MemberDocument>.Update.Set(m => m.TrialUsed, true), cancellationToken: Ct);
        var checkout = await ApiJson.ContentAsync<CheckoutResponse>(await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct));
        var preapprovalId = checkout.CheckoutUrl[(checkout.CheckoutUrl.LastIndexOf('/') + 1)..];

        await client.PostAsync(Preapproval(preapprovalId, "/authorize"), null, Ct);

        var me = await EventuallyAsync(client, m => m.Subscription?.PaidThrough is not null);
        Assert.True(me.Entitled);
        var payments = await ApiJson.ContentAsync<IReadOnlyList<PaymentResponse>>(await client.GetAsync(new Uri("/api/v1/users/me/payments", UriKind.Relative), Ct));
        Assert.Equal((5900, BillingPaymentStatus.Approved), (Assert.Single(payments).AmountArs, payments[0].Status));
    }

    [Fact]
    public async Task Reject_CancelsTheCheckout_AndOtherMembersCantSeeIt()
    {
        var client = await factory.SignUpAsync();
        var checkout = await ApiJson.ContentAsync<CheckoutResponse>(await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct));
        var preapprovalId = checkout.CheckoutUrl[(checkout.CheckoutUrl.LastIndexOf('/') + 1)..];
        var stranger = await factory.SignUpAsync();

        await HttpAssert.ErrorAsync(await stranger.GetAsync(Preapproval(preapprovalId), Ct), HttpStatusCode.NotFound, BillingErrorCodes.PreapprovalNotFound);
        await HttpAssert.ErrorAsync(await stranger.PostAsync(Preapproval(preapprovalId, "/reject"), null, Ct), HttpStatusCode.NotFound, BillingErrorCodes.PreapprovalNotFound);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(Preapproval(preapprovalId, "/reject"), null, Ct)).StatusCode);

        for (var attempt = 0; attempt < 50 && (await factory.FindSubscriptionAsync(checkout.CheckoutId)).Status == BillingSubscriptionStatus.Pending; attempt++)
        {
            await factory.DrainOutboxAsync();
        }

        Assert.Equal(BillingSubscriptionStatus.Cancelled, (await factory.FindSubscriptionAsync(checkout.CheckoutId)).Status);
        Assert.Equal("cancelled", (await ApiJson.ContentAsync<DevPreapprovalResponse>(await client.GetAsync(Preapproval(preapprovalId), Ct))).Status);
    }

    [Fact]
    public async Task DevRoutes_Anonymous_Return401()
    {
        var response = await factory.CreateClient().GetAsync(Preapproval("dev-x"), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    private static Uri Preapproval(string id, string action = "") => new($"{DevMercadoPagoEndpoints.Prefix}/{id}{action}", UriKind.Relative);

    /// <summary>Drains the outbox (also running in the background) until the member's state matches, at most 50 passes.</summary>
    private async Task<MeResponse> EventuallyAsync(HttpClient client, Func<MeResponse, bool> condition)
    {
        MeResponse me;
        var attempt = 0;
        do
        {
            await factory.DrainOutboxAsync();
            me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
        }
        while (!condition(me) && ++attempt < 50);

        return me;
    }
}

/// <summary>Silent renewal has its own lenient limit, so reloading the local app never hits the 5-per-minute sign-in limit.</summary>
public sealed class DevAuthSessionLimitFactory : DevAuthApiFactory
{
    public DevAuthSessionLimitFactory() => WithSetting("RateLimiting:Policies:sensitive:PermitLimit", "5");
}

public sealed class DevAuthSessionLimitTests(DevAuthSessionLimitFactory factory) : IClassFixture<DevAuthSessionLimitFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Session_ManyReloads_StayWithinItsOwnLimit()
    {
        var signUp = await LocalSignIn.DevClient(factory).PostAsJsonAsync(
            new Uri(DevAuthEndpoints.SignUpPath, UriKind.Relative),
            new { email = $"reload-{Guid.NewGuid():N}@example.test", password = "clave-segura-1", name = "Recarga" },
            Ct);
        var header = signUp.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith(DevAuthEndpoints.CookieName, StringComparison.Ordinal));
        var client = LocalSignIn.DevClient(factory);
        client.DefaultRequestHeaders.Add("Cookie", header[..header.IndexOf(';', StringComparison.Ordinal)]);

        for (var reload = 0; reload < 12; reload++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(new Uri(DevAuthEndpoints.SessionPath, UriKind.Relative), null, Ct)).StatusCode);
        }
    }
}

public sealed class LiveModeDevRoutesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task LiveMode_MapsNoLocalCheckoutRoutes()
    {
        var identity = TestIdentity.NewMember();
        await factory.SeedMemberAsync(identity: identity);

        var response = await factory.CreateClientAs(identity).PostAsync(
            new Uri($"{DevMercadoPagoEndpoints.Prefix}/dev-x/authorize", UriKind.Relative), null, TestContext.Current.CancellationToken);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }
}

/// <summary>Demo accounts that existed before the seed (signed in early, or seeded by an older version) end with their plan and role.</summary>
public sealed class SeedDemoStateTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static readonly Uri Seed = new(SeedRegistration.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rerun_RestoresTheDemoPlanAndTheAdminRole()
    {
        var adminClient = await AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync(Seed, null, Ct)).StatusCode);
        await factory.Members().UpdateManyAsync(
            m => m.Email == DemoAccounts.Socio.Email || m.Email == DemoAccounts.Admin.Email,
            Builders<MemberDocument>.Update.Set(m => m.Subscription, null).Set(m => m.IsAdmin, false),
            cancellationToken: Ct);
        await factory.Database.GetCollection<MongoDB.Bson.BsonDocument>("seedRuns").DeleteOneAsync(
            new MongoDB.Bson.BsonDocument("contributor", "members"), Ct);

        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsync(Seed, null, Ct)).StatusCode);

        var socio = await ApiJson.ContentAsync<MeResponse>(
            await (await factory.SignInAsync(DemoAccounts.Socio.Email, DevAuthApiFactory.DemoPassword)).GetAsync(new Uri("/api/v1/users/me", UriKind.Relative), Ct));
        var demoAdmin = await ApiJson.ContentAsync<MeResponse>(
            await (await factory.SignInAsync(DemoAccounts.Admin.Email, DevAuthApiFactory.DemoPassword)).GetAsync(new Uri("/api/v1/users/me", UriKind.Relative), Ct));
        Assert.Equal((PlanCode.Customer, true), (socio.Plan, socio.Entitled));
        Assert.True(demoAdmin.IsAdmin);
    }

    private async Task<HttpClient> AdminAsync()
    {
        var client = await factory.SignUpAsync();
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative), Ct));
        await factory.Members().UpdateOneAsync(m => m.PublicId == me.Id, Builders<MemberDocument>.Update.Set(m => m.IsAdmin, true), cancellationToken: Ct);
        return client;
    }
}
