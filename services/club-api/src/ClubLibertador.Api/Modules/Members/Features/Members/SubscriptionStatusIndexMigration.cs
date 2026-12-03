using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>
/// Replaces <c>{ subscription.status, createdAt }</c> with <see cref="MembersIndexes.SubscriptionStatus"/>, which ends on
/// <c>publicId</c> so the admin list's status filter sorts in the index; creates the new one before dropping the old one.
/// </summary>
internal sealed class SubscriptionStatusIndexMigration : IMigration
{
    public const string ReplacedIndexName = "subscriptionStatus_createdAt";

    public string Id => "members-004-subscription-status-index";

    public async Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var indexes = database.GetCollection<BsonDocument>(MembersCollections.Members).Indexes;
        await indexes.CreateOneAsync(MembersIndexes.SubscriptionStatus, cancellationToken: cancellationToken);

        var names = await (await indexes.ListAsync(cancellationToken)).ToListAsync(cancellationToken);
        if (names.Exists(index => index["name"].AsString == ReplacedIndexName))
        {
            await indexes.DropOneAsync(ReplacedIndexName, cancellationToken);
        }
    }
}
