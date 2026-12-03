using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary>
/// The capacity profile's catalog (spec 23): one visible business for each of the first <see cref="CapacityOptions.Businesses"/> capacity
/// members (BUSINESS plan, categories in turn), and an active promotion (no image, expiring in 60 days) for the first
/// <see cref="CapacityOptions.Promotions"/> of them. Inserted in bulk with the same denormalized business data the services write; only the
/// missing ones are created.
/// </summary>
internal sealed class CatalogCapacitySeedContributor(IMongoDatabase database, IOptions<CapacityOptions> options) : ISeedContributor
{
    private readonly IMongoCollection<BusinessDocument> _businesses = database.GetCollection<BusinessDocument>(CatalogCollections.Businesses);

    private readonly IMongoCollection<PromotionDocument> _promotions =
        database.GetCollection<PromotionDocument>(PromotionCollections.Promotions);

    public string Name => "capacity-catalog";

    public string Profile => SeedProfiles.Capacity;

    public int Order => SeedOrder.Businesses;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var volumes = options.Value;
        var now = context.Now.UtcDateTime;
        var businesses = Enumerable.Range(0, volumes.Businesses).Select(i => Business(i, now)).ToList();
        var created = await SeedBulk.InsertMissingAsync(_businesses, businesses, cancellationToken);
        created += await SeedBulk.InsertMissingAsync(
            _promotions, businesses.Take(volumes.Promotions).Select((business, i) => Promotion(i, business, now)), cancellationToken);
        return created;
    }

    private static BusinessDocument Business(int index, DateTime now)
    {
        var name = CapacityOptions.BusinessName(index);
        return new BusinessDocument
        {
            PublicId = CapacityOptions.BusinessId(index),
            OwnerMemberId = CapacityOptions.MemberId(index),
            Name = name,
            NameKey = SearchKey.Normalize(name),
            CategoryId = CategoryDefaults.DefaultId(CategoryDefaults.All[index % CategoryDefaults.All.Count].Code),
            Address = $"Calle de prueba {index + 1}, Libertador San Martín",
            Phone = "+54 343 491-0000",
            Hours = new(StringComparer.Ordinal) { ["MONDAY"] = "8 a 20" },
            Status = BusinessStatus.Active,
            OwnerBusinessPlanUntil = DateTime.MaxValue,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static PromotionDocument Promotion(int index, BusinessDocument business, DateTime now)
    {
        var title = CapacityOptions.PromotionTitle(index);
        var titleKey = SearchKey.Normalize(title);
        var category = CategoryDefaults.All.Single(c => CategoryDefaults.DefaultId(c.Code) == business.CategoryId).Name;
        return new PromotionDocument
        {
            PublicId = CapacityOptions.PromotionId(index),
            BusinessId = business.PublicId,
            OwnerMemberId = business.OwnerMemberId,
            Title = title,
            TitleKey = titleKey,
            Description = "Promoción de prueba de capacidad: mostrá tu credencial en el comercio.",
            ExpiresAt = now.AddDays(60),
            Status = PromotionStatus.Active,
            Business = PromotionBusiness.From(business, category),
            SearchText = PromotionDocument.SearchTextOf(titleKey, business.Name),
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
