using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Infrastructure.DevAuth;

public sealed record DevSignUpRequest(string? Email, string? Password, string? Name);

public sealed record DevSignInRequest(string? Email, string? Password);

internal static class DevAuthLimits
{
    public const int EmailMaxLength = 254;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;
    public const int NameMaxLength = 80;
}

internal sealed class DevSignUpRequestValidator : AbstractValidator<DevSignUpRequest>
{
    public DevSignUpRequestValidator()
    {
        RuleFor(r => r.Email).NotEmpty().MaximumLength(DevAuthLimits.EmailMaxLength).EmailAddress();
        RuleFor(r => r.Password).NotEmpty().Length(DevAuthLimits.PasswordMinLength, DevAuthLimits.PasswordMaxLength);
        RuleFor(r => r.Name)
            .Must(name => name?.Trim().Length is > 0 and <= DevAuthLimits.NameMaxLength)
            .WithMessage($"The name must have 1 to {DevAuthLimits.NameMaxLength} characters.");
    }
}

internal sealed class DevSignInRequestValidator : AbstractValidator<DevSignInRequest>
{
    public DevSignInRequestValidator()
    {
        RuleFor(r => r.Email).NotEmpty().MaximumLength(DevAuthLimits.EmailMaxLength);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(DevAuthLimits.PasswordMaxLength);
    }
}

/// <summary>
/// <c>/api/dev-auth/*</c>: the local identity provider's anonymous routes, mapped only when <c>DevAuth:Enabled</c> (Development), excluded
/// from the OpenAPI contract, rate limited (<c>sensitive</c>; silent renewal <c>dev-auth-session</c>, 60 per minute) and guarded by the <c>Origin</c> check because they use a cookie.
/// </summary>
internal static class DevAuthEndpoints
{
    public const string Prefix = "/api/dev-auth";
    public const string SignUpPath = Prefix + "/sign-up";
    public const string SignInPath = Prefix + "/sign-in";
    public const string SessionPath = Prefix + "/session";
    public const string SignOutPath = Prefix + "/sign-out";
    public const string CookieName = "__Host-club-dev-session";

    public static IEndpointRouteBuilder MapDevAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Prefix)
            .WithTags("Local identity provider")
            .ExcludeFromDescription()
            .AllowAnonymous()
            .RequireSameOrigin();

        group.MapPost("/sign-up", SignUpAsync).WithName("devAuthSignUp").Validate<DevSignUpRequest>().RequireRateLimit(RateLimitPolicies.Sensitive);
        group.MapPost("/sign-in", SignInAsync).WithName("devAuthSignIn").Validate<DevSignInRequest>().RequireRateLimit(RateLimitPolicies.Sensitive);
        group.MapPost("/session", RenewAsync).WithName("devAuthSession").RequireRateLimit(RateLimitPolicies.DevAuthSession);
        group.MapPost("/sign-out", SignOutAsync).WithName("devAuthSignOut").RequireRateLimit(RateLimitPolicies.Sensitive);
        return app;
    }

    private static async Task<Created<ApiResponse<DevAccessToken>>> SignUpAsync(
        DevSignUpRequest request, DevAuthService service, HttpResponse response, CancellationToken cancellationToken)
    {
        var signIn = await service.SignUpAsync(request, cancellationToken);
        response.Cookies.Append(CookieName, signIn.SessionCookie, CookieOptions(DevAuthService.SessionLifetime));
        return TypedResults.Created((string?)null, ApiResponse.Of(signIn.Token));
    }

    private static async Task<Ok<ApiResponse<DevAccessToken>>> SignInAsync(
        DevSignInRequest request, DevAuthService service, HttpResponse response, CancellationToken cancellationToken)
    {
        var signIn = await service.SignInAsync(request, cancellationToken);
        response.Cookies.Append(CookieName, signIn.SessionCookie, CookieOptions(DevAuthService.SessionLifetime));
        return TypedResults.Ok(ApiResponse.Of(signIn.Token));
    }

    private static async Task<Ok<ApiResponse<DevAccessToken>>> RenewAsync(
        HttpRequest request, DevAuthService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.RenewAsync(request.Cookies[CookieName], cancellationToken)));

    private static async Task<NoContent> SignOutAsync(
        HttpRequest request, HttpResponse response, DevAuthService service, CancellationToken cancellationToken)
    {
        await service.SignOutAsync(request.Cookies[CookieName], cancellationToken);
        response.Cookies.Delete(CookieName, CookieOptions(maxAge: null));
        return TypedResults.NoContent();
    }

    /// <summary>Host-only (<c>__Host-</c>), HttpOnly, Secure (browsers accept it on http://localhost), SameSite=Strict, Path=/.</summary>
    private static CookieOptions CookieOptions(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        MaxAge = maxAge,
    };
}
