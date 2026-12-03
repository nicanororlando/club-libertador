using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Infrastructure;
using ClubLibertador.Api.Infrastructure.Mongo;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

public sealed class CredentialOptions
{
    public const string SectionName = "Credentials";

    /// <summary>At least this many characters (Terraform generates 48 random alphanumerics, about 285 bits).</summary>
    public const int MinKeyLength = 32;

    /// <summary><c>CREDENTIAL_SIGNING_KEY</c> (secret store): signs the QR tokens. Development without it generates a local key.</summary>
    public string? SigningKey { get; set; }

    /// <summary><c>CREDENTIAL_SIGNING_KEY_PREVIOUS</c>: still verifies tokens while the key rotates (quarterly).</summary>
    public string? SigningKeyPrevious { get; set; }

    internal static void Configure(CredentialOptions options, IConfiguration configuration)
    {
        options.SigningKey = ConfigurationAliases.Get(configuration, $"{SectionName}:SigningKey", "CREDENTIAL_SIGNING_KEY");
        options.SigningKeyPrevious = ConfigurationAliases.Get(configuration, $"{SectionName}:SigningKeyPrevious", "CREDENTIAL_SIGNING_KEY_PREVIOUS");
    }

    /// <summary>A key is required outside Development; set keys are long enough; a previous key needs a current one.</summary>
    internal static bool IsValid(CredentialOptions options, bool isDevelopment) =>
        (string.IsNullOrEmpty(options.SigningKey) ? isDevelopment && string.IsNullOrEmpty(options.SigningKeyPrevious) : options.SigningKey.Length >= MinKeyLength)
        && (string.IsNullOrEmpty(options.SigningKeyPrevious) || options.SigningKeyPrevious.Length >= MinKeyLength);
}

/// <summary>A generated local signing key (Development without <c>CREDENTIAL_SIGNING_KEY</c>), so restarts keep issued QR codes valid.</summary>
internal sealed class DevCredentialKeyDocument
{
    public const string CurrentId = "current";

    [BsonId]
    public string Id { get; set; } = CurrentId;

    public byte[] Key { get; set; } = [];

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// The QR tokens' HMAC keys: <c>CREDENTIAL_SIGNING_KEY</c> and <c>CREDENTIAL_SIGNING_KEY_PREVIOUS</c> from the configuration (Key Vault when
/// deployed). Only in Development, without a configured key, a random 256-bit key is loaded from or created in <c>devCredentialKeys</c> at
/// startup (the first instance to insert it wins), like the local identity provider's key.
/// </summary>
internal sealed partial class CredentialSigningKeys(
    IOptions<CredentialOptions> options, IMongoDatabase database, TimeProvider timeProvider, ILogger<CredentialSigningKeys> logger) : IStartupSeed
{
    public const string DevKeysCollection = "devCredentialKeys";

    private byte[]? _current = Bytes(options.Value.SigningKey);

    public byte[] Current => _current ?? throw new InvalidOperationException("The credential signing key isn't loaded yet.");

    public byte[]? Previous { get; } = Bytes(options.Value.SigningKeyPrevious);

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (_current is not null)
        {
            return;
        }

        var keys = database.GetCollection<DevCredentialKeyDocument>(DevKeysCollection);
        var stored = await keys.Find(k => k.Id == DevCredentialKeyDocument.CurrentId).FirstOrDefaultAsync(cancellationToken)
            ?? await CreateAsync(keys, cancellationToken);
        _current = stored.Key;
        LogGeneratedKey(logger);
    }

    private async Task<DevCredentialKeyDocument> CreateAsync(IMongoCollection<DevCredentialKeyDocument> keys, CancellationToken cancellationToken)
    {
        var candidate = new DevCredentialKeyDocument { Key = RandomNumberGenerator.GetBytes(32), CreatedAt = timeProvider.GetUtcNow().UtcDateTime };
        try
        {
            await keys.InsertOneAsync(candidate, cancellationToken: cancellationToken);
            return candidate;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return await keys.Find(k => k.Id == DevCredentialKeyDocument.CurrentId).FirstOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException("The credential key insert conflicted but none exists.", exception);
        }
    }

