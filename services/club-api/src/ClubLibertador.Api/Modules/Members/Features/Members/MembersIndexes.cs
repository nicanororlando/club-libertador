using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>Indexes of <c>members</c>, <c>deletedSubjects</c> and <c>memberDeletions</c>, one per filter and sort.</summary>
internal sealed class MembersIndexes : IIndexDefinitions
{
    public static readonly TimeSpan TombstoneLifetime = TimeSpan.FromDays(31);

    /// <summary>How long a completed deletion's record is kept as proof of deletion.</summary>
    public static readonly TimeSpan DeletionRecordLifetime = TimeSpan.FromDays(400);

    /// <summary>The admin list's status filter, sorted newest first with the unique tie-breaker (no in-memory sort).</summary>
    public static readonly CreateIndexModel<BsonDocument> SubscriptionStatus = new(
        Builders<BsonDocument>.IndexKeys.Ascending("subscription.status").Descending("createdAt").Ascending("publicId"),
        new CreateIndexOptions { Name = "subscriptionStatus_createdAt_publicId" });

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;

        await database.GetCollection<BsonDocument>(MembersCollections.Members).Indexes.CreateManyAsync(
            [
                Unique("publicId"),
                Unique("authSubject"),
                new(keys.Ascending("emailLower").Ascending("publicId"), new CreateIndexOptions { Name = "emailLower_publicId" }),
                new(keys.Ascending("emailExact").Ascending("publicId"), new CreateIndexOptions { Name = "emailExact_publicId" }),
                new(keys.Ascending("isAdmin"), new CreateIndexOptions<BsonDocument>
                {
                    Name = "isAdmin_true",
                    PartialFilterExpression = Builders<BsonDocument>.Filter.Eq("isAdmin", true),
                }),
                new(keys.Ascending("nameKey"), new CreateIndexOptions { Name = "nameKey" }),
                new(keys.Descending("createdAt").Ascending("publicId"), new CreateIndexOptions { Name = "createdAt_publicId" }),
                SubscriptionStatus,
                new(keys.Ascending("complimentary.until"), new CreateIndexOptions { Name = "complimentaryUntil" }),
                new(
                    keys.Ascending("preferences.favoriteCategoryIds").Ascending("preferences.notifyNewPromotions").Ascending("publicId"),
                    new CreateIndexOptions { Name = "favoriteCategoryIds_notifyNewPromotions_publicId" }),
                new(keys.Ascending("deletionRequestedAt"), new CreateIndexOptions<BsonDocument>
                {
                    Name = "deletionRequestedAt_set",
                    PartialFilterExpression = Builders<BsonDocument>.Filter.Type("deletionRequestedAt", BsonType.DateTime),
                }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(MembersCollections.MemberDeletions).Indexes.CreateManyAsync(
            [
                Unique("memberId"),
                new(keys.Ascending("completedAt").Ascending("requestedAt"), new CreateIndexOptions { Name = "completedAt_requestedAt" }),
                new(keys.Ascending("completedAt"), new CreateIndexOptions { Name = "completedAt_ttl", ExpireAfter = DeletionRecordLifetime }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(MembersCollections.DeletedSubjects).Indexes.CreateManyAsync(
            [
                Unique("authSubject"),
                new(keys.Ascending("deletedAt"), new CreateIndexOptions { Name = "deletedAt_ttl", ExpireAfter = TombstoneLifetime }),
            ],
            cancellationToken);
    }

    private static CreateIndexModel<BsonDocument> Unique(string field) =>
        new(Builders<BsonDocument>.IndexKeys.Ascending(field), new CreateIndexOptions { Name = $"{field}_unique", Unique = true });
}
