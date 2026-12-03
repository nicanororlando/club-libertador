using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Seed;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>The seed locally: Development with the local identity provider, so the demo accounts exist and can sign in.</summary>
public sealed class SeedTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static readonly Uri Seed = new(SeedRegistration.Path, UriKind.Relative);
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_AsAdmin_CreatesTheDataOnceThenNothing()
    {
        var client = await AdminClientAsync();
        await client.PostAsync(Seed, null, Ct);

        var second = await client.PostAsync(Seed, null, Ct);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var results = (await ApiJson.ContentAsync<SeedResponse>(second)).Contributors;
        Assert.Equal(["dev-identities", "members", "billing", "categories", "businesses", "promotions", "redemptions"], results.Select(r => r.Name));
        Assert.All(results, r => Assert.Equal(0, r.Created));
        var markers = await factory.Database.GetCollection<BsonDocument>("seedRuns").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(Ct);
        var created = markers.ToDictionary(m => m["contributor"].AsString, m => m["created"].AsInt32);
        Assert.Equal(DemoAccounts.All.Count, created["dev-identities"]);
        Assert.Equal(MembersSeedData.SyntheticCount + DemoAccounts.All.Count, created["members"]);
        Assert.Equal(3, created["billing"]);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount + 2, created["businesses"]);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount + 2, created["promotions"]);
        var businesses = BusinessesSeedContributor.SyntheticCount + 2;
        Assert.Equal(
            businesses * (RedemptionsSeedContributor.DevicesPerBusiness + (RedemptionsSeedContributor.TotalRedemptions / businesses)),
            created["redemptions"]);
        Assert.Equal(
            MembersSeedData.SyntheticCount,
            await factory.Members().CountDocumentsAsync(m => m.AuthSubject.StartsWith(MembersSeedData.SubjectPrefix), cancellationToken: Ct));
    }

    [Theory]
    [InlineData("socio@club.local", PlanCode.Customer, false)]
    [InlineData("comercio@club.local", PlanCode.Business, false)]
    [InlineData("premium@club.local", PlanCode.Premium, false)]
    [InlineData("admin@club.local", null, true)]
    [InlineData("nuevo@club.local", null, false)]
    public async Task DemoAccount_SignsInWithTheDemoPassword(string email, PlanCode? plan, bool isAdmin)
    {
        await (await AdminClientAsync()).PostAsync(Seed, null, Ct);

        var token = await SignInAsync(email, DevAuthApiFactory.DemoPassword);
        var me = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientWithToken(token).GetAsync(Me, Ct));

        Assert.Equal((email, true, plan, plan is not null, isAdmin), (me.Email, me.EmailVerified, me.Plan, me.Entitled, me.IsAdmin));
    }

    [Fact]
    public async Task Seed_Anonymous_Returns401()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().PostAsync(Seed, null, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Seed_NotAdmin_Returns403()
    {
        var token = await SignUpAsync($"socia-{Guid.NewGuid():N}@example.test");

        var response = await factory.CreateClientWithToken(token).PostAsync(Seed, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
    }

    [Fact]
    public async Task Seed_AnotherRunHoldsTheLock_Returns409()
    {
        var client = await AdminClientAsync();
        await factory.Database.GetCollection<BsonDocument>("jobLocks").UpdateOneAsync(
            new BsonDocument("name", SeedRunner.LockName),
            new BsonDocument("$set", new BsonDocument { ["owner"] = "another-instance", ["lockedUntil"] = DateTime.UtcNow.AddMinutes(5) }),
            new UpdateOptions { IsUpsert = true },
            Ct);
        try
        {
            await HttpAssert.ErrorAsync(await client.PostAsync(Seed, null, Ct), HttpStatusCode.Conflict, SeedRegistration.InProgress);
        }
        finally
        {
            await factory.Database.GetCollection<BsonDocument>("jobLocks").DeleteOneAsync(new BsonDocument("name", SeedRunner.LockName), Ct);
        }
    }

    private async Task<HttpClient> AdminClientAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@example.test";
        var token = await SignUpAsync(email);
        var client = factory.CreateClientWithToken(token);
        await client.GetAsync(Me, Ct);
        await factory.Members().UpdateOneAsync(m => m.Email == email, Builders<MemberDocument>.Update.Set(m => m.IsAdmin, true), cancellationToken: Ct);
        return client;
    }

    private async Task<string> SignUpAsync(string email)
    {
        var response = await DevClient().PostAsJsonAsync(
            new Uri(DevAuthEndpoints.SignUpPath, UriKind.Relative), new { email, password = "clave-segura-1", name = "Prueba" }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ApiJson.ContentAsync<DevAccessToken>(response)).AccessToken;
    }

    private async Task<string> SignInAsync(string email, string password)
    {
        var response = await DevClient().PostAsJsonAsync(new Uri(DevAuthEndpoints.SignInPath, UriKind.Relative), new { email, password }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiJson.ContentAsync<DevAccessToken>(response)).AccessToken;
    }

    private HttpClient DevClient()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Origin", DevAuthApiFactory.PublicUrl);
        return client;
    }
}

