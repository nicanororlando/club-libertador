using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Devices;

/// <summary>A one-time pairing code (spec 18): only its hash is stored; valid 10 minutes, used once; removed by TTL an hour after expiry.</summary>
[BsonIgnoreExtraElements]
internal sealed class PairingCodeDocument
{
    public ObjectId Id { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    public string BusinessId { get; set; } = string.Empty;

    public string CreatedByMemberId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? UsedAt { get; set; }
}

internal static class DeviceRevokedReasons
{
    public const string Owner = "OWNER";
    public const string Device = "DEVICE";
    public const string BusinessSuspended = "BUSINESS_SUSPENDED";
    public const string OwnerDeleted = "OWNER_DELETED";
}

/// <summary>
/// A paired counter device (spec 18): the shop's phone, authenticated by the <c>__Host-cl_device</c> cookie whose SHA-256 is
/// <see cref="TokenHash"/>. Revoked devices stay for the redemption records' history and are deleted 90 days later (TTL).
/// </summary>
[BsonIgnoreExtraElements]
internal sealed class CounterDeviceDocument
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 40;

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string BusinessId { get; set; } = string.Empty;

    /// <summary>The owner who paired it, so erasing the owner's data revokes it even after the business is gone.</summary>
    public string OwnerMemberId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime PairedAt { get; set; }

    public DateTime LastSeenAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    /// <summary>One of <see cref="DeviceRevokedReasons"/>.</summary>
    public string? RevokedReason { get; set; }

    public long Version { get; set; }
}

internal static class DeviceCollections
{
    public const string PairingCodes = "pairingCodes";
    public const string CounterDevices = "counterDevices";
}

internal sealed class DevicesIndexes : IIndexDefinitions
{
    public const string ByBusiness = "businessId_revokedAt_pairedAt";
    public const string RevokedTtl = "revokedAt_ttl";
    public const string PairingCodeTtl = "expiresAt_ttl";

    /// <summary>Revoked devices are deleted after 90 days (<c>security.md</c> retention).</summary>
    public static readonly TimeSpan RevokedRetention = TimeSpan.FromDays(90);

    /// <summary>Pairing codes stay an hour after they expire, then the TTL monitor removes them.</summary>
    public static readonly TimeSpan PairingCodeRetention = TimeSpan.FromHours(1);

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(DeviceCollections.PairingCodes).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("codeHash"), new CreateIndexOptions { Name = "codeHash_unique", Unique = true }),
                new(keys.Ascending("expiresAt"), new CreateIndexOptions { Name = PairingCodeTtl, ExpireAfter = PairingCodeRetention }),
            ],
            cancellationToken);
        await database.GetCollection<BsonDocument>(DeviceCollections.CounterDevices).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("publicId"), new CreateIndexOptions { Name = "publicId_unique", Unique = true }),
                new(keys.Ascending("tokenHash"), new CreateIndexOptions { Name = "tokenHash_unique", Unique = true }),
                new(keys.Ascending("businessId").Ascending("revokedAt").Descending("pairedAt"), new CreateIndexOptions { Name = ByBusiness }),
                new(keys.Ascending("ownerMemberId").Descending("pairedAt"), new CreateIndexOptions { Name = "ownerMemberId_pairedAt" }),
                new(keys.Ascending("revokedAt"), new CreateIndexOptions { Name = RevokedTtl, ExpireAfter = RevokedRetention }),
            ],
            cancellationToken);
    }
}

/// <summary>Device secrets: the cookie token and the pairing code are random, and only their SHA-256 is stored.</summary>
internal static class DeviceSecrets
{
    /// <summary>Crockford base32 (no I, L, O, U): 8 characters = 40 bits.</summary>
    public const string CodeAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int CodeLength = 8;
    public const int MaxCodeInputLength = 20;

    /// <summary>The cookie value is 43 characters (32 bytes, base64url); anything longer is rejected before hashing.</summary>
    public const int MaxTokenLength = 64;

    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>A new code as shown to the owner: <c>XXXX-XXXX</c>.</summary>
    public static string NewPairingCode()
    {
        var chars = new char[CodeLength];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
    }

    /// <summary>
    /// The typed code without separators, uppercase, with Crockford's look-alikes (I, L → 1; O → 0); <c>null</c> unless it is 8 characters
    /// of the alphabet.
    /// </summary>
    public static string? NormalizeCode(string? code)
    {
        if (code is null || code.Length > MaxCodeInputLength)
        {
            return null;
        }

        var builder = new StringBuilder(CodeLength);
        foreach (var c in code.ToUpperInvariant())
        {
            if (c is '-' or ' ')
            {
                continue;
            }

            var mapped = c switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                _ => c,
            };
            if (!CodeAlphabet.Contains(mapped, StringComparison.Ordinal))
            {
                return null;
            }

            builder.Append(mapped);
        }

        return builder.Length == CodeLength ? builder.ToString() : null;
    }

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

internal interface IPairingCodesRepository
{
    /// <summary>Inserts the code; <c>false</c> when the same code (hash) already exists.</summary>
    Task<bool> TryInsertAsync(PairingCodeDocument code, CancellationToken cancellationToken);

    /// <summary>The code when it is unused and unexpired at <paramref name="now"/>.</summary>
    Task<PairingCodeDocument?> FindUsableAsync(string codeHash, DateTime now, CancellationToken cancellationToken);

    /// <summary>Marks the code used if it still is unused and unexpired (single use under races).</summary>
    Task<bool> TryUseAsync(string codeHash, DateTime now, CancellationToken cancellationToken);
}

internal sealed class PairingCodesRepository(IMongoDatabase database) : IPairingCodesRepository
{
    private readonly IMongoCollection<PairingCodeDocument> _codes = database.GetCollection<PairingCodeDocument>(DeviceCollections.PairingCodes);

