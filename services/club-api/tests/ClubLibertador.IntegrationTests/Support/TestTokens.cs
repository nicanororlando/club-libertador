using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>A local stand-in for the Auth0 tenant: its issuer, audience and RS256 signing key.</summary>
public static class TestTokens
{
    public const string Domain = "club-libertador-test.invalid";
    public const string Audience = "https://api.club-libertador.test";
    public const string Issuer = $"https://{Domain}/";

    public static RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "test-signing-key" };

    /// <summary>Validates tokens against the local key instead of downloading the tenant's metadata.</summary>
    public static void UseLocalSigningKey(JwtBearerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
        configuration.SigningKeys.Add(SigningKey);
        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
    }

    public static string Create(
        string subject = "auth0|member-1",
        string issuer = Issuer,
        string audience = Audience,
        DateTimeOffset? expires = null,
        SecurityKey? key = null,
        string algorithm = SecurityAlgorithms.RsaSha256)
    {
        var expiresAt = expires ?? DateTimeOffset.UtcNow.AddMinutes(5);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = subject },
            IssuedAt = expiresAt.AddMinutes(-10).UtcDateTime,
            NotBefore = expiresAt.AddMinutes(-10).UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(key ?? SigningKey, algorithm),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    /// <summary>An <c>alg: none</c> token with otherwise valid claims.</summary>
    public static string CreateWithoutSignature(string subject = "auth0|member-1")
    {
        var now = DateTimeOffset.UtcNow;
        var header = JsonSerializer.Serialize(new { alg = "none", typ = "JWT" });
        var payload = JsonSerializer.Serialize(new
        {
            iss = Issuer,
            aud = Audience,
            sub = subject,
            iat = now.ToUnixTimeSeconds(),
            nbf = now.ToUnixTimeSeconds(),
            exp = now.AddMinutes(5).ToUnixTimeSeconds(),
        });
        return $"{Base64UrlEncoder.Encode(header)}.{Base64UrlEncoder.Encode(payload)}.";
    }
}
