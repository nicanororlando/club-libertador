using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Catalog.Features.Admin;
using ClubLibertador.Api.Modules.Catalog.Features.Discovery;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.RedemptionData;

namespace ClubLibertador.IntegrationTests.Redemption;

public sealed class RedemptionLimitsFactory : ApiFactory
{
    public RedemptionLimitsFactory() => WithSetting("RateLimiting:Policies:sensitive:PermitLimit", "1000")
        .WithSetting($"RateLimiting:Policies:{RateLimitPolicies.DevicePairingCodes}:PermitLimit", "1000")
        .WithoutHostedService<OutboxBackgroundService>();
}

/// <summary>Spec 21: an optional per-promotion limit, set by the owner or an admin, enforced at the counter with a unique claim.</summary>
public sealed class RedemptionLimitsTests(RedemptionLimitsFactory factory) : IClassFixture<RedemptionLimitsFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Promotion_LimitIsSetOnCreate_KeptWhenAnEditOmitsIt_AndShownToMembers()
    {
        var shop = await factory.ShopAsync(limit: "ONCE_PER_DAY");
        var (member, _) = await factory.MemberAsync();

        var edited = await shop.Client.PutAsJsonAsync(
            PromotionsData.Promotion, new { title = "Nuevo título", description = "x", expiresAt = factory.Time.GetUtcNow().AddDays(10) }, Ct);
        var detail = await member.GetAsync(new Uri($"/api/v1/promotions/{shop.PromotionId}", UriKind.Relative), Ct);
        var cleared = await shop.Client.PutAsJsonAsync(
            PromotionsData.Promotion, new { title = "Nuevo título", description = "x", expiresAt = factory.Time.GetUtcNow().AddDays(10), redemptionLimit = "NONE" }, Ct);

        Assert.Equal(RedemptionLimit.OncePerDay, (await ApiJson.ContentAsync<OwnPromotionResponse>(edited)).RedemptionLimit);
        Assert.Equal(RedemptionLimit.OncePerDay, (await ApiJson.ContentAsync<PromotionDetail>(detail)).RedemptionLimit);
        Assert.Equal(RedemptionLimit.None, (await ApiJson.ContentAsync<OwnPromotionResponse>(cleared)).RedemptionLimit);
        var stored = await factory.Database.GetCollection<BsonDocument>("promotions").Find(new BsonDocument("publicId", shop.PromotionId)).SingleAsync(Ct);
        Assert.Equal("NONE", stored["redemptionLimit"].AsString);
    }

    [Fact]
    public async Task Promotion_DefaultsToNone_AndAnUnknownLimitIs400()
    {
        var shop = await factory.ShopAsync();
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();

        var invalid = await owner.PostAsJsonAsync(
            PromotionsData.Promotion,
            new { title = "Promo", description = "x", expiresAt = factory.Time.GetUtcNow().AddDays(5), redemptionLimit = "WEEKLY" },
            Ct);

        var own = await ApiJson.ContentAsync<OwnPromotionResponse>(await shop.Client.GetAsync(PromotionsData.Promotion, Ct));
        Assert.Equal(RedemptionLimit.None, own.RedemptionLimit);
        Assert.Equal("redemptionLimit", (await HttpAssert.ErrorAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task AdminPromotion_CreateAndUpdate_SetTheLimit()
    {
        var (_, _, business) = await factory.OwnerWithBusinessAsync();
        var identity = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, identity);
        var admin = factory.CreateClientAs(identity);

        var created = await admin.PostAsJsonAsync(
            new Uri(AdminCatalogEndpoints.PromotionsPath, UriKind.Relative),
            new { businessId = business.Id, title = "Promo", description = "x", expiresAt = factory.Time.GetUtcNow().AddDays(5), redemptionLimit = "ONCE_PER_PROMOTION" },
            Ct);
        var promotion = await ApiJson.ContentAsync<AdminPromotionResponse>(created);
        var updated = await admin.PutAsJsonAsync(
            new Uri($"{AdminCatalogEndpoints.PromotionsPath}/{promotion.Id}", UriKind.Relative),
            new { title = "Promo", description = "x", expiresAt = factory.Time.GetUtcNow().AddDays(5), redemptionLimit = "ONCE_PER_DAY" },
            Ct);

        Assert.Equal(RedemptionLimit.OncePerPromotion, promotion.RedemptionLimit);
        Assert.Equal(RedemptionLimit.OncePerDay, (await ApiJson.ContentAsync<AdminPromotionResponse>(updated)).RedemptionLimit);
    }

    [Fact]
    public async Task OncePerDay_SecondRedemptionTheSameDayIs422_TheNextBusinessDayIsGreen()
    {
        var shop = await factory.ShopAsync(limit: "ONCE_PER_DAY");
        var device = await factory.PairAsync(shop.Client);
        var (member, memberDocument) = await factory.MemberAsync();
        MoveToBusinessTime(new TimeOnly(23, 50));

        var first = await device.RedeemAsync(await CredentialAsync(member));
        var second = await CredentialAsync(member);
        var limited = await device.RedeemAsync(second);
        var retried = await device.RedeemAsync(second);
        factory.Time.Advance(TimeSpan.FromMinutes(15));
        var nextDay = await device.RedeemAsync(await CredentialAsync(member));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var error = (await HttpAssert.ErrorAsync(limited, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.LimitReached)).Errors[0];
        Assert.Equal("ONCE_PER_DAY", ((JsonElement)error.Detail!["limit"]).GetString());
        await HttpAssert.ErrorAsync(retried, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialUsed);
        Assert.Equal(HttpStatusCode.Created, nextDay.StatusCode);
        var claims = await factory.Database.GetCollection<BsonDocument>(RedemptionCollections.Claims)
            .Find(new BsonDocument("promotionId", shop.PromotionId)).ToListAsync(Ct);
        Assert.Equal(2, claims.Count);
        Assert.All(claims, c => Assert.DoesNotContain(memberDocument.PublicId, c.ToJson(), StringComparison.Ordinal));
        Assert.Equal(2, await factory.RedemptionRecords().CountDocumentsAsync(r => r.PromotionId == shop.PromotionId, cancellationToken: Ct));
    }

    [Fact]
    public async Task OncePerPromotion_TwoDevicesAtTheSameMoment_ExactlyOneIsGreen()
    {
        var shop = await factory.ShopAsync(limit: "ONCE_PER_PROMOTION");
        var devices = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => factory.PairAsync(shop.Client, $"Caja {i}")));
        var (member, _) = await factory.MemberAsync();
        var credentials = new List<CredentialResponse>();
        for (var i = 0; i < devices.Length; i++)
        {
            credentials.Add(await CredentialAsync(member));
        }

        var responses = await Task.WhenAll(devices.Select((d, i) => d.RedeemAsync(credentials[i])));
        factory.Time.Advance(TimeSpan.FromDays(1));
        var tomorrow = await devices[0].RedeemAsync(await CredentialAsync(member));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var red in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await HttpAssert.ErrorAsync(red, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.LimitReached);
        }

        await HttpAssert.ErrorAsync(tomorrow, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.LimitReached);
        Assert.Equal(1, await factory.RedemptionRecords().CountDocumentsAsync(r => r.PromotionId == shop.PromotionId, cancellationToken: Ct));
    }

    [Fact]
    public async Task None_RedeemsAsOftenAsTheMemberComes()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var (member, _) = await factory.MemberAsync();

        Assert.Equal(HttpStatusCode.Created, (await device.RedeemAsync(await CredentialAsync(member))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await device.RedeemAsync(await CredentialAsync(member))).StatusCode);
        Assert.False(await factory.Database.GetCollection<BsonDocument>(RedemptionCollections.Claims)
            .Find(new BsonDocument("promotionId", shop.PromotionId)).AnyAsync(Ct));
    }

    [Fact]
    public async Task Migration_SetsNoneWhereTheLimitIsMissing_AndReadsTolerateIt()
    {
        var shop = await factory.ShopAsync(limit: "ONCE_PER_DAY");
        var legacy = await factory.ShopAsync();
        var promotions = factory.Database.GetCollection<BsonDocument>("promotions");
        await promotions.UpdateOneAsync(new BsonDocument("publicId", legacy.PromotionId), new BsonDocument("$unset", new BsonDocument("redemptionLimit", "")), cancellationToken: Ct);
        var before = await factory.Get<IBusinessDirectory>().GetVisiblePromotionAsync(legacy.Business.Id, Ct);

        await new RedemptionLimitMigration().UpAsync(factory.Database, Ct);

        Assert.Equal(RedemptionLimit.None, before?.RedemptionLimit);
        var after = await promotions.Find(new BsonDocument("publicId", legacy.PromotionId)).SingleAsync(Ct);
        var untouched = await promotions.Find(new BsonDocument("publicId", shop.PromotionId)).SingleAsync(Ct);
        Assert.Equal(("NONE", "ONCE_PER_DAY"), (after["redemptionLimit"].AsString, untouched["redemptionLimit"].AsString));
    }

    /// <summary>Advances the clock to the next <paramref name="at"/> in Buenos Aires.</summary>
    private void MoveToBusinessTime(TimeOnly at) => factory.Time.SetUtcNow(BusinessTime.NextRun(factory.Time.GetUtcNow(), at));
}
