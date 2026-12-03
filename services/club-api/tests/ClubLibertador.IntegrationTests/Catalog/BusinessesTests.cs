using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Billing;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Catalog;

public sealed class BusinessesTests(BillingFactory factory) : IClassFixture<BillingFactory>
{
    private static readonly Uri Businesses = new(BusinessesEndpoints.Path, UriKind.Relative);
    private static readonly Uri Mine = new(BusinessesEndpoints.MinePath, UriKind.Relative);
    private static readonly string Restaurantes = CategoryDefaults.DefaultId("restaurantes");
    private static readonly string Servicios = CategoryDefaults.DefaultId("servicios");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Register_BusinessPlan_Returns201Visible_AndASecondOneReturns409()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);

        var response = await client.PostAsJsonAsync(Businesses, Request("Panadería San Martín"), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(BusinessesEndpoints.MinePath, response.Headers.Location?.OriginalString);
        var business = await ApiJson.ContentAsync<BusinessResponse>(response);
        Assert.Equal(("Panadería San Martín", "Restaurantes", BusinessStatus.Active, true), (business.Name, business.CategoryName, business.Status, business.Visible));
        Assert.Equal("9 a 13", business.Hours["SATURDAY"]);
        var stored = await Collection().Find(b => b.OwnerMemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(DateTime.MaxValue, stored.OwnerBusinessPlanUntil);

        await HttpAssert.ErrorAsync(
            await client.PostAsJsonAsync(Businesses, Request("Otra"), Ct), HttpStatusCode.Conflict, BusinessErrorCodes.AlreadyRegistered);
    }

    [Fact]
    public async Task Register_DoesNotWriteTheCategory_ButTakesOneStripeOfItsLock()
    {
        var (client, _) = await OwnerAsync(PlanCode.Premium);
        var categories = factory.Database.GetCollection<CategoryDocument>("categories");
        var before = await categories.Find(c => c.PublicId == Servicios).SingleAsync(Ct);

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Businesses, Request("Taller", Servicios), Ct)).StatusCode);

        var after = await categories.Find(c => c.PublicId == Servicios).SingleAsync(Ct);
        Assert.Equal((before.Version, before.UpdatedAt), (after.Version, after.UpdatedAt));
        var stripes = await factory.Database.GetCollection<BsonDocument>(CategoryLocks.Collection)
            .Find(Builders<BsonDocument>.Filter.Regex("_id", new BsonRegularExpression($"^{Servicios}:"))).ToListAsync(Ct);
        Assert.NotEmpty(stripes);
    }

    [Fact]
    public async Task Register_TenInParallelInOneCategory_AllReturn201()
    {
        var category = await NewCategoryAsync();
        var owners = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => OwnerAsync(PlanCode.Business)));

        var responses = await Task.WhenAll(owners.Select((owner, i) => owner.Client.PostAsJsonAsync(Businesses, Request($"Comercio {i}", category), Ct)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(10, await Collection().CountDocumentsAsync(b => b.CategoryId == category, cancellationToken: Ct));
    }

    [Fact]
    public async Task CategoryDelete_WhileARegistrationHoldsItsLock_ConflictsInsteadOfOrphaningTheBusiness()
    {
        var category = await NewCategoryAsync();
        using var registration = await factory.Get<IMongoClient>().StartSessionAsync(cancellationToken: Ct);
        registration.StartTransaction();
        await factory.Get<ICategoryLocks>().EnterSharedAsync(category, registration, Ct);

        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(() => factory.Get<CategoriesService>().DeleteAsync(category, Ct));

        await registration.AbortTransactionAsync(Ct);
        Assert.Equal(MongoUnitOfWork.BusyCode, exception.Code);
        Assert.True(await factory.Database.GetCollection<CategoryDocument>("categories").Find(c => c.PublicId == category).AnyAsync(Ct));
        await factory.Get<CategoriesService>().DeleteAsync(category, Ct);
        Assert.False(await factory.Database.GetCollection<BsonDocument>(CategoryLocks.Collection)
            .Find(Builders<BsonDocument>.Filter.Regex("_id", new BsonRegularExpression($"^{category}:"))).AnyAsync(Ct));
    }

    [Theory]
    [InlineData(PlanCode.Customer, AccessCodes.BusinessPlanRequired)]
    [InlineData(null, AccessCodes.SubscriptionRequired)]
    public async Task Register_WithoutABusinessPlan_Returns403(PlanCode? plan, string code)
    {
        var (client, _) = await OwnerAsync(plan);

        await HttpAssert.ErrorAsync(await client.PostAsJsonAsync(Businesses, Request("Kiosco"), Ct), HttpStatusCode.Forbidden, code);
    }

    [Fact]
    public async Task Routes_Anonymous_Return401_AndUnverified_Return403()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Mine, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var unverified = TestIdentity.NewMember(emailVerified: false);
        await factory.SeedMemberAsync(identity: unverified);

        await HttpAssert.ErrorAsync(await factory.CreateClientAs(unverified).GetAsync(Mine, Ct), HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Register_UnknownCategory_Returns400OnCategoryId()
    {
        var (client, _) = await OwnerAsync(PlanCode.Business);

        var response = await client.PostAsJsonAsync(Businesses, Request("Kiosco", Guid.NewGuid().ToString()), Ct);

        var error = await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal("categoryId", error.Errors[0].Field);
    }

    [Fact]
    public async Task Register_InvalidFields_Returns400PerField()
    {
        var (client, _) = await OwnerAsync(PlanCode.Business);

        var response = await client.PostAsJsonAsync(
            Businesses, new { name = "X", categoryId = Restaurantes, address = "", phone = "abc", hours = new Dictionary<string, string> { ["FERIADO"] = "9" } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct);
        Assert.Equal(["address", "hours[0]", "name", "phone"], body!.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GetMine_NoBusiness_Returns404()
    {
        var (client, _) = await OwnerAsync(PlanCode.Business);

        await HttpAssert.ErrorAsync(await client.GetAsync(Mine, Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Mine, Request("Nueva"), Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
    }

    [Fact]
    public async Task UpdateMine_EditsTheProfile_AndClientStatusIsIgnored()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);
        await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct);

        var response = await client.PutAsJsonAsync(
            Mine,
            new { name = "Panadería Nueva", categoryId = Servicios, address = "Calle 2", phone = "+54 343 1", status = "SUSPENDED", hours = new Dictionary<string, string>() },
            Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ApiJson.ContentAsync<BusinessResponse>(response);
        Assert.Equal(("Panadería Nueva", "Servicios", BusinessStatus.Active, 0), (updated.Name, updated.CategoryName, updated.Status, updated.Hours.Count));
        var stored = await Collection().Find(b => b.OwnerMemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(("panaderia nueva", 1L), (stored.NameKey, stored.Version));
    }

    [Fact]
    public async Task UpdateMine_Suspended_Returns409()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);
        await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct);
        await Collection().UpdateOneAsync(
            b => b.OwnerMemberId == member.PublicId, Builders<BusinessDocument>.Update.Set(b => b.Status, BusinessStatus.Suspended), cancellationToken: Ct);

        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Mine, Request("Otra"), Ct), HttpStatusCode.Conflict, BusinessErrorCodes.Suspended);
        Assert.False((await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct))).Visible);
    }

    [Fact]
    public async Task CancelledOwner_BusinessHidesWhenAccessEnds_AndComesBackWithANewPlan()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);
        await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct);
        await factory.SeedSubscriptionAsync(member.PublicId, plan: PlanCode.Business, configure: s => s.PaidThrough = factory.Time.GetUtcNow().AddDays(5).UtcDateTime);

        await client.DeleteAsync(new Uri("/api/v1/users/me/subscription", UriKind.Relative), Ct);
        await factory.DrainOutboxAsync();

        var accessUntil = factory.Time.GetUtcNow().AddDays(5).UtcDateTime;
        var stored = await Collection().Find(b => b.OwnerMemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(accessUntil, stored.OwnerBusinessPlanUntil);
        Assert.True((await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct))).Visible);
        factory.Time.Advance(TimeSpan.FromDays(5) + TimeSpan.FromSeconds(1));
        Assert.False((await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct))).Visible);
        Assert.Null(await factory.Get<IBusinessDirectory>().GetVisibleAsync(stored.PublicId, Ct));

        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);
        var grant = await factory.CreateClientAs(admin).PostAsJsonAsync(
            new Uri($"/api/v1/admin/members/{member.PublicId}/complimentary", UriKind.Relative), new { months = 6, plan = "PREMIUM" }, Ct);
        await factory.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        var granted = await Collection().Find(b => b.OwnerMemberId == member.PublicId).SingleAsync(Ct);
        Assert.Equal(factory.Time.GetUtcNow().AddMonths(6).UtcDateTime, granted.OwnerBusinessPlanUntil);
        Assert.True((await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct))).Visible);
    }

    [Fact]
    public async Task OwnerWhoLostThePlan_StillSeesTheBusinessAsHidden()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);
        await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct);
        await factory.Members().UpdateOneAsync(
            m => m.PublicId == member.PublicId,
            Builders<MemberDocument>.Update.Set(m => m.Subscription!.Plan, PlanCode.Customer),
            cancellationToken: Ct);
        await Collection().UpdateOneAsync(
            b => b.OwnerMemberId == member.PublicId, Builders<BusinessDocument>.Update.Set(b => b.OwnerBusinessPlanUntil, null), cancellationToken: Ct);

        var business = await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct));

        Assert.False(business.Visible);
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Mine, Request("Otra"), Ct), HttpStatusCode.Forbidden, AccessCodes.BusinessPlanRequired);
    }

    [Fact]
    public async Task Directory_ReturnsVisibleBusinessesAndTheOwnersOne()
    {
        var (client, member) = await OwnerAsync(PlanCode.Premium);
        var created = await ApiJson.ContentAsync<BusinessResponse>(await client.PostAsJsonAsync(Businesses, Request("Café"), Ct));
        var directory = factory.Get<IBusinessDirectory>();

        Assert.Equal(new BusinessSummary(created.Id, member.PublicId, "Café", true), await directory.GetVisibleAsync(created.Id, Ct));
        Assert.Equal(new BusinessSummary(created.Id, member.PublicId, "Café", true), await directory.GetByOwnerAsync(member.PublicId, Ct));
        Assert.Null(await directory.GetVisibleAsync(Guid.NewGuid().ToString(), Ct));
        Assert.Null(await directory.GetByOwnerAsync(Guid.NewGuid().ToString(), Ct));

        await Collection().UpdateOneAsync(b => b.PublicId == created.Id, Builders<BusinessDocument>.Update.Set(b => b.Status, BusinessStatus.Suspended), cancellationToken: Ct);
        Assert.Null(await directory.GetVisibleAsync(created.Id, Ct));
        Assert.False((await directory.GetByOwnerAsync(member.PublicId, Ct))!.Visible);
    }

    [Fact]
    public async Task PersonalData_ExportsTheBusiness_AndErasingDeletesIt()
    {
        var (client, member) = await OwnerAsync(PlanCode.Business);
        await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct);

        var export = JsonNode.Parse(await (await client.GetAsync(new Uri("/api/v1/users/me/export", UriKind.Relative), Ct)).Content.ReadAsStringAsync(Ct))!;
        var source = factory.Get<IEnumerable<IPersonalDataSource>>().Single(s => s.Name == "catalog");
        await source.EraseAsync(member.PublicId, Ct);

        Assert.Equal("Panadería", export["sections"]!["catalog"]!["business"]!["name"]!.GetValue<string>());
        Assert.False(await Collection().Find(b => b.OwnerMemberId == member.PublicId).AnyAsync(Ct));
        Assert.Null(await source.ExportAsync(member.PublicId, Ct));
    }

    [Fact]
    public async Task Indexes_ExistOnBusinesses()
    {
        _ = factory.Server;
        var indexes = await (await factory.Database.GetCollection<BsonDocument>("businesses").Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Superset(
            new HashSet<string> { "publicId_unique", "ownerMemberId_unique", "categoryId", "status_ownerBusinessPlanUntil", "nameKey" },
            new HashSet<string>(indexes.Select(i => i["name"].AsString)));
    }

    [Fact]
    public async Task RegisterAndUpdate_ReturnTheStoredMillisecondTimestamps()
    {
        var (client, _) = await OwnerAsync(PlanCode.Business);
        factory.Time.Advance(TimeSpan.FromTicks(1_234_567));
        try
        {
            var registered = await ApiJson.ContentAsync<BusinessResponse>(await client.PostAsJsonAsync(Businesses, Request("Panadería"), Ct));
            var afterRegister = await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct));
            factory.Time.Advance(TimeSpan.FromTicks(7_654_321));
            var updated = await ApiJson.ContentAsync<BusinessResponse>(await client.PutAsJsonAsync(Mine, Request("Panadería Nueva"), Ct));
            var afterUpdate = await ApiJson.ContentAsync<BusinessResponse>(await client.GetAsync(Mine, Ct));

            Assert.Equal((afterRegister.CreatedAt, afterRegister.UpdatedAt), (registered.CreatedAt, registered.UpdatedAt));
            Assert.Equal((afterUpdate.CreatedAt, afterUpdate.UpdatedAt), (updated.CreatedAt, updated.UpdatedAt));
            Assert.Equal(0, updated.UpdatedAt.Ticks % TimeSpan.TicksPerMillisecond);
        }
        finally
        {
            factory.AlignTimeToMilliseconds();
        }
    }

    private IMongoCollection<BusinessDocument> Collection() => factory.Database.GetCollection<BusinessDocument>("businesses");

    private async Task<string> NewCategoryAsync() =>
        (await factory.Get<CategoriesService>().CreateAsync(new CategoryRequest($"Rubro {Guid.NewGuid():N}"[..30], 500), Ct)).Id;

    private async Task<(HttpClient Client, MemberDocument Member)> OwnerAsync(PlanCode? plan)
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(
            m => m.Subscription = plan is { } code ? new SubscriptionState { Status = SubscriptionStatus.Active, Plan = code } : null, identity);
        return (factory.CreateClientAs(identity), member);
    }

    private static object Request(string name, string? categoryId = null) => new
    {
        name,
        categoryId = categoryId ?? Restaurantes,
        address = "Av. San Martín 123, Libertador San Martín",
        phone = "+54 343 491-1234",
        hours = new Dictionary<string, string> { ["MONDAY"] = "8 a 13 y 16 a 20", ["SATURDAY"] = "9 a 13" },
    };
}
