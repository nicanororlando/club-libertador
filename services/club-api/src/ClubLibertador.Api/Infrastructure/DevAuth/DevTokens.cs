using System.Security.Cryptography;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.DevAuth;

/// <summary>An access token of the local identity provider and its lifetime in seconds.</summary>
public sealed record DevAccessToken(string AccessToken, int ExpiresIn);

/// <summary>
/// The local identity provider's RS256 key: loaded at startup from <c>devAuthKeys</c>, or created once (the first instance to insert
/// it wins), so restarts keep issued tokens valid.
/// </summary>
internal sealed class DevSigningKeys(IMongoDatabase database, TimeProvider timeProvider) : IStartupSeed, IDisposable
{
    private readonly IMongoCollection<DevAuthKeyDocument> _keys = database.GetCollection<DevAuthKeyDocument>(DevAuthCollections.Keys);
    private RSA? _rsa;
    private RsaSecurityKey? _key;

    public SecurityKey Key => _key ?? throw new InvalidOperationException("The local identity provider's key isn't loaded yet.");

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var stored = await FindAsync(cancellationToken) ?? await CreateAsync(cancellationToken);
        var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(stored.Pkcs8PrivateKey, out _);
        _rsa?.Dispose();
        _rsa = rsa;
        _key = new RsaSecurityKey(rsa) { KeyId = stored.KeyId };
    }

    public void Dispose() => _rsa?.Dispose();

    private async Task<DevAuthKeyDocument?> FindAsync(CancellationToken cancellationToken) =>
        await _keys.Find(k => k.Id == DevAuthKeyDocument.CurrentId).FirstOrDefaultAsync(cancellationToken);

    private async Task<DevAuthKeyDocument> CreateAsync(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var candidate = new DevAuthKeyDocument
        {
            KeyId = $"dev-{Guid.NewGuid():N}",
            Pkcs8PrivateKey = rsa.ExportPkcs8PrivateKey(),
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
        };
        try
        {
            await _keys.InsertOneAsync(candidate, cancellationToken: cancellationToken);
            return candidate;
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return await FindAsync(cancellationToken) ?? throw new InvalidOperationException("The signing key insert conflicted but none exists.", exception);
        }
    }
}

/// <summary>
/// Issues RS256 access tokens with the claims the Auth0 Action adds (<see cref="ClubClaims"/>). Local accounts count as email-verified and
/// MFA-verified, so every page, including admin ones, works locally.
/// </summary>
internal sealed class DevTokenIssuer(DevSigningKeys keys, IOptions<Auth0Options> auth0, TimeProvider timeProvider)
{
    public const string Issuer = "club-libertador-dev-idp";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly JsonWebTokenHandler _handler = new();

    public DevAccessToken Issue(DevIdentityDocument identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = auth0.Value.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            Claims = new Dictionary<string, object>
            {
                [AuthRegistration.SubjectClaim] = identity.Sub,
                [ClubClaims.Email] = identity.Email,
                [ClubClaims.EmailVerified] = true,
                [ClubClaims.Name] = identity.Name,
                [ClubClaims.Mfa] = true,
            },
            SigningCredentials = new SigningCredentials(keys.Key, SecurityAlgorithms.RsaSha256),
        });
        return new DevAccessToken(token, (int)Lifetime.TotalSeconds);
    }

    /// <summary>Validates this issuer's tokens instead of Auth0's (no metadata download); audience, lifetime and algorithm rules stay.</summary>
    internal static void UseForJwtBearer(JwtBearerOptions jwt, DevSigningKeys keys)
    {
        jwt.Authority = null;
        jwt.TokenValidationParameters.ValidIssuer = Issuer;
        jwt.TokenValidationParameters.IssuerSigningKeyResolver = (_, _, _, _) => [keys.Key];
    }
}
