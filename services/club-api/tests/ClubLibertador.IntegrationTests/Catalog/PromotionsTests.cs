using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.PromotionsData;

namespace ClubLibertador.IntegrationTests.Catalog;

public sealed class PromotionsFactory : ApiFactory
{
    public PromotionsFactory() => WithoutHostedService<OutboxBackgroundService>()
        .WithoutHostedService<BillingJobsHostedService>()
        .WithoutHostedService<PromotionJobsHostedService>();
}

public sealed class PromotionsTests(PromotionsFactory factory) : IClassFixture<PromotionsFactory>
{
    private static readonly Uri ImageUploads = new(PromotionsEndpoints.ImageUploadsPath, UriKind.Relative);
    private static readonly Uri Image = new(PromotionsEndpoints.ImagePath, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_Returns201_GetReturnsIt_AndASecondActiveOneReturns409()
    {
        var (client, member, business) = await factory.OwnerWithBusinessAsync();

        var response = await client.PostAsJsonAsync(Promotion, new { title = "  2x1 en facturas ", description = " Todos los días. ", expiresAt = factory.Time.GetUtcNow().AddDays(20) }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(PromotionsEndpoints.Path, response.Headers.Location?.OriginalString);
        var created = await ApiJson.ContentAsync<OwnPromotionResponse>(response);
        Assert.Equal(("2x1 en facturas", "Todos los días.", PromotionStatus.Active, 0L, (string?)null), (created.Title, created.Description, created.Status, created.ViewCount, created.ImageUrl));
        Assert.Equal(created, await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct)));
        var stored = await factory.FindPromotionAsync(created.Id);
        Assert.Equal((business.Id, member.PublicId, "Panadería San Martín", "Restaurantes", false), (stored.BusinessId, stored.OwnerMemberId, stored.Business.Name, stored.Business.CategoryName, stored.Business.Suspended));
        Assert.Equal(("2x1 en facturas panaderia san martin", DateTime.MaxValue), (stored.SearchText, stored.Business.OwnerBusinessPlanUntil));

        await HttpAssert.ErrorAsync(await client.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct), HttpStatusCode.Conflict, PromotionErrorCodes.AlreadyActive);
    }

    [Fact]
    public async Task Create_Concurrently_OnlyOneSucceeds()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => client.PostAsJsonAsync(Promotion, PromotionRequest(factory, $"Promo {i}"), Ct)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await factory.Promotions().CountDocumentsAsync(p => p.BusinessId == business.Id && p.Status == PromotionStatus.Active, cancellationToken: Ct));
    }

    [Fact]
    public async Task UniqueIndex_RejectsASecondActivePromotionWrittenDirectly()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();
        var first = await factory.FindPromotionAsync((await factory.PublishAsync(client)).Id);
        first.Id = ObjectId.GenerateNewId();
        first.PublicId = Guid.NewGuid().ToString();

        var exception = await Assert.ThrowsAsync<MongoWriteException>(() => factory.Promotions().InsertOneAsync(first, cancellationToken: Ct));

        Assert.Equal(ServerErrorCategory.DuplicateKey, exception.WriteError.Category);
        Assert.Contains(PromotionsIndexes.ActivePerBusiness, exception.Message, StringComparison.Ordinal);
        Assert.Equal(business.Id, first.BusinessId);
    }

    [Fact]
    public async Task Create_AfterTheActiveOneExpired_EndsItAndPublishesTheNewOne()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();
        var old = await factory.PublishAsync(client, days: 1);
        await factory.Promotions().UpdateOneAsync(
            p => p.PublicId == old.Id, Builders<PromotionDocument>.Update.Set(p => p.ExpiresAt, factory.Time.GetUtcNow().AddMinutes(-1).UtcDateTime), cancellationToken: Ct);
        Assert.Equal(PromotionStatus.Ended, (await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct))).Status);

        var replacement = await factory.PublishAsync(client, "Nueva promo");

        Assert.Equal((PromotionStatus.Ended, factory.Time.GetUtcNow().UtcDateTime), ((await factory.FindPromotionAsync(old.Id)).Status, (await factory.FindPromotionAsync(old.Id)).EndedAt));
        Assert.Equal(replacement.Id, (await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct))).Id);
        Assert.Equal(1, await factory.Promotions().CountDocumentsAsync(p => p.BusinessId == business.Id && p.Status == PromotionStatus.Active, cancellationToken: Ct));
    }

    [Fact]
    public async Task EndJob_EndsExpiredPromotions_AndEditsThenAnswer404()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(client, days: 2);
        var jobs = factory.Get<PromotionJobs>();
        Assert.True(await jobs.EndExpiredAsync(Ct) >= 0);
        Assert.Equal(PromotionStatus.Active, (await factory.FindPromotionAsync(promotion.Id)).Status);

        factory.Time.Advance(TimeSpan.FromDays(2) + TimeSpan.FromSeconds(1));
        var ended = await jobs.EndExpiredAsync(Ct);

        Assert.True(ended >= 1);
        Assert.Equal(PromotionStatus.Ended, (await factory.FindPromotionAsync(promotion.Id)).Status);
        Assert.Equal(PromotionStatus.Ended, (await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct))).Status);
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Promotion, PromotionRequest(factory), Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(await client.DeleteAsync(Promotion, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct)).StatusCode);
    }

    [Fact]
    public async Task EndJob_LockedByAnotherInstance_DoesNothing()
    {
        var jobLocks = factory.Database.GetCollection<BsonDocument>("jobLocks");
        await jobLocks.UpdateOneAsync(
            new BsonDocument("name", PromotionJobs.EndExpiredLock),
            new BsonDocument("$set", new BsonDocument { ["owner"] = "another-instance", ["lockedUntil"] = factory.Time.GetUtcNow().AddMinutes(5).UtcDateTime }),
            new UpdateOptions { IsUpsert = true },
            Ct);
        try
        {
            Assert.Null(await factory.Get<PromotionJobs>().EndExpiredAsync(Ct));
        }
        finally
        {
            await jobLocks.DeleteOneAsync(new BsonDocument("name", PromotionJobs.EndExpiredLock), Ct);
        }
    }

    [Fact]
    public async Task Update_EditsTheActivePromotion()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync("Café del Parque");
        var created = await factory.PublishAsync(client);

        var response = await client.PutAsJsonAsync(Promotion, new { title = "Café gratis", description = "", expiresAt = factory.Time.GetUtcNow().AddDays(60) }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ApiJson.ContentAsync<OwnPromotionResponse>(response);
        Assert.Equal((created.Id, "Café gratis", string.Empty), (updated.Id, updated.Title, updated.Description));
        var stored = await factory.FindPromotionAsync(created.Id);
        Assert.Equal(("cafe gratis cafe del parque", 1L), (stored.SearchText, stored.Version));
    }

    [Fact]
    public async Task Delete_MarksItDeleted_RemovesTheImage_AndTheOwnerCanPublishAgain()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client);
        var storageId = await UploadImageAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(Promotion, Ct)).StatusCode);

        Assert.Equal(PromotionStatus.Deleted, (await factory.FindPromotionAsync(created.Id)).Status);
        Assert.Contains(storageId, factory.Images.Deleted);
        await HttpAssert.ErrorAsync(await client.GetAsync(Promotion, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        await factory.PublishAsync(client);
    }

    [Fact]
    public async Task SuspendedBusiness_WritesReturn409_ReadsStillWork()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(client);
        await factory.SuspendAsync(business.Id);

        foreach (var response in new[]
        {
            await client.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct),
            await client.PutAsJsonAsync(Promotion, PromotionRequest(factory), Ct),
            await client.DeleteAsync(Promotion, Ct),
            await client.PostAsync(ImageUploads, null, Ct),
            await client.PutAsJsonAsync(Image, new { storageId = "x" }, Ct),
        })
        {
            await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, BusinessErrorCodes.Suspended);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Promotion, Ct)).StatusCode);
    }

    [Fact]
    public async Task Create_InvalidFields_Returns400PerField()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();

        var response = await client.PostAsJsonAsync(Promotion, new { title = "ab", description = new string('x', 1001), expiresAt = factory.Time.GetUtcNow().AddYears(1).AddDays(1) }, Ct);
        var past = await client.PostAsJsonAsync(Promotion, new { title = "Promo", description = "d", expiresAt = factory.Time.GetUtcNow().AddMinutes(-1) }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct);
        Assert.Equal(["description", "expiresAt", "title"], body!.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
        Assert.Equal("expiresAt", (await HttpAssert.ErrorAsync(past, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task Routes_Anonymous401_WithoutBusinessPlan403_WithoutBusiness404()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Promotion, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var (customer, _) = await factory.OwnerAsync(PlanCode.Customer);
        await HttpAssert.ErrorAsync(await customer.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct), HttpStatusCode.Forbidden, AccessCodes.BusinessPlanRequired);
        var (nobody, _) = await factory.OwnerAsync(null);
        await HttpAssert.ErrorAsync(await nobody.GetAsync(Promotion, Ct), HttpStatusCode.Forbidden, AccessCodes.SubscriptionRequired);

        var (owner, _) = await factory.OwnerAsync(PlanCode.Premium);
        await HttpAssert.ErrorAsync(await owner.GetAsync(Promotion, Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(await owner.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);

        var (withBusiness, _, _) = await factory.OwnerWithBusinessAsync();
        await HttpAssert.ErrorAsync(await withBusiness.GetAsync(Promotion, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(await withBusiness.PostAsync(ImageUploads, null, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
    }

    [Fact]
    public async Task BusinessEdit_RewritesTheDenormalizedBusinessAndSearchText()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client, "Medialunas");

        var edit = await client.PutAsJsonAsync(new Uri(BusinessesEndpoints.MinePath, UriKind.Relative), BusinessRequest("$Ñandú Café", CategoryDefaults.DefaultId("servicios")), Ct);

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var stored = await factory.FindPromotionAsync(created.Id);
        Assert.Equal(("$Ñandú Café", "Servicios", "medialunas $nandu cafe"), (stored.Business.Name, stored.Business.CategoryName, stored.SearchText));
        Assert.Equal("Medialunas", stored.Title);
    }

    [Fact]
    public async Task CategoryRename_RewritesTheCategoryNameOnPromotions()
    {
        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);
        var adminClient = factory.CreateClientAs(admin);
        var category = await ApiJson.ContentAsync<CategoryResponse>(
            await adminClient.PostAsJsonAsync(new Uri(CategoriesEndpoints.AdminPath, UriKind.Relative), new { name = $"Ópticas {Guid.NewGuid():N}"[..20], sortOrder = 500 }, Ct));
        var (client, _, _) = await factory.OwnerWithBusinessAsync(categoryId: category.Id);
        var created = await factory.PublishAsync(client);
        var renamed = $"Lentes {Guid.NewGuid():N}"[..20];

        var response = await adminClient.PutAsJsonAsync(new Uri($"{CategoriesEndpoints.AdminPath}/{category.Id}", UriKind.Relative), new { name = renamed, sortOrder = 500 }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(renamed, (await factory.FindPromotionAsync(created.Id)).Business.CategoryName);
    }

    [Fact]
    public async Task OwnerPlanEnd_ReachesThePromotion_AndHidesItWhenAccessEnds()
    {
        var (client, member, business) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client, days: 60);
        await factory.SeedSubscriptionAsync(member.PublicId, plan: PlanCode.Business, configure: s => s.PaidThrough = factory.Time.GetUtcNow().AddDays(5).UtcDateTime);
        var directory = factory.Get<IBusinessDirectory>();
        Assert.Equal(created.Id, (await directory.GetVisiblePromotionAsync(business.Id, Ct))?.PromotionId);

        await client.DeleteAsync(new Uri("/api/v1/users/me/subscription", UriKind.Relative), Ct);
        await factory.DrainOutboxAsync();

        var accessUntil = factory.Time.GetUtcNow().AddDays(5).UtcDateTime;
        Assert.Equal(accessUntil, (await factory.FindPromotionAsync(created.Id)).Business.OwnerBusinessPlanUntil);
        var repository = factory.Get<IPromotionsRepository>();
        Assert.NotNull(await repository.FindVisibleByBusinessAsync(business.Id, accessUntil.AddSeconds(-1), Ct));
        Assert.Null(await repository.FindVisibleByBusinessAsync(business.Id, accessUntil, Ct));
    }

    [Fact]
    public async Task VisiblePromotion_FollowsTheSingleVisibilityRule()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client, days: 10);
        var repository = factory.Get<IPromotionsRepository>();
        var now = factory.Time.GetUtcNow();

        var visible = await factory.Get<IBusinessDirectory>().GetVisiblePromotionAsync(business.Id, Ct);

        Assert.Equal(new VisiblePromotion(created.Id, created.Title, created.ExpiresAt), visible);
        Assert.NotNull(await repository.FindVisibleAsync(created.Id, now.AddDays(10).AddSeconds(-1).UtcDateTime, Ct));
        Assert.Null(await repository.FindVisibleAsync(created.Id, now.AddDays(10).UtcDateTime, Ct));
        Assert.True((await factory.FindPromotionAsync(created.Id)).IsVisible(now.UtcDateTime));
        await factory.SuspendAsync(business.Id);
        await factory.Promotions().UpdateOneAsync(
            p => p.PublicId == created.Id, Builders<PromotionDocument>.Update.Set(p => p.Business.Suspended, true), cancellationToken: Ct);
        Assert.Null(await factory.Get<IBusinessDirectory>().GetVisiblePromotionAsync(business.Id, Ct));
        Assert.Null(await factory.Get<IBusinessDirectory>().GetVisiblePromotionAsync(Guid.NewGuid().ToString(), Ct));
    }

    [Fact]
    public async Task Create_PublishesPromotionPublished()
    {
        var (client, _, business) = await factory.OwnerWithBusinessAsync();

        var created = await factory.PublishAsync(client);

        var message = await factory.Database.GetCollection<BsonDocument>("outbox")
            .Find(new BsonDocument { ["type"] = OutboxEventTypes.NameOf(typeof(PromotionPublished)), ["payload.promotionId"] = created.Id })
            .SingleAsync(Ct);
        Assert.Equal((business.Id, PromotionsData.Restaurantes), (message["payload"]["businessId"].AsString, message["payload"]["categoryId"].AsString));
    }

    [Fact]
    public async Task PersonalData_ExportsPromotions_AndErasingDeletesThemAndTheirImages()
    {
        var (client, member, _) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client, "Promo exportada");
        var storageId = await UploadImageAsync(client);

        var export = JsonNode.Parse(await (await client.GetAsync(new Uri("/api/v1/users/me/export", UriKind.Relative), Ct)).Content.ReadAsStringAsync(Ct))!;
        await factory.Get<IEnumerable<IPersonalDataSource>>().Single(s => s.Name == "catalog").EraseAsync(member.PublicId, Ct);

        Assert.Equal("Promo exportada", export["sections"]!["catalog"]!["promotions"]![0]!["title"]!.GetValue<string>());
        Assert.False(await factory.Promotions().Find(p => p.PublicId == created.Id).AnyAsync(Ct));
        Assert.Contains(storageId, factory.Images.Deleted);
    }

    [Fact]
    public async Task Indexes_ExistOnPromotionsAndImageUploads()
    {
        _ = factory.Server;
        var promotions = await (await factory.Database.GetCollection<BsonDocument>("promotions").Indexes.ListAsync(Ct)).ToListAsync(Ct);
        var uploads = await (await factory.Database.GetCollection<BsonDocument>("imageUploads").Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Superset(
            new HashSet<string> { "publicId_unique", PromotionsIndexes.ActivePerBusiness, PromotionsIndexes.Feed, PromotionsIndexes.CategoryFeed, "status_expiresAt", "businessId_createdAt", "ownerMemberId" },
            new HashSet<string>(promotions.Select(i => i["name"].AsString)));
        var active = promotions.Single(i => i["name"] == PromotionsIndexes.ActivePerBusiness);
        Assert.Equal((true, new BsonDocument("status", "ACTIVE")), (active["unique"].AsBoolean, active["partialFilterExpression"].AsBsonDocument));
        Assert.Contains(uploads, i => i["name"] == "storageId_unique");
        Assert.False(uploads.Single(i => i["name"] == PromotionsIndexes.UploadsByAge).Contains("expireAfterSeconds"));
    }

    [Fact]
    public async Task Indexes_EnsuredOnADatabaseWithTheOldUploadTtl_DropIt_SoTicketsOutliveTheirUploads()
    {
        _ = factory.Server;
        var uploads = factory.Database.GetCollection<BsonDocument>("imageUploads").Indexes;
        await uploads.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("issuedAt"),
                new CreateIndexOptions { Name = PromotionsIndexes.ReplacedUploadTtl, ExpireAfter = TimeSpan.FromMinutes(15) }),
            cancellationToken: Ct);

        await new PromotionsIndexes().EnsureAsync(factory.Database, Ct);
        await new PromotionsIndexes().EnsureAsync(factory.Database, Ct);

        var indexes = await (await uploads.ListAsync(Ct)).ToListAsync(Ct);
        Assert.DoesNotContain(indexes, i => i.Contains("expireAfterSeconds"));
        Assert.Contains(indexes, i => i["name"] == PromotionsIndexes.UploadsByAge);
    }

    [Fact]
    public async Task ImageUpload_TicketThenConfirm_AttachesTheImage()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        var created = await factory.PublishAsync(client);

        var ticketResponse = await client.PostAsync(ImageUploads, null, Ct);

        Assert.Equal(HttpStatusCode.Created, ticketResponse.StatusCode);
        var ticket = await ApiJson.ContentAsync<UploadTicket>(ticketResponse);
        var storageId = ticket.Fields["public_id"];
        Assert.StartsWith($"clublibertador/test/promotions/{created.Id}-", storageId, StringComparison.Ordinal);
        Assert.Equal((InMemoryImageStorage.UploadUrl, factory.Time.GetUtcNow().AddMinutes(10)), (ticket.UploadUrl, ticket.ExpiresAt));
        factory.Images.Upload(storageId);

        var confirmed = await client.PutAsJsonAsync(Image, new { storageId }, Ct);

        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal($"https://res.cloudinary.test/w_1200/{storageId}", (await ApiJson.ContentAsync<PromotionImageResponse>(confirmed)).ImageUrl);
        Assert.Equal($"https://res.cloudinary.test/w_1200/{storageId}", (await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct))).ImageUrl);
        var stored = (await factory.FindPromotionAsync(created.Id)).Image!;
        Assert.Equal((storageId, 1600, 900), (stored.StorageId, stored.Width, stored.Height));
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
    }

    [Fact]
    public async Task ImageConfirm_ForeignExpiredMissingOrEmpty_Returns400()
    {
        var (other, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(other);
        var foreign = await TicketAsync(other);
        factory.Images.Upload(foreign);
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(client);
        var notUploaded = await TicketAsync(client);
        var expired = await TicketAsync(client);
        factory.Images.Upload(expired);

        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId = foreign }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId = notUploaded }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId = "" }, Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        factory.Time.Advance(TimeSpan.FromMinutes(15));
        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId = expired }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        Assert.True(factory.Images.Stored.ContainsKey(foreign));
    }

    [Theory]
    [InlineData(1600, 1000, "jpg", 250_000L)]
    [InlineData(640, 360, "png", 100_000L)]
    [InlineData(1600, 900, "gif", 100_000L)]
    [InlineData(1600, 900, "webp", 6_000_000L)]
    public async Task ImageConfirm_ImageOutsideTheRules_Returns400AndDeletesIt(int width, int height, string format, long bytes)
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(client);
        var storageId = await TicketAsync(client);
        factory.Images.Upload(storageId, width, height, format, bytes);

        await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);

        Assert.Contains(storageId, factory.Images.Deleted);
    }

    [Fact]
    public async Task ImageConfirm_ReplacingAnImage_DeletesThePreviousOne()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(client);
        var first = await UploadImageAsync(client);

        var second = await UploadImageAsync(client);

        Assert.Contains(first, factory.Images.Deleted);
        Assert.DoesNotContain(second, factory.Images.Deleted);
    }

    [Fact]
    public async Task ImageConfirm_StorageUnavailable_Returns503()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(client);
        var storageId = await TicketAsync(client);
        factory.Images.Upload(storageId);
        factory.Images.Unavailable = true;
        try
        {
            await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Image, new { storageId }, Ct), HttpStatusCode.ServiceUnavailable, MediaErrorCodes.Unavailable);
        }
        finally
        {
            factory.Images.Unavailable = false;
        }

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(Image, new { storageId }, Ct)).StatusCode);
    }

    [Fact]
    public void ImageUploadTickets_UseTheirRateLimitPolicy()
    {
        _ = factory.Server;
        var endpoint = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == PromotionsEndpoints.ImageUploadsPath);

        Assert.Equal(RateLimitPolicies.ImageUploads, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
    }

    [Fact]
    public async Task CreateAndUpdate_ReturnTheStoredMillisecondTimestamps()
    {
        var (client, _, _) = await factory.OwnerWithBusinessAsync();
        factory.Time.Advance(TimeSpan.FromTicks(1_234_567));
        try
        {
            object Request(string title) => new { title, description = "d", expiresAt = factory.Time.GetUtcNow().AddDays(30).AddTicks(4_321) };

            var created = await ApiJson.ContentAsync<OwnPromotionResponse>(await client.PostAsJsonAsync(Promotion, Request("Primera"), Ct));
            var afterCreate = await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct));
            factory.Time.Advance(TimeSpan.FromTicks(7_654_321));
            var updated = await ApiJson.ContentAsync<OwnPromotionResponse>(await client.PutAsJsonAsync(Promotion, Request("Segunda"), Ct));
            var afterUpdate = await ApiJson.ContentAsync<OwnPromotionResponse>(await client.GetAsync(Promotion, Ct));

            Assert.Equal((afterCreate.CreatedAt, afterCreate.UpdatedAt, afterCreate.ExpiresAt), (created.CreatedAt, created.UpdatedAt, created.ExpiresAt));
            Assert.Equal((afterUpdate.CreatedAt, afterUpdate.UpdatedAt, afterUpdate.ExpiresAt), (updated.CreatedAt, updated.UpdatedAt, updated.ExpiresAt));
            Assert.Equal(0, updated.ExpiresAt.Ticks % TimeSpan.TicksPerMillisecond);
        }
        finally
        {
            factory.AlignTimeToMilliseconds();
        }
    }
    private static async Task<string> TicketAsync(HttpClient client)
    {
        var response = await client.PostAsync(ImageUploads, null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ApiJson.ContentAsync<UploadTicket>(response)).Fields["public_id"];
    }

    private async Task<string> UploadImageAsync(HttpClient client)
    {
        var storageId = await TicketAsync(client);
        factory.Images.Upload(storageId);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(Image, new { storageId }, Ct)).StatusCode);
        return storageId;
    }
}
