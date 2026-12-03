using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>Backfills <c>emailExact</c> (the lowercased email the admin bootstrap matches) in batches; expand-only.</summary>
internal sealed class EmailExactMigration : IMigration
{
    public const int BatchSize = 500;

    public string Id => "members-003-email-exact";

    public async Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var members = database.GetCollection<MemberDocument>(MembersCollections.Members);
        var missing = Builders<MemberDocument>.Filter.Exists(m => m.EmailExact, exists: false)
            | Builders<MemberDocument>.Filter.Eq(m => m.EmailExact, null);

        while (true)
        {
            var batch = await members.Find(missing)
                .SortBy(m => m.Id)
                .Limit(BatchSize)
                .Project(m => new { m.Id, m.Email })
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return;
            }

            var writes = batch.Select(m => new UpdateOneModel<MemberDocument>(
                Builders<MemberDocument>.Filter.Eq(d => d.Id, m.Id),
                Builders<MemberDocument>.Update.Set(d => d.EmailExact, MemberDocument.ExactKey(m.Email))));
            await members.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, cancellationToken);
        }
    }
}