    public async Task<bool> TryInsertAsync(PairingCodeDocument code, CancellationToken cancellationToken)
    {
        try
        {
            await _codes.InsertOneAsync(code, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public async Task<PairingCodeDocument?> FindUsableAsync(string codeHash, DateTime now, CancellationToken cancellationToken) =>
        await _codes.Find(c => c.CodeHash == codeHash && c.UsedAt == null && c.ExpiresAt > now).FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryUseAsync(string codeHash, DateTime now, CancellationToken cancellationToken) =>
        (await _codes.UpdateOneAsync(
            c => c.CodeHash == codeHash && c.UsedAt == null && c.ExpiresAt > now,
            Builders<PairingCodeDocument>.Update.Set(c => c.UsedAt, now),
            cancellationToken: cancellationToken)).ModifiedCount > 0;
}

internal interface ICounterDevicesRepository
{
    Task InsertAsync(CounterDeviceDocument device, CancellationToken cancellationToken);

    /// <summary>The unrevoked device with this token hash.</summary>
    Task<CounterDeviceDocument?> FindActiveByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The business's unrevoked devices, newest first (at most <paramref name="limit"/>).</summary>
    Task<IReadOnlyList<CounterDeviceDocument>> ListActiveAsync(string businessId, int limit, CancellationToken cancellationToken);

    Task<long> CountActiveAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>Sets <c>lastSeenAt</c> if it is older than <paramref name="seenBefore"/> (one write per device per hour at most).</summary>
    Task TouchAsync(string deviceId, DateTime now, DateTime seenBefore, CancellationToken cancellationToken);

    /// <summary>Revokes the business's device if it is unrevoked; <c>false</c> otherwise.</summary>
    Task<bool> RevokeAsync(string deviceId, string businessId, string reason, DateTime now, CancellationToken cancellationToken);

    /// <summary>Revokes every unrevoked device of the business; returns how many.</summary>
    Task<long> RevokeAllAsync(string businessId, string reason, DateTime now, CancellationToken cancellationToken);

    /// <summary>Revokes every unrevoked device the member paired as an owner; returns how many.</summary>
    Task<long> RevokeByOwnerAsync(string ownerMemberId, string reason, DateTime now, CancellationToken cancellationToken);

    /// <summary>The devices the member paired (any state, bounded), for the personal-data export.</summary>
    Task<IReadOnlyList<CounterDeviceDocument>> ListByOwnerAsync(string ownerMemberId, int limit, CancellationToken cancellationToken);
}

internal sealed class CounterDevicesRepository(IMongoDatabase database) : ICounterDevicesRepository
{
    private static readonly UpdateDefinitionBuilder<CounterDeviceDocument> Update = Builders<CounterDeviceDocument>.Update;

    private readonly IMongoCollection<CounterDeviceDocument> _devices =
        database.GetCollection<CounterDeviceDocument>(DeviceCollections.CounterDevices);

    public Task InsertAsync(CounterDeviceDocument device, CancellationToken cancellationToken) =>
        _devices.InsertOneAsync(device, cancellationToken: cancellationToken);

    public async Task<CounterDeviceDocument?> FindActiveByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        await _devices.Find(d => d.TokenHash == tokenHash && d.RevokedAt == null).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CounterDeviceDocument>> ListActiveAsync(string businessId, int limit, CancellationToken cancellationToken) =>
        await _devices.Find(d => d.BusinessId == businessId && d.RevokedAt == null)
            .SortByDescending(d => d.PairedAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    public Task<long> CountActiveAsync(string businessId, CancellationToken cancellationToken) =>
        _devices.CountDocumentsAsync(d => d.BusinessId == businessId && d.RevokedAt == null, cancellationToken: cancellationToken);

    public Task TouchAsync(string deviceId, DateTime now, DateTime seenBefore, CancellationToken cancellationToken) =>
        _devices.UpdateOneAsync(
            d => d.PublicId == deviceId && d.LastSeenAt < seenBefore,
            Update.Set(d => d.LastSeenAt, now),
            cancellationToken: cancellationToken);

    public async Task<bool> RevokeAsync(string deviceId, string businessId, string reason, DateTime now, CancellationToken cancellationToken) =>
        (await _devices.UpdateOneAsync(
            d => d.PublicId == deviceId && d.BusinessId == businessId && d.RevokedAt == null,
            Revoke(reason, now),
            cancellationToken: cancellationToken)).ModifiedCount > 0;

    public async Task<long> RevokeAllAsync(string businessId, string reason, DateTime now, CancellationToken cancellationToken) =>
        (await _devices.UpdateManyAsync(
            d => d.BusinessId == businessId && d.RevokedAt == null, Revoke(reason, now), cancellationToken: cancellationToken)).ModifiedCount;

    public async Task<long> RevokeByOwnerAsync(string ownerMemberId, string reason, DateTime now, CancellationToken cancellationToken) =>
        (await _devices.UpdateManyAsync(
            d => d.OwnerMemberId == ownerMemberId && d.RevokedAt == null, Revoke(reason, now), cancellationToken: cancellationToken)).ModifiedCount;

    public async Task<IReadOnlyList<CounterDeviceDocument>> ListByOwnerAsync(string ownerMemberId, int limit, CancellationToken cancellationToken) =>
        await _devices.Find(d => d.OwnerMemberId == ownerMemberId)
            .SortByDescending(d => d.PairedAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    private static UpdateDefinition<CounterDeviceDocument> Revoke(string reason, DateTime now) =>
        Update.Set(d => d.RevokedAt, now).Set(d => d.RevokedReason, reason).Inc(d => d.Version, 1);
}
