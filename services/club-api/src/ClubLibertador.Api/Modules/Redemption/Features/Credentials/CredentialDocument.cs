using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

/// <summary>A live credential (spec 17): valid 45 s, used at most once (spec 18 sets <see cref="UsedAt"/> atomically); removed by TTL.</summary>
[BsonIgnoreExtraElements]
internal sealed class CredentialDocument
{
    public ObjectId Id { get; set; }

    /// <summary>The token's <c>jti</c>: 128 random bits, base64url.</summary>
    public string PublicId { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    /// <summary><c>"{noun} {adjective}"</c> lowercase without accents (<see cref="CredentialWords.KeyOf"/>).</summary>
    public string WordsKey { get; set; } = string.Empty;

    /// <summary><c>floor(issuedAt / 30 s)</c>: the unique index on words and window catches two issuances racing for the same words.</summary>
    public long Window { get; set; }

    public DateTime IssuedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? UsedAt { get; set; }

    public string? UsedByDeviceId { get; set; }
}

internal sealed class CredentialsIndexes : IIndexDefinitions
{
    public const string Collection = "credentials";
    public const string WordsWindow = "wordsKey_window_unique";
    public const string WordsExpiry = "wordsKey_expiresAt";
    public const string Ttl = "expiresAt_ttl";

    /// <summary>Expired credentials stay 10 minutes (spec 18 tells "expired" from "invalid"), then the TTL monitor removes them.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(Collection).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("publicId"), new CreateIndexOptions { Name = "publicId_unique", Unique = true }),
                new(keys.Ascending("wordsKey").Ascending("window"), new CreateIndexOptions { Name = WordsWindow, Unique = true }),
                new(keys.Ascending("wordsKey").Ascending("expiresAt"), new CreateIndexOptions { Name = WordsExpiry }),
                new(keys.Ascending("memberId"), new CreateIndexOptions { Name = "memberId" }),
                new(keys.Ascending("expiresAt"), new CreateIndexOptions { Name = Ttl, ExpireAfter = Retention }),
            ],
            cancellationToken);
    }
}

internal interface ICredentialsRepository
{
    /// <summary>Whether a credential with these words is still valid at <paramref name="now"/> (used or not).</summary>
    Task<bool> ExistsUnexpiredAsync(string wordsKey, DateTime now, CancellationToken cancellationToken);

    /// <summary>Inserts the credential; <c>false</c> when its words (in the same window) or id are taken.</summary>
    Task<bool> TryInsertAsync(CredentialDocument credential, CancellationToken cancellationToken);

    Task<CredentialDocument?> FindAsync(string credentialId, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="limit"/> credentials with these words still valid at <paramref name="now"/>, used or not.</summary>
    Task<IReadOnlyList<CredentialDocument>> FindUnexpiredByWordsAsync(string wordsKey, DateTime now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the credential used by the device if it is unused and unexpired, in one atomic update outside any transaction (spec 18 step 2);
    /// returns it, or <c>null</c> when it is unknown, used or expired.
    /// </summary>
    Task<CredentialDocument?> TryConsumeAsync(string credentialId, string deviceId, DateTime now, CancellationToken cancellationToken);

    Task DeleteByMemberAsync(string memberId, CancellationToken cancellationToken);
}

internal sealed class CredentialsRepository(IMongoDatabase database) : ICredentialsRepository
{
    private readonly IMongoCollection<CredentialDocument> _credentials = database.GetCollection<CredentialDocument>(CredentialsIndexes.Collection);

    public Task<bool> ExistsUnexpiredAsync(string wordsKey, DateTime now, CancellationToken cancellationToken) =>
        _credentials.Find(c => c.WordsKey == wordsKey && c.ExpiresAt > now).AnyAsync(cancellationToken);

    public async Task<bool> TryInsertAsync(CredentialDocument credential, CancellationToken cancellationToken)
    {
        try
        {
            await _credentials.InsertOneAsync(credential, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<CredentialDocument?> FindAsync(string credentialId, CancellationToken cancellationToken) =>
        await _credentials.Find(c => c.PublicId == credentialId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CredentialDocument>> FindUnexpiredByWordsAsync(
        string wordsKey, DateTime now, int limit, CancellationToken cancellationToken) =>
        await _credentials.Find(c => c.WordsKey == wordsKey && c.ExpiresAt > now)
            .SortBy(c => c.ExpiresAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    public async Task<CredentialDocument?> TryConsumeAsync(string credentialId, string deviceId, DateTime now, CancellationToken cancellationToken) =>
        await _credentials.FindOneAndUpdateAsync(
            Builders<CredentialDocument>.Filter.Where(c => c.PublicId == credentialId && c.UsedAt == null && c.ExpiresAt > now),
            Builders<CredentialDocument>.Update.Set(c => c.UsedAt, now).Set(c => c.UsedByDeviceId, deviceId),
            new FindOneAndUpdateOptions<CredentialDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public Task DeleteByMemberAsync(string memberId, CancellationToken cancellationToken) =>
        _credentials.DeleteManyAsync(c => c.MemberId == memberId, cancellationToken);
}
