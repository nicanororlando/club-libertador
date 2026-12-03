using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>Business owners, businesses and promotions for catalog tests.</summary>
internal static class PromotionsData
{
    public static readonly Uri Businesses = new(BusinessesEndpoints.Path, UriKind.Relative);
    public static readonly Uri Promotion = new(PromotionsEndpoints.Path, UriKind.Relative);
    public static readonly string Restaurantes = CategoryDefaults.DefaultId("restaurantes");

    public static IMongoCollection<PromotionDocument> Promotions(this ApiFactory factory) =>
        factory.Database.GetCollection<PromotionDocument>("promotions");

    public static IMongoCollection<BusinessDocument> BusinessCollection(this ApiFactory factory) =>
        factory.Database.GetCollection<BusinessDocument>("businesses");

    /// <summary>A member with an active <paramref name="plan"/> subscription (or none).</summary>
    public static async Task<(HttpClient Client, MemberDocument Member)> OwnerAsync(this ApiFactory factory, PlanCode? plan = PlanCode.Business)
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(
            m => m.Subscription = plan is { } code ? new SubscriptionState { Status = SubscriptionStatus.Active, Plan = code } : null, identity);
        return (factory.CreateClientAs(identity), member);
    }

    /// <summary>An owner with a business (BUSINESS plan); returns the business.</summary>
    public static async Task<(HttpClient Client, MemberDocument Member, BusinessResponse Business)> OwnerWithBusinessAsync(
        this ApiFactory factory, string name = "Panadería San Martín", string? categoryId = null)
    {
        var (client, member) = await factory.OwnerAsync();
        var response = await client.PostAsJsonAsync(Businesses, BusinessRequest(name, categoryId), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (client, member, await ApiJson.ContentAsync<BusinessResponse>(response));
    }

    public static object BusinessRequest(string name, string? categoryId = null) => new
    {
        name,
        categoryId = categoryId ?? Restaurantes,
        address = "Av. San Martín 123, Libertador San Martín",
        phone = "+54 343 491-1234",
        hours = new Dictionary<string, string> { ["MONDAY"] = "8 a 13 y 16 a 20" },
    };

    public static object PromotionRequest(ApiFactory factory, string title = "20% de descuento", int days = 30) => new
    {
        title,
        description = "Mostrá tu credencial y llevate un 20% de descuento.",
        expiresAt = factory.Time.GetUtcNow().AddDays(days),
    };

    public static async Task<OwnPromotionResponse> PublishAsync(this ApiFactory factory, HttpClient client, string title = "20% de descuento", int days = 30)
    {
        var response = await client.PostAsJsonAsync(Promotion, PromotionRequest(factory, title, days), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<OwnPromotionResponse>(response);
    }

    public static Task<PromotionDocument> FindPromotionAsync(this ApiFactory factory, string promotionId) =>
        factory.Promotions().Find(p => p.PublicId == promotionId).SingleAsync(TestContext.Current.CancellationToken);

    public static Task SuspendAsync(this ApiFactory factory, string businessId) =>
        factory.BusinessCollection().UpdateOneAsync(
            b => b.PublicId == businessId,
            Builders<BusinessDocument>.Update.Set(b => b.Status, BusinessStatus.Suspended),
            cancellationToken: TestContext.Current.CancellationToken);
}
