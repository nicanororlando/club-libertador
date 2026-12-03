using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClubLibertador.Api.Modules.Notifications.Features.Push;

/// <summary>A P-256 key pair in the Web Push formats: the uncompressed public point (65 bytes) and the private scalar (32 bytes), base64url.</summary>
internal sealed record VapidKeyPair(string PublicKey, string PrivateKey)
{
    public const int PublicKeyLength = 65;
    public const int PrivateKeyLength = 32;

    public static VapidKeyPair Generate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(includePrivateParameters: true);
        return new VapidKeyPair(Base64Url.EncodeToString(WebPushKeys.ToUncompressedPoint(parameters.Q)), Base64Url.EncodeToString(parameters.D!));
    }

    /// <summary>Whether both keys decode, lie on P-256 and belong together (the private key derives the public one).</summary>
    public bool IsValid()
    {
        try
        {
            using var signer = CreateSigningKey();
            using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = WebPushKeys.ToPoint(PublicKeyBytes()) });
            var probe = "vapid key pair check"u8;
            return verifier.VerifyData(probe, signer.SignData(probe, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    public byte[] PublicKeyBytes() => Base64Url.DecodeFromChars(PublicKey);

    public ECDsa CreateSigningKey()
    {
        var publicKey = PublicKeyBytes();
        var privateKey = Base64Url.DecodeFromChars(PrivateKey);
        if (publicKey.Length != PublicKeyLength || publicKey[0] != 0x04 || privateKey.Length != PrivateKeyLength)
        {
            throw new CryptographicException("A VAPID key has the wrong length.");
        }

        var parameters = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = WebPushKeys.ToPoint(publicKey), D = privateKey };
        return ECDsa.Create(parameters);
    }
}

internal static class WebPushKeys
{
    public const int AuthSecretLength = 16;

    /// <summary>Whether <paramref name="p256dh"/> is a base64url uncompressed P-256 point that lies on the curve (RFC 8291 §7).</summary>
    public static bool IsValidPublicKey(string? p256dh)
    {
        if (!TryDecode(p256dh, out var bytes) || bytes.Length != VapidKeyPair.PublicKeyLength || bytes[0] != 0x04)
        {
            return false;
        }

        try
        {
            using var key = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = ToPoint(bytes) });
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    public static bool IsValidAuthSecret(string? auth) => TryDecode(auth, out var bytes) && bytes.Length == AuthSecretLength;

    public static ECPoint ToPoint(byte[] uncompressed) => new() { X = uncompressed[1..33], Y = uncompressed[33..65] };

    public static byte[] ToUncompressedPoint(ECPoint point) => [0x04, .. point.X!, .. point.Y!];

    private static bool TryDecode(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Length > 128)
        {
            return false;
        }

        try
        {
            bytes = Base64Url.DecodeFromChars(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// Message encryption for Web Push (RFC 8291) with the <c>aes128gcm</c> content coding (RFC 8188), in one record: an ephemeral P-256 key
/// agrees a secret with the subscription's <c>p256dh</c>, combined with its <c>auth</c> secret and a random salt through HKDF-SHA-256 into
/// the content key and nonce; the body is the 86-byte header (salt, record size, the ephemeral public key) followed by the ciphertext.
/// </summary>
internal static class WebPushEncryption
{
    public const int RecordSize = 4096;
    public const int SaltLength = 16;

    /// <summary>The largest plaintext that fits in one record (record size minus the padding delimiter and the 16-byte tag).</summary>
    public const int MaxPlaintextLength = RecordSize - 17;

    private static readonly byte[] KeyInfoPrefix = Encoding.ASCII.GetBytes("WebPush: info\0");
    private static readonly byte[] ContentKeyInfo = Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0");
    private static readonly byte[] NonceInfo = Encoding.ASCII.GetBytes("Content-Encoding: nonce\0");

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, string p256dh, string auth)
    {
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(plaintext, Base64Url.DecodeFromChars(p256dh), Base64Url.DecodeFromChars(auth), ephemeral, RandomNumberGenerator.GetBytes(SaltLength));
    }

    internal static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] userAgentPublicKey, byte[] authSecret, ECDiffieHellman senderKey, byte[] salt)
    {
        ArgumentNullException.ThrowIfNull(senderKey);
        if (plaintext.Length > MaxPlaintextLength)
        {
            throw new ArgumentException($"A push message holds at most {MaxPlaintextLength} bytes.", nameof(plaintext));
        }

        var senderPublicKey = WebPushKeys.ToUncompressedPoint(senderKey.ExportParameters(includePrivateParameters: false).Q);
        using var userAgentKey = ECDiffieHellman.Create(
            new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = WebPushKeys.ToPoint(userAgentPublicKey) });
        var sharedSecret = senderKey.DeriveRawSecretAgreement(userAgentKey.PublicKey);

        var keyInfo = (byte[])[.. KeyInfoPrefix, .. userAgentPublicKey, .. senderPublicKey];
        var inputKeyingMaterial = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, authSecret, keyInfo);
        var pseudorandomKey = HKDF.Extract(HashAlgorithmName.SHA256, inputKeyingMaterial, salt);
        var contentKey = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, 16, ContentKeyInfo);
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, 12, NonceInfo);

        var padded = (byte[])[.. plaintext, 0x02];
        var body = new byte[SaltLength + 4 + 1 + senderPublicKey.Length + padded.Length + AesGcm.TagByteSizes.MaxSize];
        salt.CopyTo(body, 0);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(SaltLength, 4), RecordSize);
        body[SaltLength + 4] = (byte)senderPublicKey.Length;
        senderPublicKey.CopyTo(body, SaltLength + 5);
        var cipherStart = SaltLength + 5 + senderPublicKey.Length;
        using var aes = new AesGcm(contentKey, AesGcm.TagByteSizes.MaxSize);
        aes.Encrypt(nonce, padded, body.AsSpan(cipherStart, padded.Length), body.AsSpan(cipherStart + padded.Length));
        return body;
    }
}

/// <summary>
/// VAPID (RFC 8292): an ES256 JWT for the push service's origin (<c>aud</c>), valid 12 hours, with the contact <c>sub</c>, sent as
/// <c>Authorization: vapid t=…, k=…</c>.
/// </summary>
internal static class VapidToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private static readonly string Header = Base64Url.EncodeToString("""{"typ":"JWT","alg":"ES256"}"""u8);

    public static string Create(VapidKeyPair keys, string subject, string audience, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var claims = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["aud"] = audience,
            ["exp"] = expiresAt.ToUnixTimeSeconds(),
            ["sub"] = subject,
        });
        var signingInput = $"{Header}.{Base64Url.EncodeToString(claims)}";
        using var key = keys.CreateSigningKey();
        var signature = key.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{signingInput}.{Base64Url.EncodeToString(signature)}";
    }

    public static string AuthorizationHeader(string token, VapidKeyPair keys) =>
        string.Create(CultureInfo.InvariantCulture, $"vapid t={token}, k={keys?.PublicKey}");
}
