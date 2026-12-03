using System.Net;
using System.Net.Http.Json;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Features.Admin;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class AdminMembersTests(ManualDispatchFactory factory) : IClassFixture<ManualDispatchFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => factory.Time.GetUtcNow();

    [Fact]
    public async Task List_Search_IsAPrefixOfNameOrEmail_CaseAndAccentInsensitive()
    {
        var (admin, _) = await AdminAsync();
        var token = Token();
        var byName = await SeedAsync($"Él{token} Uno");
        var byNameLower = await SeedAsync($"el{token} dos");
        var byEmail = await SeedAsync("Otro", email: $"el{token}@example.test");
        await SeedAsync($"Zeta el{token}");

        var page = await ListAsync(admin, $"?q=EL{Uri.EscapeDataString(token.ToUpperInvariant())}");

        Assert.Equal(3, page.Metadata.Pagination!.Total);
        Assert.Equal(
            new[] { byName.PublicId, byNameLower.PublicId, byEmail.PublicId }.Order(StringComparer.Ordinal),
            page.Content.Select(m => m.Id).Order(StringComparer.Ordinal));
        Assert.Equal(byEmail.Email, page.Content.Single(m => m.Id == byEmail.PublicId).Email);
    }

    [Fact]
    public async Task List_SearchWithRegexCharacters_IsEscapedAndAnchored()
    {
        var (admin, _) = await AdminAsync();
        var token = Token();
        var literal = await SeedAsync($"a.*{token}");
        await SeedAsync($"abc{token}");

        var page = await ListAsync(admin, $"?q={Uri.EscapeDataString("a.*" + token)}");
        var wildcard = await ListAsync(admin, $"?q={Uri.EscapeDataString(".*")}");

        Assert.Equal(literal.PublicId, Assert.Single(page.Content).Id);
        Assert.Equal(0, wildcard.Metadata.Pagination!.Total);
    }

    [Fact]
    public async Task List_StatusFilters_MatchSubscriptionStateAndCurrentComplimentaryAccess()
    {
        var (admin, _) = await AdminAsync();
        var token = Token();
        var none = await SeedAsync($"{token} none");
        var active = await SeedAsync($"{token} active", m => m.Subscription = Subscription(SubscriptionStatus.Active));
        var pastDue = await SeedAsync($"{token} pastdue", m => m.Subscription = Subscription(SubscriptionStatus.PastDue));
        var paused = await SeedAsync($"{token} paused", m => m.Subscription = Subscription(SubscriptionStatus.Paused));
        var cancelled = await SeedAsync($"{token} cancelled", m => m.Subscription = Subscription(SubscriptionStatus.Cancelled));
        var complimentary = await SeedAsync($"{token} comp", m => m.Complimentary = Complimentary(Now.AddDays(5)));
        var expired = await SeedAsync($"{token} expired", m => m.Complimentary = Complimentary(Now.AddDays(-1)));

        Assert.Equal(Ids(none, complimentary, expired), await IdsAsync(admin, token, "NONE"));
        Assert.Equal(Ids(active), await IdsAsync(admin, token, "ACTIVE"));
        Assert.Equal(Ids(pastDue), await IdsAsync(admin, token, "PAST_DUE"));
        Assert.Equal(Ids(paused), await IdsAsync(admin, token, "PAUSED"));
        Assert.Equal(Ids(cancelled), await IdsAsync(admin, token, "CANCELLED"));
        Assert.Equal(Ids(complimentary), await IdsAsync(admin, token, "COMPLIMENTARY"));
        var summary = (await ListAsync(admin, $"?q={token}&status=ACTIVE")).Content.Single();
        Assert.Equal((PlanCode.Customer, true, SubscriptionStatus.Active), (summary.Plan!.Value, summary.Entitled, summary.SubscriptionStatus!.Value));
    }

    [Fact]
    public async Task List_PagesNewestFirstByDefault_AndSortsByEmail()
    {
        var (admin, _) = await AdminAsync();
        var token = Token();
        var seeded = new List<MemberDocument>();
        foreach (var (i, letter) in new[] { (0, "c"), (1, "a"), (2, "e"), (3, "b"), (4, "d") })
        {
            seeded.Add(await SeedAsync($"{token} {i}", m => m.CreatedAt = Now.AddMinutes(i).UtcDateTime, email: $"{token}{letter}@example.test"));
        }

        var first = await ListAsync(admin, $"?q={token}&limit=2");
        var second = await ListAsync(admin, $"?q={token}&limit=2&offset=2");
        var byEmail = await ListAsync(admin, $"?q={token}&sort=email&limit=5");

        Assert.Equal([seeded[4].PublicId, seeded[3].PublicId], first.Content.Select(m => m.Id));
        Assert.Equal([seeded[2].PublicId, seeded[1].PublicId], second.Content.Select(m => m.Id));
        Assert.Equal(new ApiPagination(0, 2, 5), first.Metadata.Pagination);
        Assert.Contains(first.Links, l => l.Rel == "next" && l.Href.Contains("offset=2", StringComparison.Ordinal));
        Assert.Equal(
            ["a", "b", "c", "d", "e"],
            byEmail.Content.Select(m => m.Email[token.Length..(token.Length + 1)]));
    }

    [Theory]
    [InlineData("?limit=101", "limit")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?offset=-1", "offset")]
    [InlineData("?sort=displayName", "sort")]
    [InlineData("?status=GOLD", "status")]
    public async Task List_InvalidParameters_Return400(string query, string field)
    {
        var (admin, _) = await AdminAsync();

        var response = await admin.GetAsync(new Uri($"/api/v1/admin/members{query}", UriKind.Relative), Ct);

        var body = await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal(field, body.Errors[0].Field);
    }

    [Fact]
    public async Task List_QueryOver100Characters_Returns400()
    {
        var (admin, _) = await AdminAsync();

        var response = await admin.GetAsync(new Uri($"/api/v1/admin/members?q={new string('a', 101)}", UriKind.Relative), Ct);

        Assert.Equal("q", (await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task Get_ReturnsTheDetail_AndUnknownIs404()
    {
        var (admin, _) = await AdminAsync();
        var member = await SeedAsync("Detalle", m =>
        {
            m.TrialUsed = true;
            m.Subscription = Subscription(SubscriptionStatus.Paused);
            m.Complimentary = Complimentary(Now.AddDays(3));
        });

        var detail = await ApiJson.ContentAsync<AdminMemberDetail>(await admin.GetAsync(MemberUri(member.PublicId), Ct));
        var missing = await admin.GetAsync(MemberUri(Guid.NewGuid().ToString()), Ct);

        Assert.Equal((member.PublicId, true, PlanCode.Business, true), (detail.Id, detail.Entitled, detail.Plan!.Value, detail.TrialUsed));
        Assert.Equal(SubscriptionStatus.Paused, detail.Subscription!.Status);
        Assert.Equal("admin-x", detail.Complimentary!.GrantedBy);
        await HttpAssert.ErrorAsync(missing, HttpStatusCode.NotFound, MembersErrorCodes.MemberNotFound);
    }

    [Fact]
    public async Task GrantComplimentary_MakesTheMemberEntitled_KeepsThePaidSubscription_AndAudits()
    {
        var (admin, adminMember) = await AdminAsync();
        var identity = TestIdentity.NewMember();
        var target = await factory.SeedMemberAsync(m => m.Subscription = Subscription(SubscriptionStatus.Paused), identity);

        var response = await admin.PostAsJsonAsync(ComplimentaryUri(target.PublicId), new { months = 3, plan = "BUSINESS" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await ApiJson.ContentAsync<AdminMemberDetail>(response);
        Assert.Equal(new AdminComplimentary(PlanCode.Business, BusinessTime.AddMonths(Now, 3), adminMember.PublicId), detail.Complimentary);
        var me = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientAs(identity).GetAsync(new Uri("/api/v1/users/me", UriKind.Relative), Ct));
        Assert.True(me.Entitled);
        Assert.Equal(PlanCode.Business, me.Plan);
        Assert.Equal(SubscriptionStatus.Paused, (await factory.FindMemberAsync(target.PublicId)).Subscription!.Status);
        AssertAudited(AuditActions.ComplimentaryGranted, adminMember.PublicId, target.PublicId);
    }

    [Fact]
    public async Task GrantComplimentary_Twice_ExtendsFromTheCurrentEnd()
    {
        var (admin, _) = await AdminAsync();
        var target = await SeedAsync("Extiende");

        await admin.PostAsJsonAsync(ComplimentaryUri(target.PublicId), new { months = 1, plan = "CUSTOMER" }, Ct);
        var second = await ApiJson.ContentAsync<AdminMemberDetail>(
            await admin.PostAsJsonAsync(ComplimentaryUri(target.PublicId), new { months = 2, plan = "PREMIUM" }, Ct));

        Assert.Equal(BusinessTime.AddMonths(BusinessTime.AddMonths(Now, 1), 2), second.Complimentary!.Until);
        Assert.Equal(PlanCode.Premium, second.Plan);
    }

    [Theory]
    [InlineData(0, "BUSINESS", "months")]
    [InlineData(25, "BUSINESS", "months")]
    [InlineData(3, "GOLD", "plan")]
    public async Task GrantComplimentary_InvalidBody_Returns400(int months, string plan, string field)
    {
        var (admin, _) = await AdminAsync();
        var target = await SeedAsync("Invalido");

        var response = await admin.PostAsJsonAsync(ComplimentaryUri(target.PublicId), new { months, plan }, Ct);

        Assert.Equal(field, (await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task GrantComplimentary_MonthsAsString_Returns400()
    {
        var (admin, _) = await AdminAsync();
        var target = await SeedAsync("Texto");
        using var body = new StringContent("""{ "months": "3", "plan": "BUSINESS" }""", Encoding.UTF8, "application/json");

        var response = await admin.PostAsync(ComplimentaryUri(target.PublicId), body, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        Assert.Null((await factory.FindMemberAsync(target.PublicId)).Complimentary);
    }

    [Fact]
    public async Task GrantComplimentary_UnknownMember_Returns404()
    {
        var (admin, _) = await AdminAsync();

        var response = await admin.PostAsJsonAsync(ComplimentaryUri(Guid.NewGuid().ToString()), new { months = 1, plan = "CUSTOMER" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, MembersErrorCodes.MemberNotFound);
    }

    [Fact]
    public async Task EndComplimentary_EndsAccess_ThenNothingToEnd()
    {
        var (admin, adminMember) = await AdminAsync();
        var target = await SeedAsync("Termina", m => m.Complimentary = Complimentary(Now.AddDays(10)));

        var ended = await admin.DeleteAsync(ComplimentaryUri(target.PublicId), Ct);
        var again = await admin.DeleteAsync(ComplimentaryUri(target.PublicId), Ct);
        var unknown = await admin.DeleteAsync(ComplimentaryUri(Guid.NewGuid().ToString()), Ct);

        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        Assert.Null((await factory.FindMemberAsync(target.PublicId)).Complimentary);
        await HttpAssert.ErrorAsync(again, HttpStatusCode.NotFound, AdminErrorCodes.ComplimentaryNotFound);
        await HttpAssert.ErrorAsync(unknown, HttpStatusCode.NotFound, MembersErrorCodes.MemberNotFound);
        AssertAudited(AuditActions.ComplimentaryEnded, adminMember.PublicId, target.PublicId);
    }

    [Fact]
    public async Task GrantAdmin_SetsTheFlag_AndSyncsAuth0ThroughTheOutbox()
    {
        var (admin, adminMember) = await AdminAsync();
        var target = await SeedAsync("Nuevo admin");

        var response = await admin.PutAsync(AdminRoleUri(target.PublicId), null, Ct);
        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True((await factory.FindMemberAsync(target.PublicId)).IsAdmin);
        await factory.Auth0.Received(1).SetAdminAsync(target.AuthSubject, true, Arg.Any<CancellationToken>());
        AssertAudited(AuditActions.AdminRoleGranted, adminMember.PublicId, target.PublicId);
    }

    [Fact]
    public async Task RevokeAdmin_TakesEffectOnTheNextRequest()
    {
        var (admin, _) = await AdminAsync();
        var (other, otherMember) = await AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(Stats, Ct)).StatusCode);

        var response = await admin.DeleteAsync(AdminRoleUri(otherMember.PublicId), Ct);
        var after = await other.GetAsync(Stats, Ct);
        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await HttpAssert.ErrorAsync(after, HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
        await factory.Auth0.Received(1).SetAdminAsync(otherMember.AuthSubject, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAdmin_Own_Returns409()
    {
        var (admin, adminMember) = await AdminAsync();

        var response = await admin.DeleteAsync(AdminRoleUri(adminMember.PublicId), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, AdminErrorCodes.CannotRevokeOwnAdmin);
        Assert.True((await factory.FindMemberAsync(adminMember.PublicId)).IsAdmin);
    }

    [Fact]
    public async Task AdminRole_UnknownMember_Returns404()
    {
        var (admin, _) = await AdminAsync();
        var unknown = Guid.NewGuid().ToString();

        await HttpAssert.ErrorAsync(await admin.PutAsync(AdminRoleUri(unknown), null, Ct), HttpStatusCode.NotFound, MembersErrorCodes.MemberNotFound);
        await HttpAssert.ErrorAsync(await admin.DeleteAsync(AdminRoleUri(unknown), Ct), HttpStatusCode.NotFound, MembersErrorCodes.MemberNotFound);
    }

    [Fact]
    public async Task EveryAdminRoute_DeniesNonAdminsAdminsWithoutMfaUnverifiedAndAnonymous()
    {
        var target = await SeedAsync("Objetivo");
        var member = factory.CreateClientAs(TestIdentity.NewMember(mfa: true));
        var noMfaIdentity = TestIdentity.NewMember();
        await factory.SeedMemberAsync(m => m.IsAdmin = true, noMfaIdentity);
        var unverifiedIdentity = TestIdentity.NewMember(emailVerified: false, mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, unverifiedIdentity);

        foreach (var (method, uri) in Routes(target.PublicId))
        {
            await HttpAssert.ErrorAsync(await SendAsync(member, method, uri), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
            await HttpAssert.ErrorAsync(await SendAsync(factory.CreateClientAs(noMfaIdentity), method, uri), HttpStatusCode.Forbidden, AccessCodes.MfaRequired);
            await HttpAssert.ErrorAsync(await SendAsync(factory.CreateClientAs(unverifiedIdentity), method, uri), HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
            await HttpAssert.ErrorAsync(await SendAsync(factory.CreateClient(), method, uri), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        }

        Assert.False((await factory.FindMemberAsync(target.PublicId)).IsAdmin);
    }

    [Fact]
    public async Task NameKeyMigration_BackfillsMissingKeys()
    {
        var members = factory.Database.GetCollection<BsonDocument>(MembersCollections.Members);
        var id = Guid.NewGuid().ToString();
        await members.InsertOneAsync(
            new BsonDocument { ["publicId"] = id, ["authSubject"] = $"auth0|{id}", ["displayName"] = "Ágata Íñiguez", ["isAdmin"] = false },
            cancellationToken: Ct);

        var migration = new NameKeyMigration();
        await migration.UpAsync(factory.Database, Ct);
        await migration.UpAsync(factory.Database, Ct);

        Assert.Equal("members-002-name-key", migration.Id);
        Assert.Equal("agata iniguez", (await members.Find(new BsonDocument("publicId", id)).SingleAsync(Ct))["nameKey"].AsString);
        Assert.Equal(0, await members.CountDocumentsAsync(new BsonDocument("nameKey", new BsonDocument("$exists", false)), cancellationToken: Ct));
    }

    [Fact]
    public async Task Indexes_BackTheAdminQueries()
    {
        var indexes = (await (await factory.Database.GetCollection<BsonDocument>(MembersCollections.Members).Indexes.ListAsync(Ct)).ToListAsync(Ct))
            .ToDictionary(i => i["name"].AsString, i => i["key"].AsBsonDocument);

        Assert.Equal(new BsonDocument("nameKey", 1), indexes["nameKey"]);
        Assert.Equal(new BsonDocument { ["createdAt"] = -1, ["publicId"] = 1 }, indexes["createdAt_publicId"]);
        Assert.Equal(
            new BsonDocument { ["subscription.status"] = 1, ["createdAt"] = -1, ["publicId"] = 1 },
            indexes["subscriptionStatus_createdAt_publicId"]);
        Assert.False(indexes.ContainsKey(SubscriptionStatusIndexMigration.ReplacedIndexName));
        Assert.Equal(new BsonDocument("complimentary.until", 1), indexes["complimentaryUntil"]);
        Assert.Equal(new BsonDocument { ["emailExact"] = 1, ["publicId"] = 1 }, indexes["emailExact_publicId"]);
    }

    [Fact]
    public async Task SubscriptionStatusIndexMigration_ReplacesTheOldIndex()
    {
        var indexes = factory.Database.GetCollection<BsonDocument>(MembersCollections.Members).Indexes;
        await indexes.DropOneAsync(MembersIndexes.SubscriptionStatus.Options.Name, Ct);
        await indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(
                new BsonDocument { ["subscription.status"] = 1, ["createdAt"] = -1 },
                new CreateIndexOptions { Name = SubscriptionStatusIndexMigration.ReplacedIndexName }),
            cancellationToken: Ct);

        var migration = new SubscriptionStatusIndexMigration();
        await migration.UpAsync(factory.Database, Ct);
        await migration.UpAsync(factory.Database, Ct);

        var names = (await (await indexes.ListAsync(Ct)).ToListAsync(Ct)).Select(i => i["name"].AsString).ToList();
        Assert.Contains(MembersIndexes.SubscriptionStatus.Options.Name, names);
        Assert.DoesNotContain(SubscriptionStatusIndexMigration.ReplacedIndexName, names);
    }

    private static readonly Uri Stats = new("/api/v1/admin/stats/members", UriKind.Relative);

    private static Uri MemberUri(string id) => new($"/api/v1/admin/members/{id}", UriKind.Relative);

    private static Uri ComplimentaryUri(string id) => new($"/api/v1/admin/members/{id}/complimentary", UriKind.Relative);

    private static Uri AdminRoleUri(string id) => new($"/api/v1/admin/members/{id}/roles/admin", UriKind.Relative);

    private static IEnumerable<(HttpMethod Method, Uri Uri)> Routes(string id) =>
    [
        (HttpMethod.Get, new Uri("/api/v1/admin/members", UriKind.Relative)),
        (HttpMethod.Get, MemberUri(id)),
        (HttpMethod.Post, ComplimentaryUri(id)),
        (HttpMethod.Delete, ComplimentaryUri(id)),
        (HttpMethod.Put, AdminRoleUri(id)),
        (HttpMethod.Delete, AdminRoleUri(id)),
        (HttpMethod.Get, Stats),
    ];

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { months = 1, plan = "CUSTOMER" });
        }

        return client.SendAsync(request, Ct);
    }

    private async Task<(HttpClient Client, MemberDocument Member)> AdminAsync()
    {
        var identity = TestIdentity.NewMember(name: "Admin", mfa: true);
        var member = await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return (factory.CreateClientAs(identity), member);
    }

    private Task<MemberDocument> SeedAsync(string name, Action<MemberDocument>? configure = null, string? email = null)
    {
        var identity = TestIdentity.NewMember(name: name);
        return factory.SeedMemberAsync(configure, email is null ? identity : identity with { Email = email });
    }

    private static async Task<ApiResponse<List<AdminMemberSummary>>> ListAsync(HttpClient admin, string query)
    {
        var response = await admin.GetAsync(new Uri($"/api/v1/admin/members{query}", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiJson.EnvelopeAsync<List<AdminMemberSummary>>(response);
    }

    private static async Task<List<string>> IdsAsync(HttpClient admin, string token, string status) =>
        [.. (await ListAsync(admin, $"?q={token}&status={status}&limit=100")).Content.Select(m => m.Id).Order(StringComparer.Ordinal)];

    private static List<string> Ids(params MemberDocument[] members) => [.. members.Select(m => m.PublicId).Order(StringComparer.Ordinal)];

    private void AssertAudited(string action, string actor, string target) =>
        Assert.Contains(
            factory.Logs.InCategory(AuditLog.Category),
            e => Equals(e.State["Action"], action) && Equals(e.State["ActorMemberId"], actor) && Equals(e.State["TargetMemberId"], target)
                && e.State["CorrelationId"] is string correlation && correlation != "none");

    private static SubscriptionState Subscription(SubscriptionStatus status) => new() { Status = status, Plan = PlanCode.Customer };

    private static ComplimentaryAccess Complimentary(DateTimeOffset until) =>
        new() { Plan = PlanCode.Business, Until = until.UtcDateTime, GrantedBy = "admin-x" };

    private static string Token() => "t" + Guid.NewGuid().ToString("N")[..10];
}

public sealed class AdminStatsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Stats_CountsTotalEntitledPayingAndComplimentary()
    {
        var now = factory.Time.GetUtcNow();
        var adminIdentity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, adminIdentity);
        await Seed(SubscriptionStatus.Active, null);
        await Seed(SubscriptionStatus.PastDue, null);
        await Seed(SubscriptionStatus.Cancelled, null, accessUntil: now.AddDays(2));
        await Seed(SubscriptionStatus.Cancelled, null, accessUntil: now.AddDays(-2));
        await Seed(SubscriptionStatus.Paused, null);
        await Seed(null, now.AddDays(5));
        await Seed(SubscriptionStatus.Active, now.AddDays(5));
        await Seed(null, now.AddDays(-5));
        await Seed(null, null);

        var response = await factory.CreateClientAs(adminIdentity)
            .GetAsync(new Uri("/api/v1/admin/stats/members", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(new MemberStatsResponse(10, 5, 4, 2), await ApiJson.ContentAsync<MemberStatsResponse>(response));

        Task Seed(SubscriptionStatus? status, DateTimeOffset? complimentaryUntil, DateTimeOffset? accessUntil = null) =>
            factory.SeedMemberAsync(m =>
            {
                m.Subscription = status is { } s ? new SubscriptionState { Status = s, Plan = PlanCode.Customer, AccessUntil = accessUntil?.UtcDateTime } : null;
                m.Complimentary = complimentaryUntil is { } until
                    ? new ComplimentaryAccess { Plan = PlanCode.Premium, Until = until.UtcDateTime, GrantedBy = "a" }
                    : null;
            });
    }
}

public sealed class AdminComplimentaryConflictTests(ProbedMembersFactory factory) : IClassFixture<ProbedMembersFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GrantComplimentary_MemberChangedBetweenReadAndWrite_Returns409()
    {
        var adminIdentity = TestIdentity.NewMember(name: "Admin", mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, adminIdentity);
        var target = await factory.SeedMemberAsync();
        factory.Probe.BeforeSetComplimentary[target.PublicId] = () => factory.Members().UpdateOneAsync(
            m => m.PublicId == target.PublicId, Builders<MemberDocument>.Update.Inc(m => m.Version, 1), cancellationToken: Ct);

        var response = await factory.CreateClientAs(adminIdentity).PostAsJsonAsync(
            new Uri($"/api/v1/admin/members/{target.PublicId}/complimentary", UriKind.Relative), new { months = 1, plan = "CUSTOMER" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, AdminErrorCodes.ConcurrentUpdate);
        var stored = await factory.FindMemberAsync(target.PublicId);
        Assert.Null(stored.Complimentary);
        Assert.Equal(target.Version + 1, stored.Version);
    }
}

/// <summary>The admin list's queries, explained against the planner: each is served by an index, sorted in it.</summary>
public sealed class AdminMembersQueryPlanTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (await factory.Members().CountDocumentsAsync(FilterDefinition<MemberDocument>.Empty, cancellationToken: Ct) > 0)
        {
            return;
        }

        var seeds = Enumerable.Repeat<SubscriptionStatus?>(SubscriptionStatus.Paused, 40)
            .Concat(Enumerable.Repeat<SubscriptionStatus?>(SubscriptionStatus.Active, 3))
            .Concat(Enumerable.Repeat<SubscriptionStatus?>(null, 3));
        foreach (var status in seeds)
        {
            factory.Time.Advance(TimeSpan.FromMinutes(1));
            await factory.SeedMemberAsync(m => m.Subscription = status is { } s ? new SubscriptionState { Status = s, Plan = PlanCode.Customer } : null);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("ACTIVE")]
    [InlineData("NONE")]
    public async Task List_StatusFilter_UsesTheStatusIndexWithoutAnInMemorySort(string status)
    {
        var plan = await ExplainAsync(new AdminMemberSearch(Q: null, Status: status));

        AssertIndexedWithoutSort(plan);
        Assert.Contains(MembersIndexes.SubscriptionStatus.Options.Name, Values(plan, "indexName"));
    }

    [Fact]
    public async Task List_DefaultSort_UsesTheCreatedAtIndexWithoutAnInMemorySort()
    {
        var plan = await ExplainAsync(new AdminMemberSearch(Q: null, Status: null));

        AssertIndexedWithoutSort(plan);
        Assert.Contains("createdAt_publicId", Values(plan, "indexName"));
    }

    private async Task<BsonDocument> ExplainAsync(AdminMemberSearch search)
    {
        var members = factory.Members();
        var args = new RenderArgs<MemberDocument>(members.DocumentSerializer, members.Settings.SerializerRegistry);
        var defaultSort = new SortField(AdminMembersQueries.SortCreatedAt, Descending: true);
        var command = new BsonDocument
        {
            ["explain"] = new BsonDocument
            {
                ["find"] = MembersCollections.Members,
                ["filter"] = AdminMembersQueries.BuildFilter(search, factory.Time.GetUtcNow()).Render(args),
                ["sort"] = AdminMembersQueries.BuildSort([defaultSort]).Render(args),
                ["limit"] = 20,
            },
            ["verbosity"] = "queryPlanner",
        };
        var result = await factory.Database.RunCommandAsync<BsonDocument>(command, cancellationToken: Ct);
        return result["queryPlanner"]["winningPlan"].AsBsonDocument;
    }

    private static void AssertIndexedWithoutSort(BsonDocument plan)
    {
        var stages = Values(plan, "stage");
        Assert.Contains("IXSCAN", stages);
        Assert.DoesNotContain("SORT", stages);
        Assert.DoesNotContain("COLLSCAN", stages);
    }

    private static List<string> Values(BsonValue node, string key) => node switch
    {
        BsonDocument document => [.. document.Elements.SelectMany(e =>
            e.Name == key && e.Value.IsString ? [e.Value.AsString] : Values(e.Value, key))],
        BsonArray array => [.. array.SelectMany(item => Values(item, key))],
        _ => [],
    };
}
