using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class MemberDirectoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Entitlements_ComplimentaryMember_IsEntitledWithItsPlan()
    {
        var until = factory.Time.GetUtcNow().AddDays(10).UtcDateTime;
        var member = await factory.SeedMemberAsync(m => m.Complimentary = new ComplimentaryAccess
        {
            Plan = PlanCode.Business,
            Until = until,
            GrantedBy = "admin",
        });

        var entitlement = await factory.Get<IEntitlements>().GetAsync(member.PublicId, Ct);

        Assert.Equal(new MemberEntitlement(member.PublicId, true, PlanCode.Business, false) { BusinessPlanUntil = until }, entitlement);
    }

    [Fact]
    public async Task BillingProfile_HasTheEmailAndTrialUse_AndNothingForDeletedOrUnknownMembers()
    {
        var member = await factory.SeedMemberAsync(m => m.TrialUsed = true, TestIdentity.NewMember(name: "Ana"));
        var deleted = await factory.SeedMemberAsync(m => m.DeletionRequestedAt = factory.Time.GetUtcNow().UtcDateTime);
        var directory = factory.Get<IMemberDirectory>();

        Assert.Equal(new MemberBillingProfile(member.PublicId, member.Email, "Ana", true), await directory.GetBillingProfileAsync(member.PublicId, Ct));
        Assert.Null(await directory.GetBillingProfileAsync(deleted.PublicId, Ct));
        Assert.Null(await directory.GetBillingProfileAsync(Guid.NewGuid().ToString(), Ct));
    }

    [Fact]
    public async Task Entitlements_UnknownMember_IsNull() =>
        Assert.Null(await factory.Get<IEntitlements>().GetAsync(Guid.NewGuid().ToString(), Ct));

    [Fact]
    public async Task Directory_Get_ReturnsTheSummary()
    {
        var member = await factory.SeedMemberAsync(identity: TestIdentity.NewMember(name: "Lucía"));

        var summary = await factory.Get<IMemberDirectory>().GetAsync(member.PublicId, Ct);

        Assert.Equal(new MemberSummary(member.PublicId, member.Email, "Lucía", null, false), summary);
        Assert.Null(await factory.Get<IMemberDirectory>().GetAsync(Guid.NewGuid().ToString(), Ct));
    }

    [Fact]
    public async Task Directory_GetMany_SkipsUnknownIdsAndDuplicates()
    {
        var first = await factory.SeedMemberAsync();
        var second = await factory.SeedMemberAsync(m => m.Subscription = new SubscriptionState
        {
            Status = SubscriptionStatus.Active,
            Plan = PlanCode.Premium,
        });

        var summaries = await factory.Get<IMemberDirectory>().GetManyAsync(
            [first.PublicId, second.PublicId, second.PublicId, Guid.NewGuid().ToString()], Ct);

        Assert.Equal(
            new[] { first.PublicId, second.PublicId }.Order(StringComparer.Ordinal),
            summaries.Select(s => s.Id).Order(StringComparer.Ordinal));
        Assert.Equal(PlanCode.Premium, summaries.Single(s => s.Id == second.PublicId).EffectivePlan);
        Assert.Empty(await factory.Get<IMemberDirectory>().GetManyAsync([], Ct));
    }

    [Fact]
    public async Task Directory_GetMany_MoreThan100Ids_Throws()
    {
        var ids = Enumerable.Range(0, IMemberDirectory.MaxBatch + 1).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();

        await Assert.ThrowsAsync<ArgumentException>(() => factory.Get<IMemberDirectory>().GetManyAsync(ids, Ct));
    }

    [Fact]
    public async Task Indexes_ExistOnMembersAndDeletedSubjects()
    {
        var members = await IndexesAsync(MembersCollections.Members);
        var tombstones = await IndexesAsync(MembersCollections.DeletedSubjects);

        Assert.True(members["publicId_unique"]["unique"].AsBoolean);
        Assert.True(members["authSubject_unique"]["unique"].AsBoolean);
        Assert.Equal(new BsonDocument { ["emailLower"] = 1, ["publicId"] = 1 }, members["emailLower_publicId"]["key"].AsBsonDocument);
        Assert.Equal(new BsonDocument("isAdmin", true), members["isAdmin_true"]["partialFilterExpression"].AsBsonDocument);
        Assert.True(tombstones["authSubject_unique"]["unique"].AsBoolean);
        Assert.Equal(31 * 24 * 3600, tombstones["deletedAt_ttl"]["expireAfterSeconds"].ToInt32());
    }

    private async Task<Dictionary<string, BsonDocument>> IndexesAsync(string collection)
    {
        var cursor = await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct);
        return (await cursor.ToListAsync(Ct)).ToDictionary(i => i["name"].AsString);
    }
}
