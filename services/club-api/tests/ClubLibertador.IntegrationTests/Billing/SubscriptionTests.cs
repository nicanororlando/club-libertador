using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Billing;

/// <summary>The outbox and the billing jobs are run by the tests; Mercado Pago is <see cref="InMemoryMercadoPago"/>.</summary>
public sealed class BillingFactory : ApiFactory
{
    public BillingFactory() => WithoutHostedService<OutboxBackgroundService>().WithoutHostedService<BillingJobsHostedService>();
}

public sealed class SubscriptionTests(BillingFactory factory) : IClassFixture<BillingFactory>
{
    private static readonly Uri Checkout = new("/api/v1/users/me/subscription/checkout", UriKind.Relative);
    private static readonly Uri Sync = new("/api/v1/users/me/subscription/sync", UriKind.Relative);
    private static readonly Uri Pause = new("/api/v1/users/me/subscription/pause", UriKind.Relative);
    private static readonly Uri Resume = new("/api/v1/users/me/subscription/resume", UriKind.Relative);
    private static readonly Uri Subscription = new("/api/v1/users/me/subscription", UriKind.Relative);
    private static readonly Uri Payments = new("/api/v1/users/me/payments", UriKind.Relative);
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checkout_FirstSubscription_Returns201WithTheTrialAndTheReturnUrl()
    {
        var (client, member) = await MemberAsync();

        var response = await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var checkout = await ApiJson.ContentAsync<CheckoutResponse>(response);
        var (request, key) = Assert.Single(factory.MercadoPago.Created, c => c.Request.ExternalReference == checkout.CheckoutId);
        Assert.Equal(checkout.CheckoutId, key);
        Assert.Equal((member.Email, 5900, "Club Libertador – Customer"), (request.PayerEmail, request.AmountArs, request.Reason));
        Assert.Equal($"{ApiFactory.AppPublicUrl}/membresia?checkout={checkout.CheckoutId}", request.BackUrl);
        var trialEnd = factory.Time.GetUtcNow().AddMonths(1);
        Assert.Equal(trialEnd, request.StartDate);
        Assert.StartsWith("https://www.mercadopago.com.ar/", checkout.CheckoutUrl, StringComparison.Ordinal);
        var stored = await factory.FindSubscriptionAsync(checkout.CheckoutId);
        Assert.Equal((BillingSubscriptionStatus.Pending, member.PublicId, trialEnd.UtcDateTime), (stored.Status, stored.MemberId, stored.TrialEndsAt));
        Assert.Equal(factory.MercadoPago.PreapprovalFor(checkout.CheckoutId), stored.MpPreapprovalId);
    }

    [Fact]
    public async Task Checkout_TrialAlreadyUsed_StartsChargingNow()
    {
        var (client, _) = await MemberAsync(m => m.TrialUsed = true);

        var checkout = await CheckoutAsync(client, "BUSINESS");

        var request = factory.MercadoPago.Created.Single(c => c.Request.ExternalReference == checkout.CheckoutId).Request;
        Assert.Equal((factory.Time.GetUtcNow(), 9900), (request.StartDate, request.AmountArs));
        Assert.Null((await factory.FindSubscriptionAsync(checkout.CheckoutId)).TrialEndsAt);
    }

    [Fact]
    public async Task Checkout_AgainWhilePending_CancelsTheFirstAtMercadoPagoAndReplacesIt()
    {
        var (client, _) = await MemberAsync();
        var first = await CheckoutAsync(client, "CUSTOMER");

        var second = await CheckoutAsync(client, "CUSTOMER");

        Assert.NotEqual(first.CheckoutId, second.CheckoutId);
        Assert.Equal(BillingSubscriptionStatus.Cancelled, (await factory.FindSubscriptionAsync(first.CheckoutId)).Status);
        Assert.Contains((factory.MercadoPago.PreapprovalFor(first.CheckoutId), PreapprovalStatus.Cancelled), factory.MercadoPago.StatusUpdates);
    }

