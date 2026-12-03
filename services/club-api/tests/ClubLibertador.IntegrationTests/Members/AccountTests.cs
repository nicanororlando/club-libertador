using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Members.Features.Account;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.IntegrationTests.Members;

/// <summary>The outbox is dispatched by the tests; every module's real personal-data source, Mercado Pago in memory.</summary>
public sealed class AccountFactory : ApiFactory
{
    public AccountFactory() => WithoutHostedService<OutboxBackgroundService>();
}

public sealed class AccountTests(AccountFactory factory) : IClassFixture<AccountFactory>
{
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);
    private static readonly Uri Export = new("/api/v1/users/me/export", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Export_ReturnsEverySourceAsAJsonFile()
    {
        var identity = TestIdentity.NewMember(name: "Ana Gómez");
        var member = await factory.SeedMemberAsync(
            m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Business },
            identity);
        var subscription = await factory.SeedSubscriptionAsync(member.PublicId, plan: PlanCode.Business);
        await factory.Payments().InsertOneAsync(
            new BillingPaymentDocument
            {
                PublicId = Guid.NewGuid().ToString(),
                MemberId = member.PublicId,
                SubscriptionId = subscription.PublicId,
                MpPaymentId = Guid.NewGuid().ToString(),
                Plan = PlanCode.Business,
                AmountArs = 5900,
                PaidAt = factory.Time.GetUtcNow().UtcDateTime,
            },
            cancellationToken: Ct);

        var response = await factory.CreateClientAs(identity).GetAsync(Export, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("club-libertador-datos.json", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;
        Assert.Equal(factory.Time.GetUtcNow(), body["generatedAt"]!.GetValue<DateTimeOffset>());
        var members = body["sections"]!["members"]!;
        Assert.Equal((member.PublicId, identity.Email, "Ana Gómez"), (members["id"]!.GetValue<string>(), members["email"]!.GetValue<string>(), members["displayName"]!.GetValue<string>()));
        Assert.Equal("BUSINESS", members["subscription"]!["plan"]!.GetValue<string>());
        Assert.Equal(5900, body["sections"]!["billing"]!["payments"]![0]!["amountArs"]!.GetValue<int>());
        Assert.Equal(subscription.PublicId, body["sections"]!["billing"]!["subscriptions"]![0]!["id"]!.GetValue<string>());
        Assert.Null(body["sections"]!["catalog"]);
    }

    [Fact]
    public async Task Export_Anonymous_Returns401()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Export, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Export_FourthWithinAnHour_Returns429()
    {
        var client = factory.CreateClientAs(TestIdentity.NewMember());
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Export, Ct)).StatusCode);
        }

        await HttpAssert.ErrorAsync(await client.GetAsync(Export, Ct), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("{\"confirm\":\"eliminar\"}")]
    [InlineData("not json")]
    public async Task Delete_WithoutTheTypedConfirmation_Returns400(string? body)
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);

        var response = await DeleteAsync(factory.CreateClientAs(identity), body);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, AccountErrorCodes.ConfirmationRequired);
        Assert.Null((await factory.FindMemberAsync(member.PublicId)).DeletionRequestedAt);
    }

    [Fact]
    public async Task Delete_FourthWithinAnHour_Returns429()
    {
        var client = factory.CreateClientAs(TestIdentity.NewMember());
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await DeleteAsync(client, "{}")).StatusCode);
        }

        await HttpAssert.ErrorAsync(await DeleteAsync(client, "{}"), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Fact]
    public async Task Delete_Anonymous_Returns401()
    {
        await HttpAssert.ErrorAsync(await DeleteAsync(factory.CreateClient(), Confirmed), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Delete_Confirmed_Returns202AndLocksTheAccountAtOnce()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        var client = factory.CreateClientAs(identity);

        var response = await DeleteAsync(client, Confirmed);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(factory.Time.GetUtcNow().UtcDateTime, (await factory.FindMemberAsync(member.PublicId)).DeletionRequestedAt);
        var deletion = await Deletions().Find(d => d.MemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal((identity.Subject, (DateTime?)null), (deletion.AuthSubject, deletion.CompletedAt));
        Assert.Equal(1, await CountEventsAsync(nameof(MemberDeletionRequested), member.PublicId));
        await HttpAssert.ErrorAsync(await client.GetAsync(Me, Ct), HttpStatusCode.Unauthorized, AccessCodes.AccountDeleted);
    }

    [Fact]
    public async Task Request_AlreadyInProgress_Returns409()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(m => m.DeletionRequestedAt = factory.Time.GetUtcNow().UtcDateTime, identity);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => factory.Get<AccountDeletionService>()
            .RequestAsync(member.PublicId, identity.Subject, new DeleteAccountRequest("ELIMINAR"), Ct));

        Assert.Equal(AccountErrorCodes.DeletionInProgress, exception.Code);
        Assert.False(await Deletions().Find(d => d.MemberId == member.PublicId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Dispatch_ErasesEverySourceDeletesTheIdentityAndTheMember_InOrder()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(m => m.BusinessPlanUntil = DateTime.MaxValue, identity);
        var subscription = await factory.SeedSubscriptionAsync(member.PublicId);
        Assert.Equal(HttpStatusCode.Accepted, (await DeleteAsync(factory.CreateClientAs(identity), Confirmed)).StatusCode);

        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        Assert.Single(factory.MercadoPago.StatusUpdates, u => u == (subscription.MpPreapprovalId!, PreapprovalStatus.Cancelled));
        var anonymized = await factory.FindSubscriptionAsync(subscription.PublicId);
        Assert.Equal((BillingSubscriptionStatus.Cancelled, "deleted"), (anonymized.Status, anonymized.MemberId));
        await factory.Auth0.Received(1).DeleteUserAsync(identity.Subject, Arg.Any<CancellationToken>());
        Assert.False(await factory.Members().Find(m => m.PublicId == member.PublicId).AnyAsync(Ct));
        Assert.True(await factory.Database.GetCollection<DeletedSubjectDocument>(MembersCollections.DeletedSubjects)
            .Find(d => d.AuthSubject == identity.Subject).AnyAsync(Ct));
        var deletion = await Deletions().Find(d => d.MemberId == member.PublicId).SingleAsync(Ct);
        Assert.NotNull(deletion.CompletedAt);
        Assert.Equal(["billing", "catalog", "members", "notifications", "redemption", "auth0", "member"], deletion.Steps.Select(s => s.Name));
        Assert.Equal(1, await CountEventsAsync(nameof(MemberDeleted), member.PublicId));
        Assert.Equal(1, await CountEventsAsync(nameof(BusinessEntitlementChanged), member.PublicId));
        await HttpAssert.ErrorAsync(await factory.CreateClientAs(identity).GetAsync(Me, Ct), HttpStatusCode.Unauthorized, AccessCodes.AccountDeleted);
    }

    [Fact]
    public async Task Dispatch_AStepFails_RetriesWithoutRepeatingFinishedSteps()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        var subscription = await factory.SeedSubscriptionAsync(member.PublicId);
        factory.Auth0.DeleteUserAsync(identity.Subject, Arg.Any<CancellationToken>())
            .Returns(
                _ => throw new DependencyUnavailableException("identity_unavailable"),
                _ => Task.FromResult(false));
        Assert.Equal(HttpStatusCode.Accepted, (await DeleteAsync(factory.CreateClientAs(identity), Confirmed)).StatusCode);

        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);
        var failed = await Deletions().Find(d => d.MemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(["billing", "catalog", "members", "notifications", "redemption"], failed.Steps.Select(s => s.Name));
        Assert.True(await factory.Members().Find(m => m.PublicId == member.PublicId).AnyAsync(Ct));

        factory.Time.Advance(TimeSpan.FromMinutes(1));
        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        Assert.Single(factory.MercadoPago.StatusUpdates, u => u.PreapprovalId == subscription.MpPreapprovalId);
        await factory.Auth0.Received(2).DeleteUserAsync(identity.Subject, Arg.Any<CancellationToken>());
        Assert.NotNull((await Deletions().Find(d => d.MemberId == member.PublicId).SingleAsync(Ct)).CompletedAt);
        Assert.False(await factory.Members().Find(m => m.PublicId == member.PublicId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Dispatch_Completed_DropsTheIdentitySubjectFromTheDeletionRecord()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        Assert.Equal(HttpStatusCode.Accepted, (await DeleteAsync(factory.CreateClientAs(identity), Confirmed)).StatusCode);

        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        var record = await RawDeletionAsync(member.PublicId);
        Assert.True(record["completedAt"].IsValidDateTime);
        Assert.False(record.Contains("authSubject"));
        Assert.DoesNotContain(identity.Subject, record.ToJson(), StringComparison.Ordinal);
        await factory.Auth0.Received(1).DeleteUserAsync(identity.Subject, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CompletedDeletionSubjectMigration_ClearsCompletedRecords_AndKeepsTheRunningOnes()
    {
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var done = new MemberDeletionDocument { MemberId = Guid.NewGuid().ToString(), AuthSubject = "google-oauth2|done", RequestedAt = now, CompletedAt = now };
        var running = new MemberDeletionDocument { MemberId = Guid.NewGuid().ToString(), AuthSubject = "google-oauth2|running", RequestedAt = now };
        await Deletions().InsertManyAsync([done, running], cancellationToken: Ct);

        var migration = new CompletedDeletionSubjectMigration();
        await migration.UpAsync(factory.Database, Ct);
        await migration.UpAsync(factory.Database, Ct);

        Assert.False((await RawDeletionAsync(done.MemberId)).Contains("authSubject"));
        Assert.Equal("google-oauth2|running", (await RawDeletionAsync(running.MemberId))["authSubject"].AsString);
    }

    [Fact]
    public async Task Handler_FirstSourceFails_NothingElseRuns()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        var subscription = await factory.SeedSubscriptionAsync(member.PublicId);
        factory.MercadoPago.UnavailableFor[subscription.MpPreapprovalId!] = true;
        await factory.Get<AccountDeletionService>().RequestAsync(member.PublicId, identity.Subject, new DeleteAccountRequest("ELIMINAR"), Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MemberDeletionRequestedHandler>();

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => handler.HandleAsync(new MemberDeletionRequested(member.PublicId), Ct));

        Assert.Empty((await Deletions().Find(d => d.MemberId == member.PublicId).SingleAsync(Ct)).Steps);
        await factory.Auth0.DidNotReceive().DeleteUserAsync(identity.Subject, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handler_CompletedOrUnknownDeletion_DoesNothing()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<MemberDeletionRequestedHandler>();
        var memberId = Guid.NewGuid().ToString();

        await handler.HandleAsync(new MemberDeletionRequested(memberId), Ct);

        Assert.False(await Deletions().Find(d => d.MemberId == memberId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Indexes_ExistOnMemberDeletionsAndDeletionRequestedAt()
    {
        _ = factory.Server;
        var deletions = await IndexNamesAsync(MembersCollections.MemberDeletions);
        var members = await IndexNamesAsync(MembersCollections.Members);

        Assert.Superset(new HashSet<string> { "memberId_unique", "completedAt_requestedAt", "completedAt_ttl" }, deletions);
        Assert.Contains("deletionRequestedAt_set", members);
    }

    private const string Confirmed = "{\"confirm\":\"ELIMINAR\"}";

    private static async Task<HttpResponseMessage> DeleteAsync(HttpClient client, string? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, Me);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, Ct);
    }

    private IMongoCollection<MemberDeletionDocument> Deletions() =>
        factory.Database.GetCollection<MemberDeletionDocument>(MembersCollections.MemberDeletions);

    private Task<BsonDocument> RawDeletionAsync(string memberId) =>
        factory.Database.GetCollection<BsonDocument>(MembersCollections.MemberDeletions).Find(new BsonDocument("memberId", memberId)).SingleAsync(Ct);

    private Task<long> CountEventsAsync(string type, string memberId) =>
        factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = type, ["payload.memberId"] = memberId }, cancellationToken: Ct);

    private async Task<HashSet<string>> IndexNamesAsync(string collection)
    {
        var indexes = await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        return [.. indexes.Select(i => i["name"].AsString)];
    }
}