/// <summary>A test contributor that records its runs and what it saw from earlier contributors.</summary>
public sealed class RecordingContributor(string name, int order, List<string> runs) : ISeedContributor
{
    public string Name => name;

    public int Order => order;

    public int Version { get; set; } = 1;

    public string? SeenMemberId { get; private set; }

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        runs.Add(name);
        SeenMemberId = context.GetId($"member:{MembersSeedData.SubjectPrefix}1");
        context.Publish($"{name}:marker", name);
        return Task.FromResult(1);
    }
}

public sealed class N2aSeedFactory : ApiFactory
{
    public N2aSeedFactory()
    {
        Early = new RecordingContributor("aa-early", -10, Runs);
        Late = new RecordingContributor("zz-late", SeedOrder.Members + 50, Runs);
        WithEnvironment(SeedRegistration.N2aEnvironment)
            .WithServices(services => services.AddSingleton<ISeedContributor>(Early).AddSingleton<ISeedContributor>(Late));
    }

    public List<string> Runs { get; } = [];

    public RecordingContributor Early { get; }

    public RecordingContributor Late { get; }
}

/// <summary>The seed on n2a: no local identities, synthetic members and categories only, contributors in order.</summary>
public sealed class N2aSeedTests(N2aSeedFactory factory) : IClassFixture<N2aSeedFactory>
{
    private static readonly Uri Seed = new(SeedRegistration.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_RunsContributorsInOrderOncePerVersion_WithDeterministicMembers()
    {
        var client = await AdminClientAsync();

        var first = await ApiJson.ContentAsync<SeedResponse>(await client.PostAsync(Seed, null, Ct));
        factory.Late.Version = 2;
        var second = await ApiJson.ContentAsync<SeedResponse>(await client.PostAsync(Seed, null, Ct));

        Assert.Equal(["aa-early", "members", "billing", "zz-late", "categories", "businesses", "promotions", "redemptions"], first.Contributors.Select(c => c.Name));
        Assert.Equal(MembersSeedData.SyntheticCount, first.Contributors.Single(c => c.Name == "members").Created);
        Assert.Equal(0, first.Contributors.Single(c => c.Name == "billing").Created);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount, first.Contributors.Single(c => c.Name == "businesses").Created);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount, first.Contributors.Single(c => c.Name == "promotions").Created);
        Assert.Equal(
            BusinessesSeedContributor.SyntheticCount * RedemptionsSeedContributor.DevicesPerBusiness + RedemptionsSeedContributor.TotalRedemptions,
            first.Contributors.Single(c => c.Name == "redemptions").Created);
        Assert.Equal(BusinessesSeedContributor.SyntheticCount, factory.Images.Stored.Count);
        Assert.Equal(["aa-early", "zz-late", "zz-late"], factory.Runs);
        Assert.Equal([0, 0, 0, 1, 0, 0, 0, 0], second.Contributors.Select(c => c.Created));
        var seeded = await factory.FindBySubjectAsync($"{MembersSeedData.SubjectPrefix}1");
        Assert.Equal(seeded.PublicId, factory.Late.SeenMemberId);
        Assert.Null(factory.Early.SeenMemberId);
        await AssertSyntheticMembersAsync();
    }

    private async Task AssertSyntheticMembersAsync()
    {
        var expected = MembersSeedData.Synthetic(new Random(SeedContext.FixedSeed), factory.Time.GetUtcNow());
        var stored = await factory.Members().Find(m => m.AuthSubject.StartsWith(MembersSeedData.SubjectPrefix)).ToListAsync(Ct);
        Assert.Equal(
            expected.Select(m => (m.AuthSubject, m.Email, m.DisplayName, m.PublicId)).Order(),
            stored.Select(m => (m.AuthSubject, m.Email, m.DisplayName, m.PublicId)).Order());
        Assert.All(stored, m => Assert.EndsWith("@example.com", m.Email, StringComparison.Ordinal));
        Assert.Contains(stored, m => m.Subscription is null && m.Complimentary is null);
        Assert.Contains(stored, m => m.Complimentary is not null);
        Assert.Equal(
            Enum.GetValues<SubscriptionStatus>().Order(),
            stored.Where(m => m.Subscription is not null).Select(m => m.Subscription!.Status).Distinct().Order());
        Assert.Equal(Enum.GetValues<PlanCode>().Order(), stored.Where(m => m.Subscription is not null).Select(m => m.Subscription!.Plan).Distinct().Order());
        Assert.False(await factory.Database.GetCollection<BsonDocument>("devIdentities").Find(FilterDefinition<BsonDocument>.Empty).AnyAsync(Ct));
    }

    private async Task<HttpClient> AdminClientAsync()
    {
        var identity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return factory.CreateClientAs(identity);
    }
}

public sealed class SeedRouteAbsenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public async Task Seed_OutsideLocalAndN2a_Returns404(string environment)
    {
        await using var app = new ApiFactory().WithEnvironment(environment);
        await app.InitializeAsync();
        var identity = TestIdentity.NewMember(mfa: true);
        await app.SeedMemberAsync(m => m.IsAdmin = true, identity);

        var response = await app.CreateClientAs(identity).PostAsync(new Uri(SeedRegistration.Path, UriKind.Relative), null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Null(app.Services.GetService<SeedRunner>());
    }
}