    private static byte[]? Bytes(string? key) => string.IsNullOrEmpty(key) ? null : Encoding.UTF8.GetBytes(key);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "CREDENTIAL_SIGNING_KEY is not set; using the generated local key in devCredentialKeys (Development only)")]
    private static partial void LogGeneratedKey(ILogger logger);
}

internal enum CredentialTokenStatus
{
    Valid,

    /// <summary>Malformed, unknown version or a signature that neither key produced.</summary>
    Invalid,

    /// <summary>Correctly signed, past its <c>exp</c>.</summary>
    Expired,
}

/// <summary>A decoded token: the credential id (<c>jti</c>) and expiry when the signature is valid.</summary>
internal sealed record CredentialTokenResult(CredentialTokenStatus Status, string? CredentialId = null, DateTimeOffset? ExpiresAt = null)
{
    public static CredentialTokenResult Invalid { get; } = new(CredentialTokenStatus.Invalid);
}

/// <summary>
/// The QR token (spec 17): <c>v1.{jti}.{expUnix}.{sig}</c>, with <c>sig</c> = base64url of the first 16 bytes of
/// HMAC-SHA256(key, <c>"v1.{jti}.{expUnix}"</c>). Signs with the current key; verifies with the current or the previous one, in constant
/// time. Spec 18 decodes scanned tokens with <see cref="Decode"/>.
/// </summary>
internal sealed class CredentialTokenCodec(CredentialSigningKeys keys)
{
    public const string Version = "v1";

    /// <summary>The token's length is 59 characters; anything longer is rejected before any work.</summary>
    public const int MaxLength = 64;

    public const int CredentialIdLength = 22;
    private const int SignatureBytes = 16;
    private const int SignatureLength = 22;
    private const int MaxExpiryDigits = 12;

    /// <summary>A new credential id: 128 random bits, base64url (22 characters).</summary>
    public static string NewCredentialId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    public string Encode(string credentialId, DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(credentialId);
        var payload = $"{Version}.{credentialId}.{expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}";
        return $"{payload}.{Base64Url.EncodeToString(Sign(keys.Current, payload))}";
    }

    public CredentialTokenResult Decode(string? token, DateTimeOffset now)
    {
        if (!TryParse(token, out var payload, out var credentialId, out var expiresAt, out var signature) || !IsSignedByAKey(payload, signature))
        {
            return CredentialTokenResult.Invalid;
        }

        return new CredentialTokenResult(expiresAt <= now ? CredentialTokenStatus.Expired : CredentialTokenStatus.Valid, credentialId, expiresAt);
    }

    private static bool TryParse(
        string? token, out string payload, out string credentialId, out DateTimeOffset expiresAt, out byte[] signature)
    {
        payload = credentialId = string.Empty;
        expiresAt = default;
        signature = [];
        var parts = token is { Length: > 0 and <= MaxLength } ? token.Split('.') : [];
        if (parts.Length != 4 || parts[0] != Version || parts[1].Length != CredentialIdLength || !IsBase64Url(parts[1])
            || parts[2].Length is 0 or > MaxExpiryDigits
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            || parts[3].Length != SignatureLength || !IsBase64Url(parts[3]))
        {
            return false;
        }

        payload = $"{parts[0]}.{parts[1]}.{parts[2]}";
        credentialId = parts[1];
        expiresAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
        Span<byte> decoded = stackalloc byte[SignatureBytes + 1];
        if (!TryDecode(parts[3], decoded, out var written) || written != SignatureBytes)
        {
            return false;
        }

        signature = decoded[..written].ToArray();
        return Base64Url.EncodeToString(signature) == parts[3];
    }

    /// <summary>Base64url decoding without exceptions; a non-canonical last character is rejected by the caller's re-encoding check.</summary>
    private static bool TryDecode(string value, Span<byte> destination, out int written) =>
        Base64Url.DecodeFromChars(value, destination, out _, out written) == System.Buffers.OperationStatus.Done;

    private bool IsSignedByAKey(string payload, byte[] signature)
    {
        var current = CryptographicOperations.FixedTimeEquals(Sign(keys.Current, payload), signature);
        var previous = keys.Previous is { } key && CryptographicOperations.FixedTimeEquals(Sign(key, payload), signature);
        return current | previous;
    }

    private static byte[] Sign(byte[] key, string payload) =>
        HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(payload))[..SignatureBytes];

    private static bool IsBase64Url(string value) =>
        value.All(c => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_');
}
