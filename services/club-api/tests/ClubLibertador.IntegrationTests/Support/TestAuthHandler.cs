using System.Security.Claims;
using System.Text.Encodings.Web;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>
/// Authenticates the caller named in <see cref="SubjectHeader"/>, with the Auth0 Action's claims from the other
/// headers (percent-encoded; see <see cref="TestIdentity"/>); without the subject header, no result (401 path).
/// </summary>
public sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string SubjectHeader = "X-Test-Subject";
    public const string EmailHeader = "X-Test-Email";
    public const string EmailVerifiedHeader = "X-Test-Email-Verified";
    public const string NameHeader = "X-Test-Name";
    public const string MfaHeader = "X-Test-Mfa";

    private static readonly (string Header, string Claim)[] ClaimHeaders =
    [
        (EmailHeader, ClubClaims.Email),
        (EmailVerifiedHeader, ClubClaims.EmailVerified),
        (NameHeader, ClubClaims.Name),
        (MfaHeader, ClubClaims.Mfa),
    ];

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var subject = Request.Headers[SubjectHeader].ToString();
        if (subject.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim> { new("sub", subject) };
        foreach (var (header, claim) in ClaimHeaders)
        {
            if (Request.Headers[header].ToString() is { Length: > 0 } value)
            {
                claims.Add(new Claim(claim, Uri.UnescapeDataString(value)));
            }
        }

        var identity = new ClaimsIdentity(claims, SchemeName, "sub", roleType: null);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

/// <summary>The claims a test caller's token carries; <c>null</c> leaves the claim out.</summary>
public sealed record TestIdentity(string Subject, string? Email, bool? EmailVerified = true, string? Name = null, bool Mfa = false)
{
    /// <summary>A verified member with a unique subject and email.</summary>
    public static TestIdentity NewMember(string? name = "Socio de Prueba", bool emailVerified = true, bool mfa = false)
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        return new TestIdentity($"auth0|{id}", $"{id}@example.test", emailVerified, name, mfa);
    }

    public void Apply(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        client.DefaultRequestHeaders.Add(TestAuthHandler.SubjectHeader, Subject);
        Add(client, TestAuthHandler.EmailHeader, Email);
        Add(client, TestAuthHandler.EmailVerifiedHeader, EmailVerified is { } verified ? (verified ? "true" : "false") : null);
        Add(client, TestAuthHandler.NameHeader, Name);
        Add(client, TestAuthHandler.MfaHeader, Mfa ? "true" : null);
    }

    private static void Add(HttpClient client, string header, string? value)
    {
        if (value is not null)
        {
            client.DefaultRequestHeaders.Add(header, Uri.EscapeDataString(value));
        }
    }
}
