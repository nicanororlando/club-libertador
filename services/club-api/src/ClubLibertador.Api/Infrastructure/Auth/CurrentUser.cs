namespace ClubLibertador.Api.Infrastructure.Auth;

/// <summary>
/// The caller, from the validated token and the member resolved for this request
/// (<see cref="MemberResolutionMiddleware"/>); never from headers, the query string or the body.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The Auth0 subject (<c>sub</c>), or <c>null</c> when anonymous.</summary>
    string? AuthSubject { get; }

    /// <summary>The member's public id, or <c>null</c> when no member was resolved.</summary>
    string? MemberId { get; }

    /// <summary>The plan the caller is entitled to (<c>CUSTOMER</c>, <c>BUSINESS</c>, <c>PREMIUM</c>), or <c>null</c>.</summary>
    string? EffectivePlan { get; }

    bool Entitled { get; }

    bool IsAdmin { get; }

    bool EmailVerified { get; }

    /// <summary>The token says the caller signed in with MFA.</summary>
    bool MfaSatisfied { get; }
}

internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public bool IsAuthenticated => httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public string? AuthSubject => IsAuthenticated
        ? httpContextAccessor.HttpContext!.User.FindFirst(AuthRegistration.SubjectClaim)?.Value
        : null;

    public string? MemberId => Access?.MemberId;

    public string? EffectivePlan => Access?.EffectivePlan;

    public bool Entitled => Access?.Entitled == true;

    public bool IsAdmin => Access?.IsAdmin == true;

    public bool EmailVerified => Access?.EmailVerified == true;

    public bool MfaSatisfied => Access?.MfaSatisfied == true;

    private CallerAccess? Access => IsAuthenticated ? CallerAccess.Get(httpContextAccessor.HttpContext) : null;
}
