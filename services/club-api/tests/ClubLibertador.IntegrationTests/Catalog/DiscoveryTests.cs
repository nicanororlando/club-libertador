using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Catalog.Features.Discovery;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Catalog;

public sealed class DiscoveryFactory : ApiFactory
{
    public DiscoveryFactory() => WithoutHostedService<OutboxBackgroundService>()
        .WithoutHostedService<BillingJobsHostedService>()
        .WithoutHostedService<PromotionJobsHostedService>();
}

/// <summary>The member feed and detail (spec 15). Each test tags its promotions with a unique word and searches for it, so tests don't see each other's data.</summary>
public sealed class DiscoveryTests(DiscoveryFactory factory) : IClassFixture<DiscoveryFactory>
{
    private static readonly Uri Feed = new(DiscoveryEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTime Now => factory.Time.GetUtcNow().UtcDateTime;

    [Fact]
    public async Task Feed_ReturnsOnlyVisiblePromotions_NewestFirst_Paged()
    {
        var tag = Tag();
        var oldest = await InsertAsync(tag, p => p.CreatedAt = Now.AddHours(-3));
        var middle = await InsertAsync(tag, p => p.CreatedAt = Now.AddHours(-2));
        var newest = await InsertAsync(tag, p => p.CreatedAt = Now.AddHours(-1));
        await InsertAsync(tag, p => p.ExpiresAt = Now);
        await InsertAsync(tag, p => p.Business.Suspended = true);
        await InsertAsync(tag, p => p.Business.OwnerBusinessPlanUntil = Now.AddSeconds(-1));
        await InsertAsync(tag, p => p.Business.OwnerBusinessPlanUntil = null);
        await InsertAsync(tag, p => p.Status = PromotionStatus.Deleted);
        await InsertAsync(tag, p => p.Status = PromotionStatus.Ended);
        var client = await MemberAsync(PlanCode.Customer);

        var first = await ApiJson.EnvelopeAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?q={tag}&limit=2", UriKind.Relative), Ct));
        var second = await ApiJson.EnvelopeAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?q={tag}&limit=2&offset=2", UriKind.Relative), Ct));

        Assert.Equal([newest.PublicId, middle.PublicId], first.Content.Select(p => p.Id));
        Assert.Equal([oldest.PublicId], second.Content.Select(p => p.Id));
        Assert.Equal((3L, 2), (first.Metadata.Pagination!.Total, first.Metadata.Pagination.Limit));
        Assert.Contains(first.Links, l => l.Rel == "next" && l.Href.Contains("offset=2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Feed_CardHasTheSummaryFields()
    {
        var tag = Tag();
        var promotion = await InsertAsync(tag, p => p.Description = new string('d', 300));
        var client = await MemberAsync(PlanCode.Premium);

        var card = Assert.Single(await ApiJson.ContentAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?q={tag}", UriKind.Relative), Ct)));

        Assert.Equal(
            new PromotionSummary(
                promotion.PublicId, promotion.Title, new string('d', 160), $"https://res.cloudinary.test/w_600/{promotion.Image!.StorageId}", promotion.BusinessId,
                promotion.Business.Name, promotion.Business.CategoryId, "Restaurantes", new DateTimeOffset(promotion.ExpiresAt, TimeSpan.Zero)),
            card);
    }

    [Fact]
    public async Task Feed_FiltersByCategory()
    {
        var tag = Tag();
        var category = Guid.NewGuid().ToString();
        var inCategory = await InsertAsync(tag, p => p.Business.CategoryId = category);
        await InsertAsync(tag);
        var client = await MemberAsync(PlanCode.Customer);

        var page = await ApiJson.EnvelopeAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?categoryId={category}", UriKind.Relative), Ct));

        Assert.Equal([inCategory.PublicId], page.Content.Select(p => p.Id));
        Assert.Equal(1, page.Metadata.Pagination!.Total);
    }

    [Theory]
    [InlineData("PANADERÍA  ñandú")]
    [InlineData(" panaderia nandu ")]
    [InlineData("medialunas")]
    public async Task Search_IgnoresAccentsCaseAndSpaces_OnTitleOrBusinessName(string q)
    {
        var tag = Tag();
        var promotion = await InsertAsync(tag, p =>
        {
            p.Title = $"Medialunas {tag}";
            p.Business.Name = $"Panadería Ñandú {tag}";
            p.SearchText = PromotionDocument.SearchTextOf(SearchKey.Normalize(p.Title), p.Business.Name);
        });
        var client = await MemberAsync(PlanCode.Customer);

        var page = await ApiJson.ContentAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?q={Uri.EscapeDataString(q)}&limit=50", UriKind.Relative), Ct));

        Assert.Contains(page, p => p.Id == promotion.PublicId);
    }

    [Theory]
    [InlineData(".*")]
    [InlineData("(a+)+$")]
    [InlineData("[")]
    public async Task Search_RegexInput_IsMatchedLiterally(string q)
    {
        await InsertAsync(Tag());
        var client = await MemberAsync(PlanCode.Customer);

        var page = await ApiJson.EnvelopeAsync<IReadOnlyList<PromotionSummary>>(await client.GetAsync(new Uri($"{Feed}?q={Uri.EscapeDataString(q)}", UriKind.Relative), Ct));

        Assert.Equal(0, page.Metadata.Pagination!.Total);
    }

    [Theory]
    [InlineData("limit=51", "limit")]
    [InlineData("limit=0", "limit")]
    [InlineData("offset=-1", "offset")]
    [InlineData("sort=title", "sort")]
    public async Task Feed_InvalidPaging_Returns400(string query, string field)
    {
        var client = await MemberAsync(PlanCode.Customer);

        var response = await client.GetAsync(new Uri($"{Feed}?{query}", UriKind.Relative), Ct);

        Assert.Equal(field, (await HttpAssert.ErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
    }

    [Fact]
    public async Task Feed_LongFilters_Return400()
    {
        var client = await MemberAsync(PlanCode.Customer);

        var response = await client.GetAsync(new Uri($"{Feed}?q={new string('a', 101)}&categoryId={new string('c', 65)}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct);
        Assert.Equal(["categoryId", "q"], body!.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Routes_Anonymous401_NotEntitled403_AdminAllowed()
    {
        var promotion = await InsertAsync(Tag());
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Feed, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var lapsed = await MemberAsync(null);
        await HttpAssert.ErrorAsync(await lapsed.GetAsync(Feed, Ct), HttpStatusCode.Forbidden, AccessCodes.SubscriptionRequired);
        await HttpAssert.ErrorAsync(await lapsed.GetAsync(Detail(promotion.PublicId), Ct), HttpStatusCode.Forbidden, AccessCodes.SubscriptionRequired);

        var admin = TestIdentity.NewMember();
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClientAs(admin).GetAsync(Feed, Ct)).StatusCode);
    }

    [Fact]
    public async Task Detail_ReturnsTheBusinessContact_AndCountsEveryView()
    {
        var promotion = await InsertAsync(Tag(), p => p.ViewCount = 4);
        var client = await MemberAsync(PlanCode.Customer);

        var first = await ApiJson.ContentAsync<PromotionDetail>(await client.GetAsync(Detail(promotion.PublicId), Ct));
        var second = await client.GetAsync(Detail(promotion.PublicId), Ct);

        Assert.Equal(
            (promotion.Description, $"https://res.cloudinary.test/w_1200/{promotion.Image!.StorageId}", "Av. San Martín 123", "+54 343 491-1234", "9 a 13", 5L),
            (first.Description, first.ImageUrl, first.BusinessAddress, first.BusinessPhone, first.BusinessHours["SATURDAY"], first.ViewCount));
        Assert.Equal(6, (await ApiJson.ContentAsync<PromotionDetail>(second)).ViewCount);
        Assert.Equal("no-store", second.Headers.CacheControl?.ToString());
        Assert.Equal(6, (await factory.FindPromotionAsync(promotion.PublicId)).ViewCount);
    }

    [Fact]
    public async Task Detail_HiddenOrUnknown_Returns404()
    {
        var tag = Tag();
        var expired = await InsertAsync(tag, p => p.ExpiresAt = Now.AddSeconds(-1));
        var suspended = await InsertAsync(tag, p => p.Business.Suspended = true);
        var lapsed = await InsertAsync(tag, p => p.Business.OwnerBusinessPlanUntil = Now);
        var deleted = await InsertAsync(tag, p => p.Status = PromotionStatus.Deleted);
        var client = await MemberAsync(PlanCode.Customer);

        foreach (var id in new[] { expired.PublicId, suspended.PublicId, lapsed.PublicId, deleted.PublicId, Guid.NewGuid().ToString() })
        {
            await HttpAssert.ErrorAsync(await client.GetAsync(Detail(id), Ct), HttpStatusCode.NotFound, PromotionErrorCodes.NotFound);
        }

        Assert.Equal(0, (await factory.FindPromotionAsync(expired.PublicId)).ViewCount);
    }

    [Theory]
    [InlineData(false, null, PromotionsIndexes.Feed)]
    [InlineData(true, null, PromotionsIndexes.CategoryFeed)]
    [InlineData(false, "panaderia", PromotionsIndexes.Feed)]
    public async Task FeedQuery_UsesItsIndex_WithoutCollectionScanOrSort(bool byCategory, string? search, string index)
    {
        await InsertAsync(Tag());
        var filter = PromotionsRepository.VisibleFilter(new FeedFilter(Now, byCategory ? PromotionsData.Restaurantes : null, search));
        var serializer = BsonSerializer.LookupSerializer<PromotionDocument>();
        var args = new RenderArgs<PromotionDocument>(serializer, BsonSerializer.SerializerRegistry);
        var command = new BsonDocument
        {
            ["explain"] = new BsonDocument
            {
                ["find"] = "promotions",
                ["filter"] = filter.Render(args),
                ["sort"] = PromotionsRepository.FeedSort.Render(args),
                ["limit"] = 20,
            },
            ["verbosity"] = "queryPlanner",
        };

        var explain = await factory.Database.RunCommandAsync<BsonDocument>(command, cancellationToken: Ct);

        var stages = Stages(explain["queryPlanner"]["winningPlan"].AsBsonDocument).ToList();
        Assert.Contains(stages, s => s.Stage == "IXSCAN" && s.Index == index);
        Assert.DoesNotContain(stages, s => s.Stage is "COLLSCAN" or "SORT");
    }

    private static IEnumerable<(string Stage, string? Index)> Stages(BsonDocument plan)
    {
        if (plan.TryGetValue("stage", out var stage))
        {
            yield return (stage.AsString, plan.TryGetValue("indexName", out var name) ? name.AsString : null);
        }

        foreach (var element in plan.Elements)
        {
            var children = element.Value switch
            {
                BsonDocument document => [document],
                BsonArray array => array.OfType<BsonDocument>(),
                _ => Enumerable.Empty<BsonDocument>(),
            };
            foreach (var child in children.SelectMany(Stages))
            {
                yield return child;
            }
        }
    }

    private static string Tag() => $"zq{Guid.NewGuid():N}"[..12];

    private static Uri Detail(string promotionId) => new($"{DiscoveryEndpoints.Path}/{promotionId}", UriKind.Relative);

    private async Task<HttpClient> MemberAsync(PlanCode? plan) => (await factory.OwnerAsync(plan)).Client;

    private async Task<PromotionDocument> InsertAsync(string tag, Action<PromotionDocument>? configure = null)
    {
        var id = Guid.NewGuid().ToString();
        var promotion = new PromotionDocument
        {
            PublicId = id,
            BusinessId = Guid.NewGuid().ToString(),
            OwnerMemberId = Guid.NewGuid().ToString(),
            Title = $"Promo {tag}",
            TitleKey = $"promo {tag}",
            Description = "Mostrá tu credencial.",
            Image = new PromotionImage { StorageId = $"clublibertador/test/promotions/{id}-1", Width = 1600, Height = 900 },
            ExpiresAt = Now.AddDays(10),
            Status = PromotionStatus.Active,
            Business = new PromotionBusiness
            {
                Name = "Panadería San Martín",
                CategoryId = PromotionsData.Restaurantes,
                CategoryName = "Restaurantes",
                Address = "Av. San Martín 123",
                Phone = "+54 343 491-1234",
                Hours = new Dictionary<string, string> { ["SATURDAY"] = "9 a 13" },
                OwnerBusinessPlanUntil = DateTime.MaxValue,
            },
            SearchText = $"promo {tag} panaderia san martin",
            CreatedAt = Now.AddMinutes(-5),
            UpdatedAt = Now,
        };
        configure?.Invoke(promotion);
        await factory.Promotions().InsertOneAsync(promotion, cancellationToken: Ct);
        return promotion;
    }
}
