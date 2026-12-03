using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>Backfills <c>nameKey</c> (search key of the display name) in batches; expand-only, reads tolerate a missing key.</summary>
internal sealed class NameKeyMigration : IMigration
{
    public const int BatchSize = 500;

    public string Id => "members-002-name-key";

    public async Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var members = database.GetCollection<MemberDocument>(MembersCollections.Members);
        var missing = Builders<MemberDocument>.Filter.Exists(m => m.NameKey, exists: false)
            | Builders<MemberDocument>.Filter.Eq(m => m.NameKey, null);

        while (true)
        {
            var batch = await members.Find(missing)
                .SortBy(m => m.Id)
                .Limit(BatchSize)
                .Project(m => new { m.Id, m.DisplayName })
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return;
            }

            var writes = batch.Select(m => new UpdateOneModel<MemberDocument>(
                Builders<MemberDocument>.Filter.Eq(d => d.Id, m.Id),
                Builders<MemberDocument>.Update.Set(d => d.NameKey, SearchKey.Normalize(m.DisplayName))));
            await members.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, cancellationToken);
        }
    }
}
