using System.Globalization;
using System.Net;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Insights;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.RedemptionData;

namespace ClubLibertador.IntegrationTests.Redemption;

/// <summary>Spec 19: owner analytics, the admin report, its CSV and the dashboard counts, over Buenos Aires business days.</summary>
public sealed class InsightsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Analytics = new(InsightsEndpoints.AnalyticsPath, UriKind.Relative);
    private static readonly Uri Stats = new(InsightsEndpoints.StatsPath, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Analytics_CountsBusinessDaysInBuenosAires_ZeroFillsTheSeries_AndShowsViews()
    {
        var shop = await factory.ShopAsync();
        MoveToBusinessTime(new TimeOnly(0, 30));
        var now = factory.Time.GetUtcNow().UtcDateTime;
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddMinutes(-10));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddMinutes(-40));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-6).AddMinutes(-10));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-20));
        await InsertAsync(shop.Business.Id, "older-promotion", now.AddDays(-40));
        var (member, _) = await factory.MemberAsync();
        await member.GetAsync(new Uri($"/api/v1/promotions/{shop.PromotionId}", UriKind.Relative), Ct);

        var response = await shop.Client.GetAsync(Analytics, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var analytics = await ApiJson.ContentAsync<BusinessAnalytics>(response);
        Assert.Equal(new AnalyticsPromotion(shop.PromotionId, "20% de descuento", 1, "ACTIVE"), analytics.Promotion);
        Assert.Equal(new AnalyticsRedemptions(1, 3, 4, 4), analytics.Redemptions);
        Assert.Equal(30, analytics.Daily.Count);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(factory.Time.GetUtcNow(), BusinessTime.Zone).DateTime);
        Assert.Equal((today.AddDays(-29), today), (analytics.Daily[0].Date, analytics.Daily[^1].Date));
        Assert.Equal((1L, 1L), (analytics.Daily[^1].Count, analytics.Daily[^2].Count));
        Assert.Equal(4, analytics.Daily.Sum(d => d.Count));
    }

    [Fact]
    public async Task Analytics_WithoutPromotion_IsEmpty_WithoutBusiness404_WithoutBusinessPlan403()
    {
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var (noBusiness, _) = await factory.OwnerAsync();
        var (customer, _) = await factory.OwnerAsync(PlanCode.Customer);

        var analytics = await ApiJson.ContentAsync<BusinessAnalytics>(await owner.GetAsync(Analytics, Ct));

        Assert.Null(analytics.Promotion);
        Assert.Equal(new AnalyticsRedemptions(0, 0, 0, 0), analytics.Redemptions);
        Assert.All(analytics.Daily, d => Assert.Equal(0, d.Count));
        await HttpAssert.ErrorAsync(await noBusiness.GetAsync(Analytics, Ct), HttpStatusCode.NotFound, "business_not_found");
        await HttpAssert.ErrorAsync(await customer.GetAsync(Analytics, Ct), HttpStatusCode.Forbidden, AccessCodes.BusinessPlanRequired);
    }

    [Fact]
    public async Task AdminReport_FiltersByBusinessAndInclusiveBusinessDays_NewestFirst_Paged()
    {
        var shop = await factory.ShopAsync("Tienda Aurora");
        var other = await factory.ShopAsync();
        MoveToBusinessTime(new TimeOnly(12, 0));
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var today = Today();
        var newest = await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddHours(-1), "Ana");
        var middle = await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-1));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-3));
        await InsertAsync(other.Business.Id, other.PromotionId, now.AddHours(-2));

        var response = await (await AdminAsync()).GetAsync(
            Report($"?businessId={shop.Business.Id}&from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}&limit=1"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await ApiJson.EnvelopeAsync<IReadOnlyList<AdminRedemptionResponse>>(response);
        var item = Assert.Single(page.Content);
        Assert.Equal((newest.PublicId, "Tienda Aurora", "Ana", RedemptionMethod.Qr, shop.Business.Id), (item.Id, item.BusinessName, item.MemberDisplayName, item.Method, item.BusinessId));
        Assert.Equal(2, page.Metadata.Pagination?.Total);
        var second = await ApiJson.ContentAsync<IReadOnlyList<AdminRedemptionResponse>>(await (await AdminAsync()).GetAsync(
            Report($"?businessId={shop.Business.Id}&from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}&limit=1&offset=1"), Ct));
        Assert.Equal(middle.PublicId, Assert.Single(second).Id);
    }

    [Theory]
    [InlineData("?from=2099-02-10&to=2099-02-01", "to")]
    [InlineData("?from=2098-01-01&to=2099-01-02", "to")]
    [InlineData("?from=10-02-2099", "from")]
    [InlineData("?sort=businessName", "sort")]
    [InlineData("?limit=101", "limit")]
    public async Task AdminReport_InvalidFilters_Return400(string query, string field)
    {
        var response = await (await AdminAsync()).GetAsync(Report(query), Ct);

        Assert.Equal(field, (await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task AdminReport_ExactlyAYear_IsAllowed_AndNonAdminsGet403()
    {
        var shop = await factory.ShopAsync();

        var year = await (await AdminAsync()).GetAsync(Report("?from=2099-01-01&to=2099-12-31"), Ct);

        Assert.Equal(HttpStatusCode.OK, year.StatusCode);
        await HttpAssert.ErrorAsync(await shop.Client.GetAsync(Report(string.Empty), Ct), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
        await HttpAssert.ErrorAsync(await shop.Client.GetAsync(Stats, Ct), HttpStatusCode.Forbidden, AccessCodes.AdminRequired);
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Export(string.Empty), Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Export_IsASemicolonCsvWithBom_EscapingFormulas()
    {
        var shop = await factory.ShopAsync("Café del Parque");
        MoveToBusinessTime(new TimeOnly(9, 15));
        var now = factory.Time.GetUtcNow().UtcDateTime;
        await InsertAsync(shop.Business.Id, shop.PromotionId, now, "=HYPERLINK(\"x\")", RedemptionMethod.Words);
        var today = Today().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await (await AdminAsync()).GetAsync(Export($"?businessId={shop.Business.Id}&from={today}&to={today}"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal($"canjes-{today}-{today}.csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.True(response.Headers.CacheControl?.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n");
        Assert.Equal(RedemptionsCsv.Header, lines[0]);
        Assert.Equal($"{Today():dd/MM/yyyy} 09:15;Café del Parque;20% de descuento;\"'=HYPERLINK(\"\"x\"\")\";Palabras", lines[1]);
        Assert.Equal(string.Empty, lines[2]);
    }

    [Fact]
    public async Task Stats_CountTodayAndTheLast7And30BusinessDays()
    {
        var shop = await factory.ShopAsync();
        var admin = await AdminAsync();
        MoveToBusinessTime(new TimeOnly(10, 0));
        var before = await ApiJson.ContentAsync<RedemptionStatsResponse>(await admin.GetAsync(Stats, Ct));
        var now = factory.Time.GetUtcNow().UtcDateTime;
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddMinutes(-5));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-5));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-25));
        await InsertAsync(shop.Business.Id, shop.PromotionId, now.AddDays(-31));

        var after = await ApiJson.ContentAsync<RedemptionStatsResponse>(await admin.GetAsync(Stats, Ct));

        Assert.Equal((1L, 2L, 3L), (after.Today - before.Today, after.Last7Days - before.Last7Days, after.Last30Days - before.Last30Days));
    }

    [Fact]
    public void ExportRoute_IsRateLimited()
    {
        _ = factory.Server;
        var endpoint = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == InsightsEndpoints.ExportPath);

        Assert.Equal(RateLimitPolicies.RedemptionsExport, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
    }

    [Fact]
    public async Task Queries_UseTheRedemptionIndexes()
    {
        var shop = await factory.ShopAsync();
        await InsertAsync(shop.Business.Id, shop.PromotionId, factory.Time.GetUtcNow().UtcDateTime);
        var collection = factory.Database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

        var byBusiness = await ExplainAsync(collection, new BsonDocument("businessId", shop.Business.Id));
        var byDate = await ExplainAsync(collection, new BsonDocument("redeemedAt", new BsonDocument("$gte", DateTime.UnixEpoch)));

        Assert.Contains(RedemptionsIndexes.ByBusiness, byBusiness, StringComparison.Ordinal);
        Assert.Contains(RedemptionsIndexes.ByDate, byDate, StringComparison.Ordinal);
    }

    private static async Task<string> ExplainAsync(IMongoCollection<RedemptionDocument> collection, BsonDocument filter)
    {
        var command = new BsonDocument
        {
            ["explain"] = new BsonDocument
            {
                ["find"] = collection.CollectionNamespace.CollectionName,
                ["filter"] = filter,
                ["sort"] = new BsonDocument { ["redeemedAt"] = -1, ["publicId"] = 1 },
            },
            ["verbosity"] = "queryPlanner",
        };
        var plan = await collection.Database.RunCommandAsync<BsonDocument>(command, cancellationToken: Ct);
        return plan["queryPlanner"]["winningPlan"].ToJson();
    }

    private static Uri Report(string query) => new(InsightsEndpoints.AdminRedemptionsPath + query, UriKind.Relative);

    private static Uri Export(string query) => new(InsightsEndpoints.ExportPath + query, UriKind.Relative);

    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(factory.Time.GetUtcNow(), BusinessTime.Zone).DateTime);

    private void MoveToBusinessTime(TimeOnly at) => factory.Time.SetUtcNow(BusinessTime.NextRun(factory.Time.GetUtcNow(), at));

    private async Task<HttpClient> AdminAsync()
    {
        var identity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        return factory.CreateClientAs(identity);
    }

    private async Task<RedemptionDocument> InsertAsync(
        string businessId, string promotionId, DateTime redeemedAt, string member = "Socio", RedemptionMethod method = RedemptionMethod.Qr)
    {
        var redemption = new RedemptionDocument
        {
            PublicId = Guid.NewGuid().ToString(),
            BusinessId = businessId,
            BusinessName = (await factory.BusinessCollection().Find(b => b.PublicId == businessId).SingleAsync(Ct)).Name,
            PromotionId = promotionId,
            PromotionTitle = "20% de descuento",
            MemberId = Guid.NewGuid().ToString(),
            MemberDisplayName = member,
            DeviceId = "d-1",
            Method = method,
            CredentialId = Guid.NewGuid().ToString("N"),
            RedeemedAt = StoredTime.Truncate(redeemedAt),
        };
        await factory.RedemptionRecords().InsertOneAsync(redemption, cancellationToken: Ct);
        return redemption;
    }
}
