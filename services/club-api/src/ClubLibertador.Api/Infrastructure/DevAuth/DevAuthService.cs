using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Common;
using Microsoft.AspNetCore.Identity;

namespace ClubLibertador.Api.Infrastructure.DevAuth;

internal static class DevAuthErrorCodes
{
    public const string EmailTaken = "email_taken";
    public const string InvalidCredentials = "invalid_credentials";
    public const string NoSession = "no_session";
}

/// <summary>A started session: the access token for the body and the cookie value for <c>__Host-club-dev-session</c>.</summary>
internal sealed record DevSignIn(DevAccessToken Token, string SessionCookie);

/// <summary>Sign-up, sign-in, silent renewal and sign-out of the local identity provider (DEC-010).</summary>
internal sealed partial class DevAuthService(
    DevIdentityStore store,
    DevTokenIssuer tokens,
    IPasswordHasher<DevIdentityDocument> hasher,
    TimeProvider timeProvider,
    ILogger<DevAuthService> logger)
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);
    private const int MaxCookieLength = 128;

    public async Task<DevSignIn> SignUpAsync(DevSignUpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var identity = await CreateIdentityAsync(request.Email!, request.Name!, request.Password!, cancellationToken)
            ?? throw new ConflictException(DevAuthErrorCodes.EmailTaken, "An account with this email already exists.");
        LogSignedUp(logger, identity.Sub);
        return await StartSessionAsync(identity, cancellationToken);
    }

    /// <summary>Creates a local account; <c>null</c> when the email is taken.</summary>
    public async Task<DevIdentityDocument?> CreateIdentityAsync(string email, string name, string password, CancellationToken cancellationToken)
    {
        var identity = new DevIdentityDocument
        {
            Sub = $"dev|{Guid.NewGuid()}",
            Email = email.Trim(),
            EmailLower = DevIdentityDocument.EmailKey(email),
            Name = name.Trim(),
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
        };
        identity.PasswordHash = hasher.HashPassword(identity, password);
        return await store.TryInsertAsync(identity, cancellationToken) ? identity : null;
    }

    public async Task<DevSignIn> SignInAsync(DevSignInRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var identity = await store.FindByEmailAsync(request.Email!, cancellationToken);
        if (identity is null || hasher.VerifyHashedPassword(identity, identity.PasswordHash, request.Password!) == PasswordVerificationResult.Failed)
        {
            throw new UnauthorizedException(DevAuthErrorCodes.InvalidCredentials, "The email or the password is wrong.");
        }

        return await StartSessionAsync(identity, cancellationToken);
    }

    /// <summary>A new access token for the session behind the cookie.</summary>
    public async Task<DevAccessToken> RenewAsync(string? sessionCookie, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var session = IsWellFormed(sessionCookie)
            ? await store.FindSessionAsync(SessionId(sessionCookie!), now, cancellationToken)
            : null;
        var identity = session is null ? null : await store.FindBySubAsync(session.Sub, cancellationToken);
        return identity is null
            ? throw new UnauthorizedException(DevAuthErrorCodes.NoSession, "There is no active session.")
            : tokens.Issue(identity);
    }

    public Task SignOutAsync(string? sessionCookie, CancellationToken cancellationToken) =>
        IsWellFormed(sessionCookie) ? store.DeleteSessionAsync(SessionId(sessionCookie!), cancellationToken) : Task.CompletedTask;

    internal static string SessionId(string sessionCookie) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sessionCookie)));

    private static bool IsWellFormed(string? sessionCookie) => sessionCookie is { Length: > 0 and <= MaxCookieLength };

    private async Task<DevSignIn> StartSessionAsync(DevIdentityDocument identity, CancellationToken cancellationToken)
    {
        var cookie = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        await store.InsertSessionAsync(
            new DevAuthSessionDocument
            {
                Id = SessionId(cookie),
                Sub = identity.Sub,
                ExpiresAt = (timeProvider.GetUtcNow() + SessionLifetime).UtcDateTime,
            },
            cancellationToken);
        return new DevSignIn(tokens.Issue(identity), cookie);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Local identity created; Subject={Subject}")]
    private static partial void LogSignedUp(ILogger logger, string subject);
}
