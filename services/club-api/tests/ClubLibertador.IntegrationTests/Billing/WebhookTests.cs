using System.Net;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Billing.Features.Webhooks;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Billing;

public sealed class WebhookTests(BillingFactory factory) : IClassFixture<BillingFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preapproval_Authorized_ActivatesTheCheckoutAfterReReadingMercadoPago()
    {
        var (member, checkout) = await PendingCheckoutAsync(trial: true);
        factory.MercadoPago.SetStatus(checkout.MpPreapprovalId!, PreapprovalStatus.Authorized);

        var response = await PostAsync(NewId(), MercadoPagoNotificationHandler.PreapprovalType, checkout.MpPreapprovalId!);
        await factory.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BillingSubscriptionStatus.Active, (await factory.FindSubscriptionAsync(checkout.PublicId)).Status);
        var stored = await factory.FindMemberAsync(member.PublicId);
        Assert.Equal((SubscriptionStatus.Active, PlanCode.Customer, true), (stored.Subscription!.Status, stored.Subscription.Plan, stored.TrialUsed));
        var notification = await Events().Find(e => e.DataId == checkout.MpPreapprovalId).SingleAsync(Ct);
        Assert.Equal(("applied", MercadoPagoNotificationHandler.PreapprovalType), (notification.Result, notification.Type));
    }

    [Fact]
    public async Task Preapproval_BodyClaimsAuthorizedButMercadoPagoSaysPending_ChangesNothing()
    {
        var (_, checkout) = await PendingCheckoutAsync();

        await PostAsync(NewId(), MercadoPagoNotificationHandler.PreapprovalType, checkout.MpPreapprovalId!, extra: ",\"status\":\"authorized\"");
        await factory.DrainOutboxAsync();

        Assert.Equal(BillingSubscriptionStatus.Pending, (await factory.FindSubscriptionAsync(checkout.PublicId)).Status);
    }

    [Fact]
    public async Task Replay_SameSignedNotificationWithAnotherBodyId_IsStoredAndProcessedOnce()
    {
        var (_, checkout) = await PendingCheckoutAsync();
        var preapprovalId = checkout.MpPreapprovalId!;
        var requestId = Guid.NewGuid().ToString();
        var signature = WebhookSignature.Sign(preapprovalId, requestId, ApiFactory.WebhookSecret, factory.Time.GetUtcNow());

        var first = await SendAsync(Body(NewId(), MercadoPagoNotificationHandler.PreapprovalType, preapprovalId), signature, requestId);
        var replay = await SendAsync(Body(NewId(), "point_integration_wh", preapprovalId), signature, requestId);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.StatusCode, replay.StatusCode));
        Assert.Equal(MercadoPagoNotificationHandler.PreapprovalType, (await Events().Find(e => e.DataId == preapprovalId).SingleAsync(Ct)).Type);
        Assert.Equal(1, await factory.Database.GetCollection<MongoDB.Bson.BsonDocument>("outbox").CountDocumentsAsync(
            new MongoDB.Bson.BsonDocument { ["type"] = nameof(MercadoPagoNotificationReceived), ["payload.dataId"] = preapprovalId },
            cancellationToken: Ct));
    }

    [Theory]
    [InlineData("other-secret", 0)]
    [InlineData(ApiFactory.WebhookSecret, 11)]
    [InlineData(null, 0)]
    public async Task InvalidOrStaleSignature_Returns401AndStoresNothing(string? secret, int minutesOld)
    {
        var signature = secret is null ? null : WebhookSignature.Sign("pre-x", "req-1", secret, factory.Time.GetUtcNow().AddMinutes(-minutesOld));

        var response = await SendAsync(Body(NewId(), MercadoPagoNotificationHandler.PreapprovalType, "pre-x"), signature, "req-1");

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, BillingErrorCodes.InvalidSignature);
        Assert.False(await Events().Find(e => e.DataId == "pre-x").AnyAsync(Ct));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"type\":\"subscription_preapproval\"}")]
    [InlineData("{\"data\":{\"id\":\"x\"}}")]
    public async Task MalformedNotification_Returns400(string body)
    {
        var response = await SendAsync(body, WebhookSignature.Sign("x", "r", ApiFactory.WebhookSecret, factory.Time.GetUtcNow()), "r");

        await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task QueryDataId_IsTheSignedOne()
    {
        var (_, checkout) = await PendingCheckoutAsync();
        var preapprovalId = checkout.MpPreapprovalId!;
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri($"{WebhookEndpoints.Path}?data.id={preapprovalId}&type=subscription_preapproval", UriKind.Relative))
        {
            Content = new StringContent("{\"action\":\"updated\"}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-signature", WebhookSignature.Sign(preapprovalId, "req-q", ApiFactory.WebhookSecret, factory.Time.GetUtcNow()));
        request.Headers.Add("x-request-id", "req-q");

        var response = await factory.CreateClient().SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await Events().Find(e => e.DataId == preapprovalId).AnyAsync(Ct));
    }

    [Fact]
    public async Task UnknownType_IsAcceptedAndIgnored()
    {
        var dataId = NewId();

        await PostAsync(NewId(), "point_integration_wh", dataId);
        await factory.DrainOutboxAsync();

        Assert.Equal("ignored", (await Events().Find(e => e.DataId == dataId).SingleAsync(Ct)).Result);
    }

    [Fact]
    public async Task Payment_Approved_RecordsItAndExtendsThePaidPeriod()
    {
        var (member, active) = await ActiveAsync();
        var paidAt = factory.Time.GetUtcNow();
        var payment = factory.MercadoPago.AddPayment(active.MpPreapprovalId!, AuthorizedPaymentStatus.Approved, paidAt);

        await PostAsync(NewId(), MercadoPagoNotificationHandler.AuthorizedPaymentType, payment.Id);
        await PostAsync(NewId(), MercadoPagoNotificationHandler.AuthorizedPaymentType, payment.Id);
        await factory.DrainOutboxAsync();

        var stored = await factory.Payments().Find(p => p.MpPaymentId == payment.Id).SingleAsync(Ct);
        Assert.Equal((BillingPaymentStatus.Approved, member.PublicId, 5900), (stored.Status, stored.MemberId, stored.AmountArs));
        var paidThrough = paidAt.AddMonths(1).UtcDateTime;
        Assert.Equal(paidThrough, (await factory.FindSubscriptionAsync(active.PublicId)).PaidThrough);
        Assert.Equal(paidThrough, (await factory.FindMemberAsync(member.PublicId)).Subscription!.PaidThrough);
        Assert.Equal(1, await factory.CountEventsAsync(nameof(PaymentSucceeded), member.PublicId));
    }

    [Fact]
    public async Task Payment_Rejected_IsPastDue_ThenALaterApprovalActivatesAgain()
    {
        var (member, active) = await ActiveAsync();
        var rejected = factory.MercadoPago.AddPayment(active.MpPreapprovalId!, AuthorizedPaymentStatus.Rejected, factory.Time.GetUtcNow());

        await PostAsync(NewId(), MercadoPagoNotificationHandler.AuthorizedPaymentType, rejected.Id);
        await factory.DrainOutboxAsync();

        Assert.Equal(BillingSubscriptionStatus.PastDue, (await factory.FindSubscriptionAsync(active.PublicId)).Status);
        var pastDue = await factory.FindMemberAsync(member.PublicId);
        Assert.Equal(SubscriptionStatus.PastDue, pastDue.Subscription!.Status);

        factory.MercadoPago.Payments[rejected.Id] = rejected with { Status = AuthorizedPaymentStatus.Approved };
        await PostAsync(NewId(), MercadoPagoNotificationHandler.AuthorizedPaymentType, rejected.Id);
        await factory.DrainOutboxAsync();

        Assert.Equal(BillingSubscriptionStatus.Active, (await factory.FindSubscriptionAsync(active.PublicId)).Status);
        Assert.Equal(SubscriptionStatus.Active, (await factory.FindMemberAsync(member.PublicId)).Subscription!.Status);
        Assert.Equal(BillingPaymentStatus.Approved, (await factory.Payments().Find(p => p.MpPaymentId == rejected.Id).SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task Preapproval_CancelledByMercadoPago_CancelsWithAccessUntilThePaidPeriod()
    {
        var paidThrough = factory.Time.GetUtcNow().AddDays(12).UtcDateTime;
        var (member, active) = await ActiveAsync(s => s.PaidThrough = paidThrough);
        factory.MercadoPago.SetStatus(active.MpPreapprovalId!, PreapprovalStatus.Cancelled);

        await PostAsync(NewId(), MercadoPagoNotificationHandler.PreapprovalType, active.MpPreapprovalId!);
        await factory.DrainOutboxAsync();

        var stored = await factory.FindMemberAsync(member.PublicId);
        Assert.Equal((SubscriptionStatus.Cancelled, paidThrough), (stored.Subscription!.Status, stored.Subscription.AccessUntil));
    }

    [Fact]
    public async Task Preapproval_PausedAtMercadoPago_PausesForAMonth()
    {
        var (member, active) = await ActiveAsync();
        factory.MercadoPago.SetStatus(active.MpPreapprovalId!, PreapprovalStatus.Paused);

        await PostAsync(NewId(), MercadoPagoNotificationHandler.PreapprovalType, active.MpPreapprovalId!);
        await factory.DrainOutboxAsync();

        var pausedUntil = factory.Time.GetUtcNow().AddMonths(1).UtcDateTime;
        Assert.Equal(pausedUntil, (await factory.FindSubscriptionAsync(active.PublicId)).PausedUntil);
        Assert.Equal((SubscriptionStatus.Paused, pausedUntil), ((await factory.FindMemberAsync(member.PublicId)).Subscription!.Status, (await factory.FindMemberAsync(member.PublicId)).Subscription!.PausedUntil));
    }

    [Fact]
    public async Task Handler_MercadoPagoDown_FailsSoTheOutboxRetries()
    {
        var (_, checkout) = await PendingCheckoutAsync();
        factory.MercadoPago.UnavailableFor[checkout.MpPreapprovalId!] = true;
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MercadoPagoNotificationHandler>();

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => handler.HandleAsync(
            new MercadoPagoNotificationReceived(NewId(), MercadoPagoNotificationHandler.PreapprovalType, checkout.MpPreapprovalId!), Ct));
    }

    [Fact]
    public async Task Handler_ResourceUnknownToMercadoPago_IsRecordedAsNotFound()
    {
        await PostAsync(NewId(), MercadoPagoNotificationHandler.AuthorizedPaymentType, "no-such-payment");
        await PostAsync(NewId(), MercadoPagoNotificationHandler.PreapprovalType, "no-such-preapproval");

        await factory.DrainOutboxAsync();

        Assert.Equal("not_found", (await Events().Find(e => e.DataId == "no-such-payment").SingleAsync(Ct)).Result);
    }

    private IMongoCollection<BillingEventDocument> Events() => factory.Database.GetCollection<BillingEventDocument>(BillingCollections.Events);

    private async Task<(MemberDocument Member, BillingSubscriptionDocument Checkout)> PendingCheckoutAsync(bool trial = false)
    {
        var member = await factory.SeedMemberAsync();
        var checkout = await factory.SeedSubscriptionAsync(member.PublicId, BillingSubscriptionStatus.Pending, configure: s =>
        {
            s.CreatedAt = factory.Time.GetUtcNow().UtcDateTime;
            s.TrialEndsAt = trial ? factory.Time.GetUtcNow().AddMonths(1).UtcDateTime : null;
        });
        factory.MercadoPago.SetStatus(checkout.MpPreapprovalId!, PreapprovalStatus.Pending);
        return (member, checkout);
    }

    private async Task<(MemberDocument Member, BillingSubscriptionDocument Subscription)> ActiveAsync(Action<BillingSubscriptionDocument>? configure = null)
    {
        var member = await factory.SeedMemberAsync(m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer });
        return (member, await factory.SeedSubscriptionAsync(member.PublicId, configure: configure));
    }

    private Task<HttpResponseMessage> PostAsync(string notificationId, string type, string dataId, string extra = "")
    {
        var requestId = Guid.NewGuid().ToString();
        return SendAsync(
            Body(notificationId, type, dataId, extra), WebhookSignature.Sign(dataId, requestId, ApiFactory.WebhookSecret, factory.Time.GetUtcNow()), requestId);
    }

    private async Task<HttpResponseMessage> SendAsync(string body, string? signature, string requestId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(WebhookEndpoints.Path, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (signature is not null)
        {
            request.Headers.Add("x-signature", signature);
        }

        request.Headers.Add("x-request-id", requestId);
        return await factory.CreateClient().SendAsync(request, Ct);
    }

    private static string Body(string id, string type, string dataId, string extra = "") =>
        $"{{\"id\":\"{id}\",\"type\":\"{type}\",\"action\":\"updated\",\"data\":{{\"id\":\"{dataId}\"}}{extra}}}";

    private static string NewId() => Guid.NewGuid().ToString("N");
}
