using ClubLibertador.Api.Common;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Categories;

internal enum CategoryWriteResult
{
    Done,

    /// <summary>The category changed meanwhile (version) or no longer exists.</summary>
    Conflict,

    NameTaken,
}

internal interface ICategoriesRepository
{
    /// <summary>Every category by <c>sortOrder</c> then public id (at most <see cref="CategoriesRepository.MaxCategories"/>).</summary>
    Task<IReadOnlyList<CategoryDocument>> ListAsync(CancellationToken cancellationToken);

    Task<CategoryDocument?> FindAsync(string categoryId, CancellationToken cancellationToken);

    /// <summary>The category as of the caller's transaction snapshot.</summary>
    Task<CategoryDocument?> FindAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<CategoryWriteResult> InsertAsync(CategoryDocument category, CancellationToken cancellationToken);

    /// <summary>Renames and reorders the category if it is still at <paramref name="expectedVersion"/>, in the caller's transaction.</summary>
    Task<CategoryWriteResult> UpdateAsync(
        string categoryId, long expectedVersion, string name, int sortOrder, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Deletes the category if it is still at <paramref name="expectedVersion"/>, in the caller's transaction; <c>false</c> otherwise.</summary>
    Task<bool> DeleteAsync(string categoryId, long expectedVersion, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Whether a business (spec 13) is assigned to the category, as of the caller's transaction snapshot.</summary>
    Task<bool> IsInUseAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken);
}

internal sealed class CategoriesRepository(IMongoDatabase database) : ICategoriesRepository
{
    public const int MaxCategories = 200;

    private static readonly UpdateDefinitionBuilder<CategoryDocument> Update = Builders<CategoryDocument>.Update;

    private readonly IMongoCollection<CategoryDocument> _categories =
        database.GetCollection<CategoryDocument>(CatalogCollections.Categories);

    private readonly IMongoCollection<BusinessCategoryReference> _businesses =
        database.GetCollection<BusinessCategoryReference>(CatalogCollections.Businesses);

    public async Task<IReadOnlyList<CategoryDocument>> ListAsync(CancellationToken cancellationToken) =>
        await _categories.Find(FilterDefinition<CategoryDocument>.Empty)
            .SortBy(c => c.SortOrder).ThenBy(c => c.PublicId)
            .Limit(MaxCategories)
            .ToListAsync(cancellationToken);

    public async Task<CategoryDocument?> FindAsync(string categoryId, CancellationToken cancellationToken) =>
        await _categories.Find(c => c.PublicId == categoryId).FirstOrDefaultAsync(cancellationToken);

    public async Task<CategoryDocument?> FindAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _categories.Find(session, c => c.PublicId == categoryId).FirstOrDefaultAsync(cancellationToken);

    public async Task<CategoryWriteResult> InsertAsync(CategoryDocument category, CancellationToken cancellationToken)
    {
        try
        {
            await _categories.InsertOneAsync(category, cancellationToken: cancellationToken);
            return CategoryWriteResult.Done;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return CategoryWriteResult.NameTaken;
        }
    }

    public async Task<CategoryWriteResult> UpdateAsync(
        string categoryId, long expectedVersion, string name, int sortOrder, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _categories.UpdateOneAsync(
                session,
                c => c.PublicId == categoryId && c.Version == expectedVersion,
                Update.Set(c => c.Name, name)
                    .Set(c => c.NameKey, SearchKey.Normalize(name))
                    .Set(c => c.SortOrder, sortOrder)
                    .Set(c => c.UpdatedAt, now)
                    .Inc(c => c.Version, 1),
                cancellationToken: cancellationToken);
            return result.MatchedCount > 0 ? CategoryWriteResult.Done : CategoryWriteResult.Conflict;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return CategoryWriteResult.NameTaken;
        }
    }

    public async Task<bool> DeleteAsync(string categoryId, long expectedVersion, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var result = await _categories.DeleteOneAsync(
            session, c => c.PublicId == categoryId && c.Version == expectedVersion, cancellationToken: cancellationToken);
        return result.DeletedCount > 0;
    }

    public Task<bool> IsInUseAsync(string categoryId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _businesses.Find(session, b => b.CategoryId == categoryId).AnyAsync(cancellationToken);

    /// <summary>The only field of a business this feature reads.</summary>
    private sealed class BusinessCategoryReference
    {
        public ObjectId Id { get; set; }

        public string? CategoryId { get; set; }
    }
}
