using System.ComponentModel.DataAnnotations;
using ClubLibertador.Api.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ClubLibertador.Api.Infrastructure.Auth;

public sealed class Auth0Options
{
    /// <summary><c>AUTH0_DOMAIN</c>, for example <c>club-libertador.us.auth0.com</c>.</summary>
    [Required]
    [RegularExpression("^[A-Za-z0-9.-]+$")]
    public string Domain { get; set; } = string.Empty;

    /// <summary><c>AUTH0_AUDIENCE</c>: the API identifier.</summary>
    [Required]
    public string Audience { get; set; } = string.Empty;
}

public static class AuthRegistration
{
    public const string SubjectClaim = "sub";

    public static IServiceCollection AddClubAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Auth0Options>()
            .Configure(o =>
            {
                o.Domain = ConfigurationAliases.Get(configuration, "Auth0:Domain", "AUTH0_DOMAIN") ?? string.Empty;
                o.Audience = ConfigurationAliases.Get(configuration, "Auth0:Audience", "AUTH0_AUDIENCE") ?? string.Empty;
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<Auth0Options>>((jwt, auth0) => ConfigureJwt(jwt, auth0.Value));

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddClubPolicies();
        services.AddSingleton<IAuthorizationHandler, AccessHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, EnvelopeAuthorizationResultHandler>();
        services.AddSingleton<AuthMetrics>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        return services;
    }

    internal static void ConfigureJwt(JwtBearerOptions jwt, Auth0Options auth0)
    {
        jwt.Authority = $"https://{auth0.Domain}/";
        jwt.Audience = auth0.Audience;
        jwt.MapInboundClaims = false;
        jwt.IncludeErrorDetails = false;
        jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
        jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
        jwt.TokenValidationParameters.NameClaimType = SubjectClaim;
    }
}

/// <summary>Writes the error envelope for 401 and 403 decided by the authorization middleware (403 with the policy's failure code).</summary>
internal sealed class EnvelopeAuthorizationResultHandler(AuthMetrics metrics) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        if (authorizeResult.Challenged)
        {
            await ForEachSchemeAsync(policy, scheme => context.ChallengeAsync(scheme));
            var (challengeCode, challengeDescription) = AuthChallenge.Get(context) ?? (ErrorCodes.Unauthorized, "A valid access token is required.");
            metrics.Denied(challengeCode);
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status401Unauthorized,
                ApiErrors.Single(challengeCode, challengeDescription));
            return;
        }

        if (authorizeResult.Forbidden)
        {
            await ForEachSchemeAsync(policy, scheme => context.ForbidAsync(scheme));
            var reason = authorizeResult.AuthorizationFailure?.FailureReasons.OfType<AccessFailureReason>().FirstOrDefault();
            var code = reason?.Message ?? ErrorCodes.Forbidden;
            metrics.Denied(code);
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                ApiErrors.Single(code, reason?.Description ?? AccessCodes.Describe(code)));
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }

    internal static string FailureCode(AuthorizationFailure? failure) =>
        failure?.FailureReasons.OfType<AccessFailureReason>().FirstOrDefault()?.Message ?? ErrorCodes.Forbidden;

    private static async Task ForEachSchemeAsync(AuthorizationPolicy policy, Func<string?, Task> action)
    {
        if (policy.AuthenticationSchemes.Count == 0)
        {
            await action(null);
            return;
        }

        foreach (var scheme in policy.AuthenticationSchemes)
        {
            await action(scheme);
        }
    }
}
