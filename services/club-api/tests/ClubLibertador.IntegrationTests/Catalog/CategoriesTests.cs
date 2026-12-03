using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Catalog;

public sealed class CategoriesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri List = new("/api/v1/categories", UriKind.Relative);
    private static readonly Uri Admin = new("/api/v1/admin/categories", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_FreshDatabase_HasTheTenDefaultsInOrderWithBrowserCaching()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember()).GetAsync(List, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((true, TimeSpan.FromMinutes(5), false), (response.Headers.CacheControl!.Private, response.Headers.CacheControl.MaxAge, response.Headers.CacheControl.NoStore));
        var categories = await ApiJson.ContentAsync<List<CategoryResponse>>(response);
        var defaults = CategoryDefaults.All.Select(d => d.Name).ToList();
        Assert.Equal(defaults, categories.Where(c => defaults.Contains(c.Name)).Select(c => c.Name));
        Assert.Equal(categories.OrderBy(c => c.SortOrder).Select(c => c.Id), categories.Select(c => c.Id));
        Assert.Equal(CategoryDefaults.DefaultId("supermercados"), categories.Single(c => c.Name == "Supermercados").Id);
    }

    [Fact]
    public async Task List_Anonymous_Returns401()
    {
        var response = await factory.CreateClient().GetAsync(List, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task List_UnverifiedEmail_Returns403()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember(emailVerified: false)).GetAsync(List, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Create_NewName_Returns201WithLocationAndListsIt()
    {
        var client = await AdminClientAsync();
        var name = UniqueName("Mascotas");

        var response = await client.PostAsJsonAsync(Admin, new { name = $"  {name} ", sortOrder = 5 }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ApiJson.ContentAsync<CategoryResponse>(response);
        Assert.Equal((name, 5), (created.Name, created.SortOrder));
        Assert.Equal($"/api/v1/admin/categories/{created.Id}", response.Headers.Location?.ToString());
        var listed = await ApiJson.ContentAsync<List<CategoryResponse>>(await client.GetAsync(List, Ct));
        Assert.Equal(created, listed[0]);
    }

    [Theory]
    [InlineData("FERRETERIAS")]
    [InlineData("ferreterías")]
    [InlineData(" Ferreterias ")]
    public async Task Create_SameNameIgnoringCaseAndAccents_Returns409(string name)
    {
        var response = await (await AdminClientAsync()).PostAsJsonAsync(Admin, new { name, sortOrder = 100 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, CategoryErrorCodes.NameTaken);
    }

    [Theory]
    [InlineData("A", 10, "name")]
    [InlineData("Un nombre de categoría demasiado largo para la lista", 10, "name")]
    [InlineData("Mascotas", -1, "sortOrder")]
    [InlineData("Mascotas", 1000, "sortOrder")]
    [InlineData("Mascotas", null, "sortOrder")]
    public async Task Create_InvalidField_Returns400(string name, int? sortOrder, string field)
    {
        var response = await (await AdminClientAsync()).PostAsJsonAsync(Admin, new { name, sortOrder }, Ct);

        var body = await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal(field, body.Errors[0].Field);
    }

    [Fact]
    public async Task AdminRoutes_NonAdmin_Return403()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember(mfa: true))
            .PostAsJsonAsync(Admin, new { name = "Mascotas", sortOrder = 1 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
    }

    [Fact]
    public async Task AdminRoutes_AdminWithoutMfa_Return403()
    {
        var identity = TestIdentity.NewMember();
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);

        var response = await factory.CreateClientAs(identity).DeleteAsync(Item(Guid.NewGuid().ToString()), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, AccessCodes.MfaRequired);
    }

    [Fact]
    public async Task AdminRoutes_Anonymous_Return401()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(Admin, new { name = "Mascotas", sortOrder = 1 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Update_RenameAndMove_Returns200AndIncrementsTheVersion()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, UniqueName("Mascotas"), 900);
        var renamed = UniqueName("Veterinarias");

        var response = await client.PutAsJsonAsync(Item(created.Id), new { name = renamed, sortOrder = 15 }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new CategoryResponse(created.Id, renamed, 15), await ApiJson.ContentAsync<CategoryResponse>(response));
        var stored = await Categories().Find(c => c.PublicId == created.Id).SingleAsync(Ct);
        Assert.Equal((1L, SearchKey.Normalize(renamed)), (stored.Version, stored.NameKey));
        var listed = await ApiJson.ContentAsync<List<CategoryResponse>>(await client.GetAsync(List, Ct));
        Assert.True(listed.FindIndex(c => c.Id == created.Id) < listed.FindIndex(c => c.Name == "Restaurantes"));
    }

    [Fact]
    public async Task Update_ToAnotherCategorysName_Returns409()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, UniqueName("Mascotas"), 900);

        var response = await client.PutAsJsonAsync(Item(created.Id), new { name = "Salud", sortOrder = 900 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, CategoryErrorCodes.NameTaken);
    }

    [Fact]
    public async Task Update_UnknownCategory_Returns404()
    {
        var response = await (await AdminClientAsync())
            .PutAsJsonAsync(Item(Guid.NewGuid().ToString()), new { name = "Mascotas", sortOrder = 1 }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, CategoryErrorCodes.NotFound);
    }

    [Fact]
    public async Task Repository_WriteWithAStaleVersion_Conflicts()
    {
        var created = await CreateAsync(await AdminClientAsync(), UniqueName("Mascotas"), 900);
        var repository = factory.Get<ICategoriesRepository>();
        var now = factory.Time.GetUtcNow().UtcDateTime;
        using var session = await factory.Get<IMongoClient>().StartSessionAsync(cancellationToken: Ct);

        Assert.Equal(CategoryWriteResult.Done, await repository.UpdateAsync(created.Id, 0, UniqueName("Uno"), 901, now, session, Ct));
        var stale = await repository.UpdateAsync(created.Id, 0, UniqueName("Dos"), 902, now, session, Ct);

        Assert.Equal(CategoryWriteResult.Conflict, stale);
        Assert.False(await repository.DeleteAsync(created.Id, 0, session, Ct));
    }

    [Fact]
    public async Task Delete_Unused_Returns204()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, UniqueName("Mascotas"), 900);

        var response = await client.DeleteAsync(Item(created.Id), Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(await Categories().Find(c => c.PublicId == created.Id).AnyAsync(Ct));
    }

    [Fact]
    public async Task Delete_UsedByABusiness_Returns409()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, UniqueName("Mascotas"), 900);
        await factory.Database.GetCollection<BsonDocument>(CatalogCollections.Businesses)
            .InsertOneAsync(new BsonDocument { ["publicId"] = Guid.NewGuid().ToString(), ["categoryId"] = created.Id }, cancellationToken: Ct);

        var response = await client.DeleteAsync(Item(created.Id), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, CategoryErrorCodes.InUse);
        Assert.True(await Categories().Find(c => c.PublicId == created.Id).AnyAsync(Ct));
    }

    [Fact]
    public async Task Delete_UnknownCategory_Returns404()
    {
        var response = await (await AdminClientAsync()).DeleteAsync(Item(Guid.NewGuid().ToString()), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, CategoryErrorCodes.NotFound);
    }

    [Fact]
    public async Task Indexes_ExistOnCategoriesAndBusinesses()
    {
        var categories = await IndexNamesAsync(CatalogCollections.Categories);
        var businesses = await IndexNamesAsync(CatalogCollections.Businesses);

        Assert.Superset(new HashSet<string> { "publicId_unique", "nameKey_unique", "code_unique", "sortOrder_publicId" }, categories);
        Assert.Contains("categoryId", businesses);
    }

    private async Task<HashSet<string>> IndexNamesAsync(string collection)
    {
        _ = factory.Server;
        var indexes = await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        return [.. indexes.Select(i => i["name"].AsString)];
    }

    private IMongoCollection<CategoryDocument> Categories() =>
        factory.Database.GetCollection<CategoryDocument>(CatalogCollections.Categories);

    private static Uri Item(string id) => new($"{Admin}/{id}", UriKind.Relative);

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private async Task<HttpClient> AdminClientAsync()
    {
        var identity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return factory.CreateClientAs(identity);
    }

    private static async Task<CategoryResponse> CreateAsync(HttpClient client, string name, int sortOrder)
    {
        var response = await client.PostAsJsonAsync(Admin, new { name, sortOrder }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<CategoryResponse>(response);
    }
}

public sealed class CategoryDefaultsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnsureDefaults_InsertsThemOnlyIntoAnEmptyCollection()
    {
        var seeder = factory.Get<CategoryDefaultsSeeder>();
        var categories = factory.Database.GetCollection<CategoryDocument>(CatalogCollections.Categories);
        await categories.DeleteOneAsync(c => c.Code == "salud", Ct);

        Assert.Equal(0, await seeder.EnsureAsync(Ct));
        Assert.Equal(9, await categories.CountDocumentsAsync(FilterDefinition<CategoryDocument>.Empty, cancellationToken: Ct));

        await categories.DeleteManyAsync(FilterDefinition<CategoryDocument>.Empty, Ct);
        Assert.Equal(10, await seeder.EnsureAsync(Ct));

        var stored = await categories.Find(FilterDefinition<CategoryDocument>.Empty).SortBy(c => c.SortOrder).ToListAsync(Ct);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => i * 10), stored.Select(c => c.SortOrder));
        Assert.Equal(CategoryDefaults.All.Select(d => d.Name), stored.Select(c => c.Name));
        Assert.All(stored, c => Assert.Equal(CategoryDefaults.DefaultId(c.Code), c.PublicId));
    }
}
