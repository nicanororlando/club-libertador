using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;

namespace ClubLibertador.Api.Modules.Catalog.Features.Businesses;

/// <summary>Catalog's public read side of businesses (spec 13) and their visible promotion (spec 14), for redemption (spec 18).</summary>
internal sealed class BusinessDirectory(IBusinessesRepository businesses, IPromotionsRepository promotions, TimeProvider timeProvider)
    : IBusinessDirectory
{
    public async Task<BusinessSummary?> GetVisibleAsync(string businessId, CancellationToken cancellationToken)
    {
        var business = await businesses.FindAsync(businessId, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return business is not null && business.IsVisible(now) ? ToSummary(business, now) : null;
    }

    public async Task<BusinessSummary?> GetByOwnerAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await businesses.FindByOwnerAsync(memberId, cancellationToken);
        return business is null ? null : ToSummary(business, timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<VisiblePromotion?> GetVisiblePromotionAsync(string businessId, CancellationToken cancellationToken)
    {
        var promotion = await promotions.FindVisibleByBusinessAsync(businessId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        return promotion is null
            ? null
            : new VisiblePromotion(promotion.PublicId, promotion.Title, PromotionsService.Utc(promotion.ExpiresAt), promotion.RedemptionLimit);
    }

    public async Task<BusinessPromotionSummary?> GetCurrentPromotionAsync(string businessId, CancellationToken cancellationToken)
    {
        var promotion = await promotions.FindLatestAsync(businessId, cancellationToken);
        return promotion is null
            ? null
            : new BusinessPromotionSummary(
                promotion.PublicId,
                promotion.Title,
                promotion.ViewCount,
                UpperSnakeNames.Of(promotion.EffectiveStatus(timeProvider.GetUtcNow().UtcDateTime)));
    }

    private static BusinessSummary ToSummary(BusinessDocument business, DateTime now) =>
        new(business.PublicId, business.OwnerMemberId, business.Name, business.IsVisible(now));
}

/// <summary>Copies the owner's business plan end onto their business and its promotions, in one transaction; idempotent.</summary>
internal sealed class BusinessEntitlementChangedHandler(
    IBusinessesRepository businesses, IPromotionsRepository promotions, IMongoUnitOfWork unitOfWork, TimeProvider timeProvider)
    : IEventHandler<BusinessEntitlementChanged>
{
    public Task HandleAsync(BusinessEntitlementChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return unitOfWork.RunAsync(
            async session =>
            {
                await businesses.SetOwnerBusinessPlanUntilAsync(
                    domainEvent.MemberId, domainEvent.BusinessPlanUntil, timeProvider.GetUtcNow().UtcDateTime, session, cancellationToken);
                await promotions.SetOwnerBusinessPlanUntilAsync(domainEvent.MemberId, domainEvent.BusinessPlanUntil, session, cancellationToken);
            },
            cancellationToken);
    }
}

/// <summary>The catalog section of the personal-data export (spec 10): the member's business and its promotions.</summary>
public sealed record CatalogDataExport(BusinessResponse Business, IReadOnlyList<OwnPromotionResponse> Promotions);

/// <summary>
/// Catalog's personal data (spec 10/13/14): exports the owner's business and promotions; erasing deletes the promotions' images, the
/// promotions and the business.
/// </summary>
internal sealed class CatalogPersonalDataSource(
    IBusinessesRepository businesses,
    ICategoriesRepository categories,
    IPromotionsRepository promotions,
    PromotionsService promotionsService,
    IImageStorage storage,
    TimeProvider timeProvider) : IPersonalDataSource
{
    public string Name => "catalog";

    public async Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await businesses.FindByOwnerAsync(memberId, cancellationToken);
        if (business is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var category = await categories.FindAsync(business.CategoryId, cancellationToken);
        var owned = await promotions.ListByOwnerAsync(memberId, cancellationToken);
        return new CatalogDataExport(
            BusinessesService.ToResponse(business, category?.Name ?? string.Empty, now),
            [.. owned.Select(promotion => promotionsService.ToResponse(promotion, now))]);
    }

    public async Task EraseAsync(string memberId, CancellationToken cancellationToken)
    {
        foreach (var promotion in await promotions.ListByOwnerAsync(memberId, cancellationToken))
        {
            if (promotion.Image is { } image)
            {
                await storage.DeleteAsync(image.StorageId, cancellationToken);
            }
        }

        await promotions.DeleteByOwnerAsync(memberId, cancellationToken);
        await businesses.DeleteByOwnerAsync(memberId, cancellationToken);
    }
}

/// <summary>
/// Seed (spec 13): <see cref="SyntheticCount"/> businesses across the default categories, owned by seeded members that hold a business
/// plan, plus one for each demo account with one (comercio, premium). Creates only owners' missing businesses and publishes
/// <c>business:{demo key}</c> (spec 14's promotions contributor finds every seeded owner's business).
/// </summary>
internal sealed class BusinessesSeedContributor(
    BusinessesService service, IBusinessesRepository businesses, IEntitlements entitlements) : ISeedContributor
{
    public const int SyntheticCount = 8;
    public const int MaxSyntheticMembers = 30;

    private static readonly (string Name, string Category)[] Synthetic =
    [
        ("Panadería San Martín", "restaurantes"),
        ("Almacén El Molino", "supermercados"),
        ("Ferretería Los Andes", "ferreterias"),
        ("Farmacia Central", "salud"),
        ("Tienda Aurora", "indumentaria"),
        ("Estética Lavanda", "belleza"),
        ("Café del Parque", "restaurantes"),
        ("Librería Horizonte", "educacion"),
    ];

    private static readonly (DemoAccount Account, string Name, string Category)[] Demo =
    [
        (DemoAccounts.Comercio, "Panadería La Esquina", "restaurantes"),
        (DemoAccounts.Premium, "Bicicletería Ruta 131", "servicios"),
    ];

    public string Name => "businesses";

    public int Order => SeedOrder.Businesses;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var created = 0;
        for (var i = 0; i < Demo.Length; i++)
        {
            var (account, name, category) = Demo[i];
            if (context.GetId(DemoAccounts.MemberKey(account)) is not { } owner)
            {
                continue;
            }

            var (id, isNew) = await EnsureAsync(context, owner, name, category, SyntheticCount + i, cancellationToken);
            context.Publish($"business:{account.Key}", id);
            created += isNew ? 1 : 0;
        }

        var index = 0;
        foreach (var owner in await SyntheticOwnersAsync(context, cancellationToken))
        {
            var (name, category) = Synthetic[index];
            created += (await EnsureAsync(context, owner, name, category, index, cancellationToken)).Created ? 1 : 0;
            index++;
        }

        return created;
    }

    /// <summary>The first <see cref="SyntheticCount"/> seeded members (<c>seed|1</c>, <c>seed|2</c>…) holding a business plan now.</summary>
    private async Task<List<string>> SyntheticOwnersAsync(SeedContext context, CancellationToken cancellationToken)
    {
        var owners = new List<string>(SyntheticCount);
        for (var n = 1; n <= MaxSyntheticMembers && owners.Count < SyntheticCount; n++)
        {
            if (context.GetId($"member:seed|{n}") is { } memberId
                && await entitlements.GetAsync(memberId, cancellationToken) is { BusinessPlanUntil: { } until }
                && until > context.Now.UtcDateTime)
            {
                owners.Add(memberId);
            }
        }

        return owners;
    }

    private async Task<(string Id, bool Created)> EnsureAsync(
        SeedContext context, string ownerId, string name, string category, int n, CancellationToken cancellationToken)
    {
        if (await businesses.FindByOwnerAsync(ownerId, cancellationToken) is { } existing)
        {
            return (existing.PublicId, false);
        }

        var categoryId = context.GetId($"category:{category}") ?? CategoryDefaults.DefaultId(category);
        var business = await service.RegisterAsync(ownerId, new BusinessRequest(
            name,
            categoryId,
            $"Av. San Martín {100 + (n * 37)}, Libertador San Martín",
            $"+54 343 491-{1000 + (n * 113)}",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["MONDAY"] = "8 a 13 y 16 a 20",
                ["TUESDAY"] = "8 a 13 y 16 a 20",
                ["WEDNESDAY"] = "8 a 13 y 16 a 20",
                ["THURSDAY"] = "8 a 13 y 16 a 20",
                ["FRIDAY"] = "8 a 13 y 16 a 20",
                ["SATURDAY"] = "9 a 13",
            }), cancellationToken);
        return (business.Id, true);
    }
}
