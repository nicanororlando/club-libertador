using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Http.Resilience;

namespace ClubLibertador.Api.Infrastructure.Http;

public static class HttpRegistration
{
    public static IServiceCollection AddClubHttp(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JsonOptions>(o => JsonDefaults.Apply(o.SerializerOptions));
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();
        services.AddHttpContextAccessor();
        services.AddTransient<CorrelationIdHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<BusinessTime>();

        services.AddOptions<OriginOptions>()
            .Configure(o =>
            {
                o.SharedSecret = ConfigurationAliases.Get(configuration, "Origin:SharedSecret", "ORIGIN_SHARED_SECRET");
                o.SharedSecretPrevious =
                    ConfigurationAliases.Get(configuration, "Origin:SharedSecretPrevious", "ORIGIN_SHARED_SECRET_PREVIOUS");
            })
            .Validate(
                o => string.IsNullOrEmpty(o.SharedSecretPrevious) || !string.IsNullOrEmpty(o.SharedSecret),
                "Origin:SharedSecretPrevious needs Origin:SharedSecret.")
            .Validate<IHostEnvironment>(
                (o, environment) => environment.IsDevelopment() || !string.IsNullOrEmpty(o.SharedSecret),
                "ORIGIN_SHARED_SECRET (Origin:SharedSecret) is required outside Development: without it requests that bypass the edge are "
                + "served and every caller shares one rate-limit partition.")
            .ValidateOnStart();

        services.AddOptions<AppOptions>()
            .Configure(o => o.PublicUrl = ConfigurationAliases.Get(configuration, "App:PublicUrl", "APP_PUBLIC_URL"))
            .Validate(AppOptions.IsValid, "App:PublicUrl must be an absolute http(s) URL.")
            .ValidateOnStart();
        return services;
    }

    /// <summary>The standard outbound pipeline for a typed client: correlation id and the resilience handler (no retries of unsafe methods).</summary>
    public static IHttpClientBuilder AddClubDefaults(this IHttpClientBuilder builder)
    {
        builder.AddHttpMessageHandler<CorrelationIdHandler>();
        builder.AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());
        return builder;
    }

    /// <summary>
    /// correlation id → security headers → origin secret → exception handler → request guard
    /// → authentication → member resolution → authorization → rate limiting → endpoints.
    /// </summary>
    public static WebApplication UseClubPipeline(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<OriginSecretMiddleware>();
        app.UseExceptionHandler();
        app.UseMiddleware<RequestGuardMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<MemberResolutionMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<RateLimitingMiddleware>();
        return app;
    }

    /// <summary>Unknown <c>/api</c> routes answer the error envelope (after authentication, so anonymous callers get 401).</summary>
    public static IEndpointRouteBuilder MapApiFallback(this IEndpointRouteBuilder app)
    {
        app.MapFallback("/api/{**path}", () => TypedResults.NotFound(
                ApiErrors.Single(ErrorCodes.NotFound, "The resource was not found.")))
            .ExcludeFromDescription();
        return app;
    }
}