    [Theory]
    [InlineData(BillingSubscriptionStatus.Active)]
    [InlineData(BillingSubscriptionStatus.PastDue)]
    public async Task Checkout_SamePlanAlreadyRunning_Returns409(BillingSubscriptionStatus status)
    {
        var (client, member) = await MemberAsync();
        await factory.SeedSubscriptionAsync(member.PublicId, status, PlanCode.Customer);

        var response = await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, BillingErrorCodes.SubscriptionActive);
    }

    [Fact]
    public async Task PlanChange_NoTrial_AndActivationCancelsTheOldSubscription()
    {
        var (client, member) = await MemberAsync(m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer });
        var old = await factory.SeedSubscriptionAsync(member.PublicId, BillingSubscriptionStatus.Active, PlanCode.Customer);

        var change = await CheckoutAsync(client, "BUSINESS");
        var pending = await factory.FindSubscriptionAsync(change.CheckoutId);
        Assert.Equal((old.PublicId, (DateTime?)null), (pending.ReplacesSubscriptionId, pending.TrialEndsAt));
        factory.MercadoPago.SetStatus(pending.MpPreapprovalId!, PreapprovalStatus.Authorized);

        var synced = await ApiJson.ContentAsync<SubscriptionResponse?>(await client.PostAsync(Sync, null, Ct));
        await factory.DrainOutboxAsync();

        Assert.Equal((change.CheckoutId, BillingSubscriptionStatus.Active, PlanCode.Business), (synced!.Id, synced.Status, synced.Plan));
        var replaced = await factory.FindSubscriptionAsync(old.PublicId);
        Assert.Equal((BillingSubscriptionStatus.Cancelled, factory.Time.GetUtcNow().UtcDateTime), (replaced.Status, replaced.AccessUntil));
        Assert.Contains((old.MpPreapprovalId!, PreapprovalStatus.Cancelled), factory.MercadoPago.StatusUpdates);
        Assert.Equal(0, await factory.CountEventsAsync(nameof(SubscriptionCancelled), member.PublicId));
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
        Assert.Equal((PlanCode.Business, true, SubscriptionStatus.Active), (me.Plan, me.Entitled, me.Subscription!.Status));
    }

    [Fact]
    public async Task Sync_AfterPayingTheTrialCheckout_ActivatesAndTheMemberIsEntitled()
    {
        var (client, member) = await MemberAsync();
        var checkout = await CheckoutAsync(client, "CUSTOMER");
        factory.MercadoPago.SetStatus(factory.MercadoPago.PreapprovalFor(checkout.CheckoutId), PreapprovalStatus.Authorized);

        var response = await client.PostAsync(Sync, null, Ct);
        await factory.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var trialEnd = factory.Time.GetUtcNow().AddMonths(1);
        var synced = await ApiJson.ContentAsync<SubscriptionResponse?>(response);
        Assert.Equal((BillingSubscriptionStatus.Active, trialEnd), (synced!.Status, synced.TrialEndsAt));
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
        Assert.Equal((true, PlanCode.Customer, false, trialEnd), (me.Entitled, me.Plan, me.TrialAvailable, me.Subscription!.TrialEndsAt));
        Assert.Equal(1, await factory.CountEventsAsync(nameof(SubscriptionActivated), member.PublicId));
    }

    [Fact]
    public async Task Sync_CheckoutStillUnpaid_ReturnsNull()
    {
        var (client, _) = await MemberAsync();
        await CheckoutAsync(client, "CUSTOMER");

        var synced = await ApiJson.ContentAsync<SubscriptionResponse?>(await client.PostAsync(Sync, null, Ct));

        Assert.Null(synced);
    }

    [Fact]
    public async Task Sync_CheckoutRejectedAtMercadoPago_ClosesItWithoutMemberEvents()
    {
        var (client, member) = await MemberAsync();
        var checkout = await CheckoutAsync(client, "PREMIUM");
        factory.MercadoPago.SetStatus(factory.MercadoPago.PreapprovalFor(checkout.CheckoutId), PreapprovalStatus.Cancelled);

        await client.PostAsync(Sync, null, Ct);

        Assert.Equal(BillingSubscriptionStatus.Cancelled, (await factory.FindSubscriptionAsync(checkout.CheckoutId)).Status);
        Assert.Equal(0, await factory.CountEventsAsync(nameof(SubscriptionCancelled), member.PublicId));
    }

    [Fact]
    public async Task Pause_Active_PausesForTheMonthsAndTheMemberLosesAccess()
    {
        var (client, member) = await MemberAsync(m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer });
        var active = await factory.SeedSubscriptionAsync(member.PublicId);

        var response = await client.PostAsJsonAsync(Pause, new { months = 2 }, Ct);
        await factory.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paused = await ApiJson.ContentAsync<SubscriptionResponse>(response);
        Assert.Equal((BillingSubscriptionStatus.Paused, factory.Time.GetUtcNow().AddMonths(2)), (paused.Status, paused.PausedUntil));
        Assert.Contains((active.MpPreapprovalId!, PreapprovalStatus.Paused), factory.MercadoPago.StatusUpdates);
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
        Assert.Equal((SubscriptionStatus.Paused, false), (me.Subscription!.Status, me.Entitled));
    }

    [Fact]
    public async Task Pause_NotActive_Returns409_AndInvalidMonths_Returns400()
    {
        var (client, member) = await MemberAsync();
        await factory.SeedSubscriptionAsync(member.PublicId, BillingSubscriptionStatus.PastDue);

        await HttpAssert.ErrorAsync(await client.PostAsJsonAsync(Pause, new { months = 1 }, Ct), HttpStatusCode.Conflict, BillingErrorCodes.SubscriptionNotActive);
        var invalid = await HttpAssert.ErrorAsync(await client.PostAsJsonAsync(Pause, new { months = 13 }, Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal("months", invalid.Errors[0].Field);
    }

    [Fact]
    public async Task Pause_MercadoPagoDown_Returns503AndChangesNothing()
    {
        var (client, member) = await MemberAsync();
        var active = await factory.SeedSubscriptionAsync(member.PublicId);
        factory.MercadoPago.UnavailableFor[active.MpPreapprovalId!] = true;

        var response = await client.PostAsJsonAsync(Pause, new { months = 1 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.ServiceUnavailable, MercadoPagoRegistration.ErrorCode);
        Assert.Equal(BillingSubscriptionStatus.Active, (await factory.FindSubscriptionAsync(active.PublicId)).Status);
    }

    [Fact]
    public async Task Resume_Paused_ActivatesAgain_AndNotPaused_Returns409()
    {
        var (client, member) = await MemberAsync();
        var paused = await factory.SeedSubscriptionAsync(
            member.PublicId, BillingSubscriptionStatus.Paused, configure: s => s.PausedUntil = factory.Time.GetUtcNow().AddMonths(1).UtcDateTime);

        var resumed = await ApiJson.ContentAsync<SubscriptionResponse>(await client.PostAsync(Resume, null, Ct));
        await factory.DrainOutboxAsync();

        Assert.Equal((BillingSubscriptionStatus.Active, (DateTimeOffset?)null), (resumed.Status, resumed.PausedUntil));
        Assert.Contains((paused.MpPreapprovalId!, PreapprovalStatus.Authorized), factory.MercadoPago.StatusUpdates);
        Assert.Equal(SubscriptionStatus.Active, (await factory.FindMemberAsync(member.PublicId)).Subscription!.Status);
        await HttpAssert.ErrorAsync(await client.PostAsync(Resume, null, Ct), HttpStatusCode.Conflict, BillingErrorCodes.SubscriptionNotPaused);
    }

    [Fact]
    public async Task Cancel_KeepsAccessUntilThePaidPeriodEnds()
    {
        var (client, member) = await MemberAsync();
        var paidThrough = factory.Time.GetUtcNow().AddDays(20).UtcDateTime;
        var active = await factory.SeedSubscriptionAsync(member.PublicId, configure: s => s.PaidThrough = paidThrough);

        var response = await client.DeleteAsync(Subscription, Ct);
        await factory.DrainOutboxAsync();

        var cancelled = await ApiJson.ContentAsync<SubscriptionResponse>(response);
        Assert.Equal((BillingSubscriptionStatus.Cancelled, paidThrough), (cancelled.Status, cancelled.AccessUntil!.Value.UtcDateTime));
        Assert.Contains((active.MpPreapprovalId!, PreapprovalStatus.Cancelled), factory.MercadoPago.StatusUpdates);
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(Me, Ct));
        Assert.Equal((SubscriptionStatus.Cancelled, true), (me.Subscription!.Status, me.Entitled));
        await HttpAssert.ErrorAsync(await client.DeleteAsync(Subscription, Ct), HttpStatusCode.Conflict, BillingErrorCodes.NoActiveSubscription);
    }

    [Fact]
    public async Task Payments_ListsOnlyTheCallersNewestFirst()
    {
        var (client, member) = await MemberAsync();
        var subscription = await factory.SeedSubscriptionAsync(member.PublicId);
        var now = factory.Time.GetUtcNow().UtcDateTime;
        await factory.Payments().InsertManyAsync(
            [Payment(member.PublicId, subscription.PublicId, now.AddMonths(-1), BillingPaymentStatus.Approved),
             Payment(member.PublicId, subscription.PublicId, now, BillingPaymentStatus.Rejected),
             Payment(Guid.NewGuid().ToString(), "other", now, BillingPaymentStatus.Approved)],
            cancellationToken: Ct);

        var page = await ApiJson.EnvelopeAsync<IReadOnlyList<PaymentResponse>>(await client.GetAsync(new Uri("/api/v1/users/me/payments?limit=1", UriKind.Relative), Ct));

        Assert.Equal(2, page.Metadata.Pagination!.Total);
        var newest = Assert.Single(page.Content);
        Assert.Equal((BillingPaymentStatus.Rejected, PlanCode.Customer, 5900), (newest.Status, newest.Plan, newest.AmountArs));
        await HttpAssert.ErrorAsync(
            await client.GetAsync(new Uri("/api/v1/users/me/payments?limit=51", UriKind.Relative), Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
    }

    [Fact]
    public async Task Routes_Anonymous_Return401_AndUnverified_Return403()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Payments, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var unverified = TestIdentity.NewMember(emailVerified: false);
        await factory.SeedMemberAsync(identity: unverified);

        var response = await factory.CreateClientAs(unverified).PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
    }

    [Theory]
    [InlineData("{\"plan\":\"GOLD\"}")]
    [InlineData("{}")]
    public async Task Checkout_InvalidPlan_Returns400(string body)
    {
        var (client, _) = await MemberAsync();

        var response = await client.PostAsync(Checkout, new StringContent(body, System.Text.Encoding.UTF8, "application/json"), Ct);

        var error = await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal("plan", error.Errors[0].Field);
    }

    [Fact]
    public async Task Checkout_MercadoPagoDown_Returns503PaymentsUnavailable()
    {
        var (client, _) = await MemberAsync();
        factory.MercadoPago.Unavailable = true;
        try
        {
            await HttpAssert.ErrorAsync(
                await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct), HttpStatusCode.ServiceUnavailable, MercadoPagoRegistration.ErrorCode);
            await HttpAssert.ErrorAsync(await client.PostAsync(Sync, null, Ct), HttpStatusCode.ServiceUnavailable, MercadoPagoRegistration.ErrorCode);
        }
        finally
        {
            factory.MercadoPago.Unavailable = false;
        }
    }

    [Fact]
    public async Task Checkout_AccountDeletedWhileMercadoPagoCreatesThePreapproval_CancelsItAndReturns404()
    {
        var (client, member) = await MemberAsync();
        factory.MercadoPago.WhileCreating = _ => factory.Members().UpdateOneAsync(
            m => m.PublicId == member.PublicId,
            Builders<MemberDocument>.Update.Set(m => m.DeletionRequestedAt, factory.Time.GetUtcNow().UtcDateTime),
            cancellationToken: Ct);
        HttpResponseMessage response;
        try
        {
            response = await client.PostAsJsonAsync(Checkout, new { plan = "CUSTOMER" }, Ct);
        }
        finally
        {
            factory.MercadoPago.WhileCreating = null;
        }

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, "member_not_found");
        var checkout = await factory.Subscriptions().Find(s => s.MemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(BillingSubscriptionStatus.Cancelled, checkout.Status);
        Assert.Equal(PreapprovalStatus.Cancelled, factory.MercadoPago.Preapprovals[checkout.MpPreapprovalId!].Status);
    }

    [Fact]
    public async Task SubscriptionActions_SixthWithinAMinute_Returns429()
    {
        var (client, _) = await MemberAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Resume, null, Ct)).StatusCode);
        }

        await HttpAssert.ErrorAsync(await client.PostAsync(Resume, null, Ct), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Fact]
    public async Task Indexes_ExistOnTheBillingCollections()
    {
        _ = factory.Server;
        var subscriptions = await IndexNamesAsync(BillingCollections.Subscriptions);
        var payments = await IndexNamesAsync(BillingCollections.Payments);
        var events = await IndexNamesAsync(BillingCollections.Events);

        Assert.Superset(
            new HashSet<string> { "publicId_unique", "mpPreapprovalId_unique", "memberId_status", "status_pausedUntil_publicId", "status_createdAt_publicId" },
            subscriptions);
        Assert.Superset(new HashSet<string> { "mpPaymentId_unique", "memberId_paidAt_publicId" }, payments);
        Assert.Superset(new HashSet<string> { "notificationKey_unique", "dataId", "receivedAt_ttl" }, events);
    }

    private async Task<(HttpClient Client, MemberDocument Member)> MemberAsync(Action<MemberDocument>? configure = null)
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(configure, identity);
        return (factory.CreateClientAs(identity), member);
    }

    private static async Task<CheckoutResponse> CheckoutAsync(HttpClient client, string plan)
    {
        var response = await client.PostAsJsonAsync(Checkout, new { plan }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<CheckoutResponse>(response);
    }

    private static BillingPaymentDocument Payment(string memberId, string subscriptionId, DateTime paidAt, BillingPaymentStatus status) => new()
    {
        PublicId = Guid.NewGuid().ToString(),
        MemberId = memberId,
        SubscriptionId = subscriptionId,
        MpPaymentId = Guid.NewGuid().ToString(),
        Plan = PlanCode.Customer,
        AmountArs = 5900,
        Status = status,
        PaidAt = paidAt,
        CreatedAt = paidAt,
        UpdatedAt = paidAt,
    };

    private async Task<HashSet<string>> IndexNamesAsync(string collection)
    {
        var indexes = await (await factory.Database.GetCollection<MongoDB.Bson.BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        return [.. indexes.Select(i => i["name"].AsString)];
    }
}
