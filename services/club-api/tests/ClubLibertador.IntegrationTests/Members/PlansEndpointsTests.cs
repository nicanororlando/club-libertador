using System.Net;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Members.Features.Plans;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class PlansEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Plans = new("/api/v1/plans", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_Anonymous_ReturnsTheThreePlansOfDec001InOrderWithPublicCaching()
    {
        var response = await factory.CreateClient().GetAsync(Plans, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public, max-age=300", response.Headers.CacheControl?.ToString());
        var envelope = await ApiJson.EnvelopeAsync<List<PlanResponse>>(response);
        Assert.Equal(3, envelope.Metadata.ContentItemCount);
        var plans = envelope.Content;
        Assert.Equal(
            new PlanResponse(PlanCode.Customer, "Customer", 5900, "ARS", 1,
                ["Accedé a todas las promociones", "Canjeá con tu credencial digital en comercios locales"], false),
            plans[0],
            new PlanComparer());
        Assert.Equal(
            new PlanResponse(PlanCode.Business, "Business", 9900, "ARS", 2,
                ["Publicá una promoción activa para tu comercio", "Gestioná el perfil de tu comercio", "Mirá visitas y canjes de tu promoción"], true),
            plans[1],
            new PlanComparer());
        Assert.Equal(
            new PlanResponse(PlanCode.Premium, "Premium", 13000, "ARS", 2,
                ["Todo lo de Customer y Business: tu comercio con una promoción activa y acceso a todas las promociones como socio"], false),
            plans[2],
            new PlanComparer());
    }

    [Fact]
    public async Task List_SerializesCodesInUpperSnakeCase()
    {
        var json = await factory.CreateClient().GetStringAsync(Plans, Ct);

        Assert.Contains("\"code\":\"CUSTOMER\"", json, StringComparison.Ordinal);
        Assert.Contains("\"priceArs\":9900", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_InactivePlan_IsLeftOut()
    {
        var plans = factory.Database.GetCollection<BsonDocument>("plans");
        await plans.UpdateOneAsync(new BsonDocument("code", "PREMIUM"), new BsonDocument("$set", new BsonDocument("active", false)), cancellationToken: Ct);
        try
        {
            var listed = await ApiJson.ContentAsync<List<PlanResponse>>(await factory.CreateClient().GetAsync(Plans, Ct));

            Assert.Equal([PlanCode.Customer, PlanCode.Business], listed.Select(p => p.Code));
        }
        finally
        {
            await plans.UpdateOneAsync(new BsonDocument("code", "PREMIUM"), new BsonDocument("$set", new BsonDocument("active", true)), cancellationToken: Ct);
        }
    }

    [Fact]
    public async Task Catalog_ReturnsThePlanTermsForBilling()
    {
        var catalog = factory.Get<IPlanCatalog>();

        Assert.Equal(new PlanInfo(PlanCode.Business, "Business", 9900, 2, true), await catalog.GetAsync(PlanCode.Business, Ct));
        Assert.Equal(1, (await catalog.GetAsync(PlanCode.Customer, Ct))!.FreeMonths);
    }

    [Fact]
    public async Task Indexes_ExistOnPlans()
    {
        var indexes = await (await factory.Database.GetCollection<BsonDocument>("plans").Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Contains(indexes, i => i["name"] == "code_unique" && i["unique"].AsBoolean);
        Assert.Contains(indexes, i => i["name"] == "active_sortOrder" && i["key"] == new BsonDocument { ["active"] = 1, ["sortOrder"] = 1 });
    }

    private sealed class PlanComparer : IEqualityComparer<PlanResponse>
    {
        public bool Equals(PlanResponse? x, PlanResponse? y) =>
            x is not null && y is not null
            && x with { Features = [] } == y with { Features = [] }
            && x.Features.SequenceEqual(y.Features, StringComparer.Ordinal);

        public int GetHashCode(PlanResponse obj) => obj.Code.GetHashCode();
    }
}

public sealed class PlansConfigurationFactory : ApiFactory
{
    public PlansConfigurationFactory() => WithSetting("Plans:0:PriceArs", "6500")
        .WithSetting("RateLimiting:Policies:default:PermitLimit", "2");
}

public sealed class PlansConfigurationTests(PlansConfigurationFactory factory) : IClassFixture<PlansConfigurationFactory>
{
    private static readonly Uri Plans = new("/api/v1/plans", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConfiguredPrice_IsSeededAndServed_AndTheRouteIsRateLimited()
    {
        var client = factory.CreateClient();

        var plans = await ApiJson.ContentAsync<List<PlanResponse>>(await client.GetAsync(Plans, Ct));
        await client.GetAsync(Plans, Ct);
        var limited = await client.GetAsync(Plans, Ct);

        Assert.Equal(6500, plans.Single(p => p.Code == PlanCode.Customer).PriceArs);
        Assert.Equal(9900, plans.Single(p => p.Code == PlanCode.Business).PriceArs);
        await HttpAssert.ErrorAsync(limited, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }
}
