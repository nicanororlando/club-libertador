using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.DevAuth;

internal static class DevAuthCollections
{
    public const string Identities = "devIdentities";
    public const string Sessions = "devAuthSessions";
    public const string Keys = "devAuthKeys";
}

/// <summary>A local account of the development identity provider (DEC-010); never exists outside Development.</summary>
internal sealed class DevIdentityDocument
{
    public ObjectId Id { get; set; }

    /// <summary>The token subject, <c>dev|{guid}</c>.</summary>
    public string Sub { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>The email trimmed and lowercased; unique.</summary>
    public string EmailLower { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>ASP.NET Core <c>PasswordHasher</c> output (PBKDF2).</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public static string EmailKey(string? email) => email?.Trim().ToLowerInvariant() ?? string.Empty;
}

/// <summary>A sign-in session behind the <c>__Host-club-dev-session</c> cookie; <c>_id</c> is the SHA-256 of the cookie value.</summary>
internal sealed class DevAuthSessionDocument
{
    public string Id { get; set; } = string.Empty;

    public string Sub { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
}

/// <summary>The persisted RSA signing key, so restarts don't invalidate issued tokens.</summary>
internal sealed class DevAuthKeyDocument
{
    public const string CurrentId = "current";

    public string Id { get; set; } = CurrentId;

    public string KeyId { get; set; } = string.Empty;

    public byte[] Pkcs8PrivateKey { get; set; } = [];

    public DateTime CreatedAt { get; set; }
}

internal sealed class DevAuthIndexes : IIndexDefinitions
{
    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;

        await database.GetCollection<BsonDocument>(DevAuthCollections.Identities).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("emailLower"), new CreateIndexOptions { Name = "emailLower_unique", Unique = true }),
                new(keys.Ascending("sub"), new CreateIndexOptions { Name = "sub_unique", Unique = true }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(DevAuthCollections.Sessions).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("sub"), new CreateIndexOptions { Name = "sub" }),
                new(keys.Ascending("expiresAt"), new CreateIndexOptions { Name = "expiresAt_ttl", ExpireAfter = TimeSpan.Zero }),
            ],
            cancellationToken);
    }
}

internal sealed class DevIdentityStore(IMongoDatabase database)
{
    private readonly IMongoCollection<DevIdentityDocument> _identities =
        database.GetCollection<DevIdentityDocument>(DevAuthCollections.Identities);

    private readonly IMongoCollection<DevAuthSessionDocument> _sessions =
        database.GetCollection<DevAuthSessionDocument>(DevAuthCollections.Sessions);

    /// <summary>Inserts the identity; <c>false</c> when its email is taken.</summary>
    public async Task<bool> TryInsertAsync(DevIdentityDocument identity, CancellationToken cancellationToken)
    {
        try
        {
            await _identities.InsertOneAsync(identity, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<DevIdentityDocument?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var key = DevIdentityDocument.EmailKey(email);
        return await _identities.Find(i => i.EmailLower == key).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<DevIdentityDocument?> FindBySubAsync(string sub, CancellationToken cancellationToken) =>
        await _identities.Find(i => i.Sub == sub).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Deletes the identity and its sessions; <c>false</c> when there was no such identity.</summary>
    public async Task<bool> DeleteAsync(string sub, CancellationToken cancellationToken)
    {
        await _sessions.DeleteManyAsync(s => s.Sub == sub, cancellationToken);
        var result = await _identities.DeleteOneAsync(i => i.Sub == sub, cancellationToken);
        return result.DeletedCount > 0;
    }

    public Task InsertSessionAsync(DevAuthSessionDocument session, CancellationToken cancellationToken) =>
        _sessions.InsertOneAsync(session, cancellationToken: cancellationToken);

    /// <summary>The unexpired session (the TTL monitor removes expired ones only about once a minute).</summary>
    public async Task<DevAuthSessionDocument?> FindSessionAsync(string id, DateTime now, CancellationToken cancellationToken) =>
        await _sessions.Find(s => s.Id == id && s.ExpiresAt > now).FirstOrDefaultAsync(cancellationToken);

    public Task DeleteSessionAsync(string id, CancellationToken cancellationToken) =>
        _sessions.DeleteOneAsync(s => s.Id == id, cancellationToken);
}
