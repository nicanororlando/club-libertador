using System.Net;
using System.Security.Cryptography;
using ClubLibertador.Api.Common;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.IdentityModel.Tokens;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class JwtAuthenticationTests(JwtApiFactory factory) : IClassFixture<JwtApiFactory>
{
    private static readonly Uri ProtectedRoute = new("/api/v1/anything", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> ForgedTokens => new()
    {
        { "alg none", TestTokens.CreateWithoutSignature() },
        { "wrong issuer", TestTokens.Create(issuer: "https://attacker.invalid/") },
        { "wrong audience", TestTokens.Create(audience: "https://other-api.invalid") },
        { "expired", TestTokens.Create(expires: DateTimeOffset.UtcNow.AddMinutes(-2)) },
        { "unknown signing key", TestTokens.Create(key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "attacker" }) },
        { "HS256", TestTokens.Create(key: new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64)), algorithm: SecurityAlgorithms.HmacSha256) },
        { "malformed", "not.a.jwt" },
    };

    [Theory]
    [MemberData(nameof(ForgedTokens))]
    public async Task Request_WithForgedToken_Returns401Envelope(string scenario, string token)
    {
        var response = await factory.CreateClientWithToken(token).GetAsync(ProtectedRoute, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        Assert.False(string.IsNullOrEmpty(scenario));
    }

    [Fact]
    public async Task Request_WithoutToken_Returns401Envelope()
    {
        var response = await factory.CreateClient().GetAsync(ProtectedRoute, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        HttpAssert.HasSecurityHeaders(response);
    }

    [Fact]
    public async Task Request_WithValidToken_PassesAuthentication()
    {
        var response = await factory.CreateClientWithToken(TestTokens.Create()).GetAsync(ProtectedRoute, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }
}
