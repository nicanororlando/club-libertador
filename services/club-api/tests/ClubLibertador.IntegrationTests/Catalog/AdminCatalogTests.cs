using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Catalog.Features.Admin;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.PromotionsData;

namespace ClubLibertador.IntegrationTests.Catalog;

/// <summary>The promotions setup with the outbox and the jobs dispatched by the tests.</summary>
public sealed class AdminCatalogFactory : ApiFactory
{
    public AdminCatalogFactory() => WithoutHostedService<OutboxBackgroundService>()
        .WithoutHostedService<BillingJobsHostedService>()
        .WithoutHostedService<PromotionJobsHostedService>();
}

public sealed class AdminCatalogTests(AdminCatalogFactory factory) : IClassFixture<AdminCatalogFactory>
{
    private const string BusinessesPath = AdminCatalogEndpoints.BusinessesPath;
    private const string PromotionsPath = AdminCatalogEndpoints.PromotionsPath;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Routes_Anonymous401_NonAdmin403_AdminWithoutMfa403()
    {
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var noMfa = TestIdentity.NewMember();
        await factory.SeedMemberAsync(m => m.IsAdmin = true, noMfa);
        string[] paths = [BusinessesPath, $"{BusinessesPath}/{business.Id}", PromotionsPath, AdminCatalogEndpoints.StatsPath];

        foreach (var path in paths)
        {
            await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Relative(path), Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
            await HttpAssert.ErrorAsync(await owner.GetAsync(Relative(path), Ct), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
            await HttpAssert.ErrorAsync(await factory.CreateClientAs(noMfa).GetAsync(Relative(path), Ct), HttpStatusCode.Forbidden, AccessCodes.MfaRequired);
        }

        await HttpAssert.ErrorAsync(
            await owner.PostAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}/activate"), new { }, Ct), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
        await HttpAssert.ErrorAsync(
            await owner.PostAsJsonAsync(Relative(PromotionsPath), AdminPromotion(business.Id), Ct), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
    }

    [Fact]
    public async Task ListBusinesses_FiltersByStatusAndNamePrefix_SortsByName_AndShowsTheOwner()
    {
        var (admin, _) = await AdminAsync();
        var token = Token();
        var (_, ownerB, zeta) = await factory.OwnerWithBusinessAsync($"Ñandú {token} Zeta");
        var (_, _, alfa) = await factory.OwnerWithBusinessAsync($"nandu {token} Alfa");
        await factory.OwnerWithBusinessAsync($"Otro {token}");
        await SuspendAsync(admin, alfa.Id);

        var byName = await ListBusinessesAsync(admin, $"?q=NANDU%20{token}&sort=name");
        var suspended = await ListBusinessesAsync(admin, $"?q=nandu%20{token}&status=SUSPENDED");

        Assert.Equal([alfa.Id, zeta.Id], byName.Content.Select(b => b.Id));
        Assert.Equal(2, byName.Metadata.Pagination!.Total);
        var zetaRow = byName.Content[1];
        Assert.Equal((ownerB.PublicId, "Restaurantes", DateTime.MaxValue.Year), (zetaRow.OwnerMemberId, zetaRow.CategoryName, zetaRow.OwnerBusinessPlanUntil!.Value.Year));
        Assert.Equal(alfa.Id, Assert.Single(suspended.Content).Id);
        Assert.Equal("Incumple las reglas", suspended.Content[0].SuspendedReason);
    }

    [Theory]
    [InlineData("?status=PAUSED", "status")]
    [InlineData("?sort=address", "sort")]
    [InlineData("?limit=101", "limit")]
    public async Task ListBusinesses_InvalidQuery_Returns400(string query, string field)
    {
        var (admin, _) = await AdminAsync();

        var error = await HttpAssert.ErrorAsync(await admin.GetAsync(Relative(BusinessesPath + query), Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);

        Assert.Equal(field, error.Errors[0].Field);
    }

    [Fact]
    public async Task GetBusiness_ReturnsIt_AndUnknownReturns404()
    {
        var (admin, _) = await AdminAsync();
        var (_, owner, business) = await factory.OwnerWithBusinessAsync();

        var found = await ApiJson.ContentAsync<AdminBusinessResponse>(await admin.GetAsync(Relative($"{BusinessesPath}/{business.Id}"), Ct));

        Assert.Equal((business.Id, owner.PublicId, BusinessStatus.Active, true), (found.Id, found.OwnerMemberId, found.Status, found.Visible));
        await HttpAssert.ErrorAsync(
            await admin.GetAsync(Relative($"{BusinessesPath}/{Guid.NewGuid()}"), Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
    }

    [Fact]
    public async Task UpdateBusiness_EditsASuspendedBusiness_RewritesItsPromotion_AndIsAudited()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        await SuspendAsync(admin, business.Id);

        var response = await admin.PutAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}"), BusinessRequest("Nombre corregido"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ApiJson.ContentAsync<AdminBusinessResponse>(response);
        Assert.Equal(("Nombre corregido", BusinessStatus.Suspended), (updated.Name, updated.Status));
        var stored = await factory.FindPromotionAsync(promotion.Id);
        Assert.Equal(("Nombre corregido", true), (stored.Business.Name, stored.Business.Suspended));
        AssertAudited(CatalogAuditActions.BusinessUpdated, adminMember.PublicId, business.Id);
        await HttpAssert.ErrorAsync(
            await owner.PutAsJsonAsync(Relative(BusinessesEndpoints.MinePath), BusinessRequest("Del dueño"), Ct), HttpStatusCode.Conflict, BusinessErrorCodes.Suspended);
    }

    [Fact]
    public async Task UpdateBusiness_InvalidOrUnknown_Returns400Or404()
    {
        var (admin, _) = await AdminAsync();
        var (_, _, business) = await factory.OwnerWithBusinessAsync();

        var invalid = await admin.PutAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}"), BusinessRequest("X"), Ct);
        var unknown = await admin.PutAsJsonAsync(Relative($"{BusinessesPath}/{Guid.NewGuid()}"), BusinessRequest("Válido"), Ct);

        Assert.Equal("name", (await HttpAssert.ErrorAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
        await HttpAssert.ErrorAsync(unknown, HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
    }

    [Fact]
    public async Task Suspend_HidesThePromotionAtOnce_PublishesTheEvent_AndTwiceReturns409()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        var detail = Relative($"/api/v1/promotions/{promotion.Id}");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(detail, Ct)).StatusCode);

        var response = await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}/suspend"), new { reason = "  Incumple las reglas  " }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var suspended = await ApiJson.ContentAsync<AdminBusinessResponse>(response);
        Assert.Equal((BusinessStatus.Suspended, false, "Incumple las reglas"), (suspended.Status, suspended.Visible, suspended.SuspendedReason));
        Assert.Equal(factory.Time.GetUtcNow(), suspended.SuspendedAt);
        await HttpAssert.ErrorAsync(await owner.GetAsync(detail, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        Assert.Null(await factory.Get<IBusinessDirectory>().GetVisiblePromotionAsync(business.Id, Ct));
        var mine = await ApiJson.ContentAsync<BusinessResponse>(await owner.GetAsync(Relative(BusinessesEndpoints.MinePath), Ct));
        Assert.Equal(BusinessStatus.Suspended, mine.Status);
        var stored = await factory.BusinessCollection().Find(b => b.PublicId == business.Id).SingleAsync(Ct);
        Assert.Equal(adminMember.PublicId, stored.SuspendedByMemberId);
        Assert.Equal(1, await CountEventsAsync<BusinessSuspended>(business.Id));
        AssertAudited(CatalogAuditActions.BusinessSuspended, adminMember.PublicId, business.Id);

        await HttpAssert.ErrorAsync(
            await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}/suspend"), new { reason = "Otra vez" }, Ct),
            HttpStatusCode.Conflict,
            AdminCatalogErrorCodes.AlreadySuspended);
        Assert.Equal(1, await CountEventsAsync<BusinessSuspended>(business.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Suspend_WithoutAReason_Returns400(string? reason)
    {
        var (admin, _) = await AdminAsync();
        var (_, _, business) = await factory.OwnerWithBusinessAsync();

        var response = await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}/suspend"), new { reason }, Ct);

        Assert.Equal("reason", (await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
        var tooLong = await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{business.Id}/suspend"), new { reason = new string('x', 201) }, Ct);
        await HttpAssert.ErrorAsync(tooLong, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
    }

    [Fact]
    public async Task SuspendAndActivate_UnknownBusiness_Return404()
    {
        var (admin, _) = await AdminAsync();
        var id = Guid.NewGuid();

        await HttpAssert.ErrorAsync(
            await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{id}/suspend"), new { reason = "x" }, Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(
            await admin.PostAsync(Relative($"{BusinessesPath}/{id}/activate"), null, Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
    }

    [Fact]
    public async Task Activate_RestoresTheBusinessAndItsPromotion_AndActiveReturns409()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        await HttpAssert.ErrorAsync(
            await admin.PostAsync(Relative($"{BusinessesPath}/{business.Id}/activate"), null, Ct), HttpStatusCode.Conflict, AdminCatalogErrorCodes.AlreadyActive);
        await SuspendAsync(admin, business.Id);

        var response = await admin.PostAsync(Relative($"{BusinessesPath}/{business.Id}/activate"), null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var active = await ApiJson.ContentAsync<AdminBusinessResponse>(response);
        Assert.Equal((BusinessStatus.Active, true, null, null), (active.Status, active.Visible, active.SuspendedReason, active.SuspendedAt));
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(Relative($"/api/v1/promotions/{promotion.Id}"), Ct)).StatusCode);
        Assert.False((await factory.FindPromotionAsync(promotion.Id)).Business.Suspended);
        Assert.Equal(1, await CountEventsAsync<BusinessActivated>(business.Id));
        AssertAudited(CatalogAuditActions.BusinessActivated, adminMember.PublicId, business.Id);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(Relative(BusinessesEndpoints.MinePath), BusinessRequest("Del dueño"), Ct)).StatusCode);
    }

    [Fact]
    public async Task CreatePromotion_OnBehalfOfABusiness_Returns201_AndOnlyOneActive()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, ownerMember, business) = await factory.OwnerWithBusinessAsync();

        var response = await admin.PostAsJsonAsync(Relative(PromotionsPath), AdminPromotion(business.Id), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ApiJson.ContentAsync<AdminPromotionResponse>(response);
        Assert.Equal($"{PromotionsPath}/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal((business.Id, business.Name, true, PromotionStatus.Active), (created.BusinessId, created.BusinessName, created.LastEditedByAdmin, created.Status));
        Assert.Equal(ownerMember.PublicId, (await factory.FindPromotionAsync(created.Id)).OwnerMemberId);
        var mine = await ApiJson.ContentAsync<OwnPromotionResponse>(await owner.GetAsync(Promotion, Ct));
        Assert.Equal((created.Id, true), (mine.Id, mine.LastEditedByAdmin));
        AssertAudited(CatalogAuditActions.PromotionCreated, adminMember.PublicId, created.Id);
        Assert.Equal(created.Id, (await ApiJson.ContentAsync<AdminPromotionResponse>(await admin.GetAsync(Relative($"{PromotionsPath}/{created.Id}"), Ct))).Id);

        await HttpAssert.ErrorAsync(
            await admin.PostAsJsonAsync(Relative(PromotionsPath), AdminPromotion(business.Id), Ct), HttpStatusCode.Conflict, PromotionErrorCodes.AlreadyActive);
        await HttpAssert.ErrorAsync(await owner.PostAsJsonAsync(Promotion, PromotionRequest(factory), Ct), HttpStatusCode.Conflict, PromotionErrorCodes.AlreadyActive);
    }

    [Fact]
    public async Task CreatePromotion_SuspendedUnknownOrInvalid_Returns409_404_400()
    {
        var (admin, _) = await AdminAsync();
        var (_, _, business) = await factory.OwnerWithBusinessAsync();
        await SuspendAsync(admin, business.Id);

        await HttpAssert.ErrorAsync(
            await admin.PostAsJsonAsync(Relative(PromotionsPath), AdminPromotion(business.Id), Ct), HttpStatusCode.Conflict, BusinessErrorCodes.Suspended);
        await HttpAssert.ErrorAsync(
            await admin.PostAsJsonAsync(Relative(PromotionsPath), AdminPromotion(Guid.NewGuid().ToString()), Ct), HttpStatusCode.NotFound, BusinessErrorCodes.NotFound);
        var invalid = await admin.PostAsJsonAsync(
            Relative(PromotionsPath), new { businessId = "", title = "ab", description = "d", expiresAt = factory.Time.GetUtcNow().AddDays(-1) }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var body = await invalid.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct);
        Assert.Equal(["businessId", "expiresAt", "title"], body!.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task UpdatePromotion_MarksItEditedByAdmin_UntilTheOwnerEditsIt()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        await SuspendAsync(admin, business.Id);

        var response = await admin.PutAsJsonAsync(
            Relative($"{PromotionsPath}/{promotion.Id}"), new { title = "Título corregido", description = "", expiresAt = factory.Time.GetUtcNow().AddDays(20) }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ApiJson.ContentAsync<AdminPromotionResponse>(response);
        Assert.Equal(("Título corregido", true), (updated.Title, updated.LastEditedByAdmin));
        Assert.Equal("titulo corregido panaderia san martin", (await factory.FindPromotionAsync(promotion.Id)).SearchText);
        AssertAudited(CatalogAuditActions.PromotionUpdated, adminMember.PublicId, promotion.Id);
        await ActivateAsync(admin, business.Id);
        Assert.True((await ApiJson.ContentAsync<OwnPromotionResponse>(await owner.GetAsync(Promotion, Ct))).LastEditedByAdmin);

        var ownEdit = await owner.PutAsJsonAsync(Promotion, PromotionRequest(factory, "Del dueño"), Ct);

        Assert.False((await ApiJson.ContentAsync<OwnPromotionResponse>(ownEdit)).LastEditedByAdmin);
        Assert.False((await factory.FindPromotionAsync(promotion.Id)).LastEditedByAdmin);
    }

    [Fact]
    public async Task UpdatePromotion_EndedUnknownOrInvalid_Returns409_404_400()
    {
        var (admin, _) = await AdminAsync();
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        var path = Relative($"{PromotionsPath}/{promotion.Id}");

        var invalid = await admin.PutAsJsonAsync(path, new { title = "ab", description = "d", expiresAt = factory.Time.GetUtcNow().AddDays(1) }, Ct);
        await factory.Promotions().UpdateOneAsync(
            p => p.PublicId == promotion.Id, Builders<PromotionDocument>.Update.Set(p => p.Status, PromotionStatus.Ended), cancellationToken: Ct);

        await HttpAssert.ErrorAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        await HttpAssert.ErrorAsync(await admin.PutAsJsonAsync(path, PromotionRequest(factory), Ct), HttpStatusCode.Conflict, PromotionErrorCodes.NotActive);
        await HttpAssert.ErrorAsync(await admin.PostAsync(Relative($"{PromotionsPath}/{promotion.Id}/image-uploads"), null, Ct), HttpStatusCode.Conflict, PromotionErrorCodes.NotActive);
        await HttpAssert.ErrorAsync(
            await admin.PutAsJsonAsync(Relative($"{PromotionsPath}/{Guid.NewGuid()}"), PromotionRequest(factory), Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(
            await admin.GetAsync(Relative($"{PromotionsPath}/{Guid.NewGuid()}"), Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
    }

    [Fact]
    public async Task DeletePromotion_RemovesItAndItsImage_ThenReturns404()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        var storageId = await UploadImageAsync(admin, promotion.Id);
        var path = Relative($"{PromotionsPath}/{promotion.Id}");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(path, Ct)).StatusCode);

        Assert.Equal(PromotionStatus.Deleted, (await factory.FindPromotionAsync(promotion.Id)).Status);
        Assert.Contains(storageId, factory.Images.Deleted);
        AssertAudited(CatalogAuditActions.PromotionDeleted, adminMember.PublicId, promotion.Id);
        await HttpAssert.ErrorAsync(await admin.DeleteAsync(path, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        await HttpAssert.ErrorAsync(await owner.GetAsync(Promotion, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
    }

    [Fact]
    public async Task Image_TicketThenConfirm_AttachesIt_MarksItEditedByAdmin_AndRejectsInvalidImages()
    {
        var (admin, adminMember) = await AdminAsync();
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);

        var storageId = await UploadImageAsync(admin, promotion.Id);

        var stored = await factory.FindPromotionAsync(promotion.Id);
        Assert.Equal((storageId, true), (stored.Image!.StorageId, stored.LastEditedByAdmin));
        AssertAudited(CatalogAuditActions.PromotionImageUploadIssued, adminMember.PublicId, promotion.Id);
        AssertAudited(CatalogAuditActions.PromotionImageSet, adminMember.PublicId, promotion.Id);
        var image = Relative($"{PromotionsPath}/{promotion.Id}/image");
        await HttpAssert.ErrorAsync(await admin.PutAsJsonAsync(image, new { storageId }, Ct), HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        await HttpAssert.ErrorAsync(await admin.PutAsJsonAsync(image, new { storageId = "" }, Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        await HttpAssert.ErrorAsync(
            await admin.PostAsync(Relative($"{PromotionsPath}/{Guid.NewGuid()}/image-uploads"), null, Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
    }

    [Fact]
    public async Task Image_StorageUnavailable_Returns503()
    {
        var (admin, _) = await AdminAsync();
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner);
        var storageId = await TicketAsync(admin, promotion.Id);
        factory.Images.Upload(storageId);
        factory.Images.Unavailable = true;
        try
        {
            await HttpAssert.ErrorAsync(
                await admin.PutAsJsonAsync(Relative($"{PromotionsPath}/{promotion.Id}/image"), new { storageId }, Ct),
                HttpStatusCode.ServiceUnavailable,
                MediaErrorCodes.Unavailable);
        }
        finally
        {
            factory.Images.Unavailable = false;
        }
    }

    [Fact]
    public void ImageUploadTickets_UseTheirRateLimitPolicy()
    {
        _ = factory.Server;
        var endpoint = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == $"{PromotionsPath}/{{promotionId}}/image-uploads");

        Assert.Equal(RateLimitPolicies.ImageUploads, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
    }

    [Fact]
    public async Task ListPromotions_FiltersByShownStatusAndBusiness()
    {
        var (admin, _) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var ended = await factory.PublishAsync(owner, "Vencida", days: 1);
        factory.Time.Advance(TimeSpan.FromDays(2));
        var active = await factory.PublishAsync(owner, "Vigente");
        var (other, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(other);
        var expired = (await factory.FindPromotionAsync(ended.Id)).Status;

        var all = await ListPromotionsAsync(admin, $"?businessId={business.Id}");
        var onlyActive = await ListPromotionsAsync(admin, $"?businessId={business.Id}&status=ACTIVE");
        var onlyEnded = await ListPromotionsAsync(admin, $"?businessId={business.Id}&status=ENDED");

        Assert.Equal(PromotionStatus.Ended, expired);
        Assert.Equal([active.Id, ended.Id], all.Content.Select(p => p.Id));
        Assert.Equal(active.Id, Assert.Single(onlyActive.Content).Id);
        Assert.Equal((ended.Id, business.Name), (Assert.Single(onlyEnded.Content).Id, onlyEnded.Content[0].BusinessName));
        await HttpAssert.ErrorAsync(await admin.GetAsync(Relative($"{PromotionsPath}?status=PAUSED"), Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
    }

    [Fact]
    public async Task ListPromotions_ActivePastItsExpiry_IsListedAsEnded()
    {
        var (admin, _) = await AdminAsync();
        var (owner, _, business) = await factory.OwnerWithBusinessAsync();
        var promotion = await factory.PublishAsync(owner, days: 1);
        await factory.Promotions().UpdateOneAsync(
            p => p.PublicId == promotion.Id,
            Builders<PromotionDocument>.Update.Set(p => p.ExpiresAt, factory.Time.GetUtcNow().UtcDateTime),
            cancellationToken: Ct);

        var onlyEnded = await ListPromotionsAsync(admin, $"?businessId={business.Id}&status=ENDED");
        var onlyActive = await ListPromotionsAsync(admin, $"?businessId={business.Id}&status=ACTIVE");

        Assert.Equal((promotion.Id, PromotionStatus.Ended), (Assert.Single(onlyEnded.Content).Id, onlyEnded.Content[0].Status));
        Assert.Empty(onlyActive.Content);
    }

    [Fact]
    public async Task Stats_CountBusinessesAndVisiblePromotions()
    {
        var (admin, _) = await AdminAsync();
        var before = await StatsAsync(admin);
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(owner);
        var (other, _, suspended) = await factory.OwnerWithBusinessAsync();
        await factory.PublishAsync(other);
        await SuspendAsync(admin, suspended.Id);

        var after = await StatsAsync(admin);

        Assert.Equal(
            (before.TotalBusinesses + 2, before.VisibleBusinesses + 1, before.SuspendedBusinesses + 1, before.VisiblePromotions + 1),
            (after.TotalBusinesses, after.VisibleBusinesses, after.SuspendedBusinesses, after.VisiblePromotions));
    }

    [Fact]
    public async Task Indexes_ExistForTheAdminLists()
    {
        _ = factory.Server;
        var businesses = await IndexNamesAsync("businesses");
        var promotions = await IndexNamesAsync("promotions");

        Assert.Superset(new HashSet<string> { BusinessesIndexes.AdminByStatus, BusinessesIndexes.AdminAll, "nameKey" }, businesses);
        Assert.Superset(new HashSet<string> { PromotionsIndexes.AdminByStatus, PromotionsIndexes.AdminAll, "businessId_createdAt" }, promotions);
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    private static string Token() => "t" + Guid.NewGuid().ToString("N")[..10];

    private object AdminPromotion(string businessId) => new
    {
        businessId,
        title = "Promo de la administración",
        description = "Publicada por la administración.",
        expiresAt = factory.Time.GetUtcNow().AddDays(30),
    };

    private async Task<(HttpClient Client, MemberDocument Member)> AdminAsync()
    {
        var identity = TestIdentity.NewMember(name: "Admin", mfa: true);
        var member = await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return (factory.CreateClientAs(identity), member);
    }

    private static async Task SuspendAsync(HttpClient admin, string businessId) =>
        Assert.Equal(
            HttpStatusCode.OK,
            (await admin.PostAsJsonAsync(Relative($"{BusinessesPath}/{businessId}/suspend"), new { reason = "Incumple las reglas" }, Ct)).StatusCode);

    private static async Task ActivateAsync(HttpClient admin, string businessId) =>
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(Relative($"{BusinessesPath}/{businessId}/activate"), null, Ct)).StatusCode);

    private static async Task<ApiResponse<IReadOnlyList<AdminBusinessResponse>>> ListBusinessesAsync(HttpClient admin, string query)
    {
        var response = await admin.GetAsync(Relative(BusinessesPath + query), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiJson.EnvelopeAsync<IReadOnlyList<AdminBusinessResponse>>(response);
    }

    private static async Task<ApiResponse<IReadOnlyList<AdminPromotionResponse>>> ListPromotionsAsync(HttpClient admin, string query)
    {
        var response = await admin.GetAsync(Relative(PromotionsPath + query), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiJson.EnvelopeAsync<IReadOnlyList<AdminPromotionResponse>>(response);
    }

    private static async Task<CatalogStatsResponse> StatsAsync(HttpClient admin) =>
        await ApiJson.ContentAsync<CatalogStatsResponse>(await admin.GetAsync(Relative(AdminCatalogEndpoints.StatsPath), Ct));

    private static async Task<string> TicketAsync(HttpClient admin, string promotionId)
    {
        var response = await admin.PostAsync(Relative($"{PromotionsPath}/{promotionId}/image-uploads"), null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ApiJson.ContentAsync<UploadTicket>(response)).Fields["public_id"];
    }

    private async Task<string> UploadImageAsync(HttpClient admin, string promotionId)
    {
        var storageId = await TicketAsync(admin, promotionId);
        factory.Images.Upload(storageId);
        var response = await admin.PutAsJsonAsync(Relative($"{PromotionsPath}/{promotionId}/image"), new { storageId }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return storageId;
    }

    private Task<long> CountEventsAsync<TEvent>(string businessId) =>
        factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = OutboxEventTypes.NameOf(typeof(TEvent)), ["payload.businessId"] = businessId }, cancellationToken: Ct);

    private async Task<HashSet<string>> IndexNamesAsync(string collection)
    {
        var indexes = await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        return [.. indexes.Select(i => i["name"].AsString)];
    }

    private void AssertAudited(string action, string actor, string target) =>
        Assert.Contains(
            factory.Logs.InCategory(CatalogAudit.Category),
            e => Equals(e.State["Action"], action) && Equals(e.State["ActorMemberId"], actor) && Equals(e.State["TargetId"], target)
                && e.State["CorrelationId"] is string correlation && correlation != "none");
}