public sealed class CapacitySeedFactory : ApiFactory
{
    public CapacitySeedFactory() => WithEnvironment(SeedRegistration.N2aEnvironment)
        .WithSetting("Seed:Capacity:Members", "40")
        .WithSetting("Seed:Capacity:Businesses", "5")
        .WithSetting("Seed:Capacity:Promotions", "4")
        .WithSetting("Seed:Capacity:Redemptions", "120")
        .WithoutHostedService<RetentionHostedService>();
}

/// <summary>The capacity profile (spec 23) on n2a, at a small volume: separate from the demo data, visible promotions, idempotent.</summary>
public sealed class CapacitySeedTests(CapacitySeedFactory factory) : IClassFixture<CapacitySeedFactory>
{
    private static readonly Uri Capacity = new($"{SeedRegistration.Path}?profile=capacity", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CapacityProfile_CreatesTheVolumes_OnlyItsContributorsRun_AndMissingOnesAreRecreated()
    {
        var client = await AdminClientAsync();

        var first = await ApiJson.ContentAsync<SeedResponse>(await client.PostAsync(Capacity, null, Ct));
        await factory.Database.GetCollection<BsonDocument>("seedRuns").DeleteManyAsync(FilterDefinition<BsonDocument>.Empty, Ct);
        await factory.Members().DeleteOneAsync(m => m.PublicId == CapacityOptions.MemberId(7), Ct);
        var again = await ApiJson.ContentAsync<SeedResponse>(await client.PostAsync(Capacity, null, Ct));

        Assert.Equal(["capacity-members", "capacity-catalog", "capacity-redemptions"], first.Contributors.Select(c => c.Name));
        Assert.Equal([40, 5 + 4, 120], first.Contributors.Select(c => c.Created));
        Assert.Equal([1, 0, 0], again.Contributors.Select(c => c.Created));
        var directory = factory.Get<IBusinessDirectory>();
        Assert.NotNull(await directory.GetVisiblePromotionAsync(CapacityOptions.BusinessId(3), Ct));
        Assert.Null(await directory.GetVisiblePromotionAsync(CapacityOptions.BusinessId(4), Ct));
        Assert.True((await factory.Get<IEntitlements>().GetAsync(CapacityOptions.MemberId(39), Ct))!.Entitled);
        var oldest = await factory.RedemptionRecords().Find(FilterDefinition<RedemptionDocument>.Empty)
            .SortBy(r => r.RedeemedAt).FirstAsync(Ct);
        Assert.InRange(oldest.RedeemedAt, factory.Time.GetUtcNow().AddMonths(-12).UtcDateTime, factory.Time.GetUtcNow().AddMonths(-11).UtcDateTime);
    }

    [Fact]
    public async Task UnknownProfile_Returns400()
    {
        var client = await AdminClientAsync();

        var error = await HttpAssert.ErrorAsync(
            await client.PostAsync(new Uri($"{SeedRegistration.Path}?profile=huge", UriKind.Relative), null, Ct),
            HttpStatusCode.BadRequest,
            ErrorCodes.InvalidField);

        Assert.Equal("profile", error.Errors[0].Field);
    }

    [Fact]
    public async Task RetentionProfile_ThenTheRetentionRoute_ProcessesEveryBackDatedRecord()
    {
        var client = await AdminClientAsync();

        var seeded = await ApiJson.ContentAsync<SeedResponse>(
            await client.PostAsync(new Uri($"{SeedRegistration.Path}?profile=retention", UriKind.Relative), null, Ct));
        var run = await ApiJson.ContentAsync<RetentionRunResponse>(await client.PostAsync(new Uri(RetentionRegistration.Path, UriKind.Relative), null, Ct));
        var again = await ApiJson.ContentAsync<RetentionRunResponse>(await client.PostAsync(new Uri(RetentionRegistration.Path, UriKind.Relative), null, Ct));

        Assert.Equal(["retention-billing", "retention-catalog", "retention-redemption", "retention-notifications"], seeded.Contributors.Select(c => c.Name));
        Assert.Equal([4, 3, 3, 3], seeded.Contributors.Select(c => c.Created));
        Assert.All(run.Jobs, job => Assert.False(job.Failed));
        long Count(RetentionRunResponse response, string job, string action) =>
            response.Jobs.Single(j => j.Job == job).Counts.Single(c => c.Action == action).Count;
        Assert.Equal(
            (3L, 1L, 3L, 3L, 3L),
            (Count(run, "billing", "payments_deleted"), Count(run, "billing", "subscriptions_deleted"), Count(run, "catalog", "promotions_deleted"),
                Count(run, "redemption", "anonymized"), Count(run, "notifications", "idle_subscriptions_deleted")));
        Assert.All(again.Jobs.SelectMany(j => j.Counts), c => Assert.Equal(0, c.Count));
    }

    private async Task<HttpClient> AdminClientAsync()
    {
        var identity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return factory.CreateClientAs(identity);
    }
}
