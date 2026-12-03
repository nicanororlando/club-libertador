using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Categories;

internal static class CatalogCollections
{
    public const string Categories = "categories";

    /// <summary>Spec 13's collection; read here only to refuse deleting a category that a business uses.</summary>
    public const string Businesses = "businesses";
}

/// <summary>
/// A business category. Defaults come from <see cref="CategoryDefaults"/> (reference data, inserted only into an empty collection); admins
/// create, rename, reorder and delete them. <c>code</c> is the default's slug, or the public id for admin-created ones.
/// </summary>
internal sealed class CategoryDocument : IReferenceDocument
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 40;
    public const int MaxSortOrder = 999;

    public ObjectId Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string PublicId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>The name lowercased without accents (<see cref="SearchKey"/>); unique, so "Ferreterias" and "Ferreterías" collide.</summary>
    public string NameKey { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public bool Active { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    /// <summary>Incremented by renames and reorders (admin edits conflict instead of racing); business writes use <see cref="ICategoryLocks"/>.</summary>
    public long Version { get; set; }
}

/// <summary>The default categories (spec 12), in order; their public ids are derived from the code, so every instance agrees.</summary>
internal static class CategoryDefaults
{
    public static IReadOnlyList<(string Code, string Name)> All { get; } =
    [
        ("supermercados", "Supermercados"),
        ("restaurantes", "Restaurantes"),
        ("indumentaria", "Indumentaria"),
        ("salud", "Salud"),
        ("servicios", "Servicios"),
        ("ferreterias", "Ferreterías"),
        ("belleza", "Belleza"),
        ("tecnologia", "Tecnología"),
        ("educacion", "Educación"),
        ("entretenimiento", "Entretenimiento"),
    ];

    public static List<CategoryDocument> Documents(DateTime now) =>
        [.. All.Select((category, index) => new CategoryDocument
        {
            Code = category.Code,
            PublicId = DefaultId(category.Code),
            Name = category.Name,
            NameKey = SearchKey.Normalize(category.Name),
            SortOrder = (index + 1) * 10,
            CreatedAt = now,
            UpdatedAt = now,
        })];

    internal static string DefaultId(string code) =>
        new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"category:{code}")).AsSpan(0, 16)).ToString();
}

internal sealed class CategoriesIndexes : IIndexDefinitions
{
    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;

        await database.GetCollection<BsonDocument>(CatalogCollections.Categories).Indexes.CreateManyAsync(
            [
                Unique("publicId"),
                Unique("nameKey"),
                Unique("code"),
                new(keys.Ascending("sortOrder").Ascending("publicId"), new CreateIndexOptions { Name = "sortOrder_publicId" }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(CatalogCollections.Businesses).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(keys.Ascending("categoryId"), new CreateIndexOptions { Name = "categoryId" }),
            cancellationToken: cancellationToken);
    }

    private static CreateIndexModel<BsonDocument> Unique(string field) =>
        new(Builders<BsonDocument>.IndexKeys.Ascending(field), new CreateIndexOptions { Name = $"{field}_unique", Unique = true });
}

/// <summary>Inserts the defaults at startup, only while <c>categories</c> is empty (admins' changes are never overwritten).</summary>
internal sealed class CategoryDefaultsSeeder(
    IMongoDatabase database,
    ReferenceDataSeeder<CategoryDocument> seeder,
    TimeProvider timeProvider) : IStartupSeed
{
    private readonly IMongoCollection<CategoryDocument> _categories =
        database.GetCollection<CategoryDocument>(CatalogCollections.Categories);

    public Task SeedAsync(CancellationToken cancellationToken) => EnsureAsync(cancellationToken);

    /// <summary>How many defaults were written: all of them into an empty collection, otherwise none.</summary>
    public async Task<int> EnsureAsync(CancellationToken cancellationToken)
    {
        if (await _categories.Find(FilterDefinition<CategoryDocument>.Empty).AnyAsync(cancellationToken))
        {
            return 0;
        }

        var result = await seeder.SeedAsync(
            CatalogCollections.Categories, CategoryDefaults.Documents(timeProvider.GetUtcNow().UtcDateTime), cancellationToken);
        return result.Written;
    }
}
