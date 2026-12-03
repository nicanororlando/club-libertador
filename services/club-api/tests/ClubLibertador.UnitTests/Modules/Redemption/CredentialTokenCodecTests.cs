using System.Text.RegularExpressions;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Redemption;

public sealed partial class CredentialTokenCodecTests
{
    private const string KeyA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string KeyB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expiry = Now.AddSeconds(45);

    [Fact]
    public void Encode_HasTheV1Format()
    {
        var id = CredentialTokenCodec.NewCredentialId();

        var token = Codec(KeyA).Encode(id, Expiry);

        Assert.Matches(TokenFormat(), token);
        Assert.Equal($"v1.{id}.{Expiry.ToUnixTimeSeconds()}", token[..token.LastIndexOf('.')]);
        Assert.Equal(59, token.Length);
    }

    [Fact]
    public void NewCredentialId_Is128RandomBitsInBase64Url()
    {
        var ids = Enumerable.Range(0, 100).Select(_ => CredentialTokenCodec.NewCredentialId()).ToList();

        Assert.All(ids, id => Assert.Matches("^[A-Za-z0-9_-]{22}$", id));
        Assert.Equal(100, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Decode_ValidToken_ReturnsTheCredentialAndExpiry()
    {
        var id = CredentialTokenCodec.NewCredentialId();
        var codec = Codec(KeyA);

        var result = codec.Decode(codec.Encode(id, Expiry), Now);

        Assert.Equal(new CredentialTokenResult(CredentialTokenStatus.Valid, id, Expiry), result);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(46)]
    [InlineData(3600)]
    public void Decode_AtOrAfterExpiry_IsExpired(int seconds)
    {
        var codec = Codec(KeyA);
        var token = codec.Encode(CredentialTokenCodec.NewCredentialId(), Expiry);

        Assert.Equal(CredentialTokenStatus.Expired, codec.Decode(token, Now.AddSeconds(seconds)).Status);
        Assert.Equal(CredentialTokenStatus.Valid, codec.Decode(token, Now.AddSeconds(44)).Status);
    }

    [Fact]
    public void Decode_KeyRotation_ThePreviousKeyStillVerifies_AnUnknownOneDoesNot()
    {
        var token = Codec(KeyA).Encode(CredentialTokenCodec.NewCredentialId(), Expiry);

        Assert.Equal(CredentialTokenStatus.Valid, Codec(KeyB, previous: KeyA).Decode(token, Now).Status);
        Assert.Equal(CredentialTokenStatus.Invalid, Codec(KeyB).Decode(token, Now).Status);
        Assert.Equal(CredentialTokenStatus.Valid, Codec(KeyB, previous: KeyA).Decode(Codec(KeyB).Encode("x".PadRight(22, 'x'), Expiry), Now).Status);
    }

    [Fact]
    public void Decode_TamperedToken_IsInvalid()
    {
        var codec = Codec(KeyA);
        var token = codec.Encode(CredentialTokenCodec.NewCredentialId(), Expiry);
        var parts = token.Split('.');
        var otherId = CredentialTokenCodec.NewCredentialId();

        string[] tampered =
        [
            $"v1.{otherId}.{parts[2]}.{parts[3]}",
            $"v1.{parts[1]}.{Expiry.AddHours(1).ToUnixTimeSeconds()}.{parts[3]}",
            $"v1.{parts[1]}.{parts[2]}.{Flip(parts[3])}",
            $"v2.{parts[1]}.{parts[2]}.{parts[3]}",
            $"{token}.extra",
            $"v1.{parts[1]}.{parts[2]}",
            $"v1.{parts[1]}.-1.{parts[3]}",
            $"v1.{parts[1]}.99999999999999.{parts[3]}",
            $"v1.{parts[1][..21]}*.{parts[2]}.{parts[3]}",
            $"v1.{parts[1]}.{parts[2]}.{parts[3][..21]}=",
            token + new string('A', 10),
            string.Empty,
        ];

        Assert.All(tampered, candidate => Assert.Equal(CredentialTokenResult.Invalid, codec.Decode(candidate, Now)));
        Assert.Equal(CredentialTokenResult.Invalid, codec.Decode(null, Now));
    }

    [Fact]
    public void Decode_NonCanonicalSignatureEncoding_IsInvalid()
    {
        var codec = Codec(KeyA);
        var token = codec.Encode(CredentialTokenCodec.NewCredentialId(), Expiry);
        var signature = token[(token.LastIndexOf('.') + 1)..];
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        var last = Alphabet.IndexOf(signature[^1], StringComparison.Ordinal);
        var sameBits = Alphabet[(last & ~0b1111) | ((last + 1) & 0b1111)];

        var variant = token[..^1] + sameBits;

        Assert.Equal(CredentialTokenStatus.Invalid, codec.Decode(variant, Now).Status);
    }

    [Fact]
    public void Keys_BeforeTheDevelopmentKeyIsLoaded_Throw()
    {
        var keys = new CredentialSigningKeys(
            Options.Create(new CredentialOptions()), Substitute.For<IMongoDatabase>(), TimeProvider.System, NullLogger<CredentialSigningKeys>.Instance);

        Assert.Throws<InvalidOperationException>(() => keys.Current);
        Assert.Null(keys.Previous);
    }

    [Theory]
    [InlineData(null, null, true, true)]
    [InlineData(null, null, false, false)]
    [InlineData(KeyA, null, false, true)]
    [InlineData(KeyA, KeyB, false, true)]
    [InlineData("short", null, true, false)]
    [InlineData(KeyA, "short", false, false)]
    [InlineData(null, KeyB, true, false)]
    public void Options_RequireLongKeys_AndAKeyOutsideDevelopment(string? key, string? previous, bool development, bool valid) =>
        Assert.Equal(valid, CredentialOptions.IsValid(new CredentialOptions { SigningKey = key, SigningKeyPrevious = previous }, development));

    internal static CredentialTokenCodec Codec(string key, string? previous = null) => new(new CredentialSigningKeys(
        Options.Create(new CredentialOptions { SigningKey = key, SigningKeyPrevious = previous }),
        Substitute.For<IMongoDatabase>(),
        TimeProvider.System,
        NullLogger<CredentialSigningKeys>.Instance));

    private static string Flip(string signature) => (signature[0] == 'A' ? 'B' : 'A') + signature[1..];

    [GeneratedRegex(@"^v1\.[A-Za-z0-9_-]{22}\.[0-9]{10}\.[A-Za-z0-9_-]{22}$")]
    private static partial Regex TokenFormat();
}
