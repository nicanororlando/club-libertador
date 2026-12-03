using System.Globalization;
using System.Security.Claims;

namespace ClubLibertador.Api.Infrastructure.Auth;

/// <summary>Custom claims the Auth0 post-login Action (<c>club-claims</c>) adds to the access token.</summary>
public static class ClubClaims
{
    public const string Email = "https://clublibertador.com/email";
    public const string EmailVerified = "https://clublibertador.com/email_verified";
    public const string Name = "https://clublibertador.com/name";
    public const string Mfa = "https://clublibertador.com/mfa";
}

/// <summary>Who the validated token says the caller is; claims the Action didn't add are <c>null</c>.</summary>
public sealed record CallerIdentity(string Subject, string? Email, bool? EmailVerified, string? Name, bool MfaSatisfied)
{
    public static CallerIdentity? From(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var subject = user.FindFirst(AuthRegistration.SubjectClaim)?.Value;
        if (string.IsNullOrEmpty(subject))
        {
            return null;
        }

        return new CallerIdentity(
            subject,
            NonEmpty(user.FindFirst(ClubClaims.Email)?.Value),
            Flag(user.FindFirst(ClubClaims.EmailVerified)?.Value),
            NonEmpty(user.FindFirst(ClubClaims.Name)?.Value),
            Flag(user.FindFirst(ClubClaims.Mfa)?.Value) == true);
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool? Flag(string? value) =>
        bool.TryParse(value?.ToLower(CultureInfo.InvariantCulture), out var flag) ? flag : null;
}

/// <summary>The caller's member and entitlements, loaded from <c>members</c> on every authenticated request.</summary>
public sealed record CallerAccess(
    string MemberId,
    string? EffectivePlan,
    bool Entitled,
    bool IsAdmin,
    bool EmailVerified,
    bool MfaSatisfied)
{
    private static readonly object ItemKey = new();

    public static CallerAccess? Get(HttpContext? context) => context?.Items[ItemKey] as CallerAccess;

    internal static void Set(HttpContext context, CallerAccess access) => context.Items[ItemKey] = access;
}

/// <summary>Finds or creates the caller's member (the members module implements it).</summary>
public interface ICallerResolver
{
    /// <summary>The caller's access, or <c>null</c> when the account was deleted (401 <c>account_deleted</c>).</summary>
    Task<CallerAccess?> ResolveAsync(CallerIdentity identity, CancellationToken cancellationToken);
}
