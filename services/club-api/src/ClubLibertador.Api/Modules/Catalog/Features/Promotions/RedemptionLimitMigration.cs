using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary>Sets <c>redemptionLimit: NONE</c> (spec 21) where it is missing, in batches; expand-only, reads treat a missing value as NONE.</summary>
internal sealed class RedemptionLimitMigration : IMigration
{
    public const int BatchSize = 500;

    public string Id => "catalog-001-redemption-limit";

    public async Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var promotions = database.GetCollection<BsonDocument>(PromotionCollections.Promotions);
        var missing = Builders<BsonDocument>.Filter.Exists("redemptionLimit", exists: false);

        while (true)
        {
            var ids = await promotions.Find(missing)
                .Sort(Builders<BsonDocument>.Sort.Ascending("_id"))
                .Limit(BatchSize)
                .Project(Builders<BsonDocument>.Projection.Include("_id"))
                .ToListAsync(cancellationToken);
            if (ids.Count == 0)
            {
                return;
            }

            await promotions.UpdateManyAsync(
                Builders<BsonDocument>.Filter.In("_id", ids.Select(d => d["_id"])) & missing,
                Builders<BsonDocument>.Update.Set("redemptionLimit", "NONE"),
                cancellationToken: cancellationToken);
        }
    }
}
