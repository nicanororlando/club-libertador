using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Media;

namespace ClubLibertador.Api.Infrastructure.Substitutes;

/// <summary>
/// The local development substitutes (DEC-010): settings that replace third-party services on a laptop. They are allowed only in the
/// <c>Development</c> environment and only where nothing marks a deployed container (<see cref="DeploymentMarker"/>); startup fails
/// anywhere else, so a substitute can never run in n2a or prod, even if the environment name were set to <c>Development</c> there.
/// </summary>
public static class DevSubstitutes
{
    public const string DevAuthKey = "DevAuth:Enabled";
    public const string MercadoPagoModeKey = "MercadoPago:Mode";
    public const string MediaModeKey = "Media:Mode";
    public const string FakeMercadoPago = "Fake";
    public const string LocalMedia = "Local";
    public const string DeploymentEnvironmentVariable = "DEPLOYMENT_ENVIRONMENT";
    public const string LocalDeployment = "local";

    /// <summary>The substitutes the configuration enables, as <c>key=value</c>.</summary>
    public static IReadOnlyList<string> Active(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var active = new List<string>();
        if (configuration.GetValue<bool>(DevAuthKey))
        {
            active.Add($"{DevAuthKey}=true");
        }

        if (string.Equals(configuration[MercadoPagoModeKey], FakeMercadoPago, StringComparison.OrdinalIgnoreCase))
        {
            active.Add($"{MercadoPagoModeKey}={FakeMercadoPago}");
        }

        if (string.Equals(configuration[MediaModeKey], LocalMedia, StringComparison.OrdinalIgnoreCase))
        {
            active.Add($"{MediaModeKey}={LocalMedia}");
        }

        return active;
    }

    /// <summary>
    /// What says this process is a deployed container, which Terraform sets on every one (<c>infra/envs/*/main.tf</c>): a
    /// <c>DEPLOYMENT_ENVIRONMENT</c> other than <c>local</c>, or the edge's origin secret. <c>null</c> on a developer's machine.
    /// </summary>
    public static string? DeploymentMarker(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var deployment = configuration[DeploymentEnvironmentVariable]?.Trim();
        if (!string.IsNullOrEmpty(deployment) && !string.Equals(deployment, LocalDeployment, StringComparison.OrdinalIgnoreCase))
        {
            return $"{DeploymentEnvironmentVariable}={deployment}";
        }

        var originSecret = ConfigurationAliases.Get(configuration, "Origin:SharedSecret", "ORIGIN_SHARED_SECRET");
        return string.IsNullOrEmpty(originSecret) ? null : "ORIGIN_SHARED_SECRET is set";
    }

    /// <summary>The active substitutes; throws when any is enabled outside <c>Development</c> or on a deployed container.</summary>
    public static IReadOnlyList<string> EnsureAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var active = Active(configuration);
        if (active.Count == 0)
        {
            return active;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"Local development substitutes ({string.Join(", ", active)}) are enabled in the '{environment.EnvironmentName}' "
                + "environment; they are allowed only in Development (DEC-010).");
        }

        if (DeploymentMarker(configuration) is { } marker)
        {
            throw new InvalidOperationException(
                $"Local development substitutes ({string.Join(", ", active)}) are enabled on a deployed container ({marker}); they are "
                + "allowed only in Development on a developer's machine (DEC-010).");
        }

        return active;
    }

    /// <summary>Checks the substitutes, logs the active ones at startup, and registers each enabled one.</summary>
    public static IServiceCollection AddClubDevSubstitutes(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var active = EnsureAllowed(configuration, environment);
        if (active.Count == 0)
        {
            return services;
        }

        services.AddHostedService(provider => new DevSubstitutesWarning(active, provider.GetRequiredService<ILogger<DevSubstitutesWarning>>()));
        if (configuration.GetValue<bool>(DevAuthKey))
        {
            services.AddClubDevAuth(configuration);
        }

        return services;
    }

    /// <summary>Maps the enabled substitutes' endpoints (excluded from the OpenAPI contract).</summary>
    public static IEndpointRouteBuilder MapDevSubstituteEndpoints(this IEndpointRouteBuilder app, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.GetValue<bool>(DevAuthKey))
        {
            app.MapDevAuthEndpoints();
        }

        if (string.Equals(configuration[MediaModeKey], LocalMedia, StringComparison.OrdinalIgnoreCase))
        {
            app.MapLocalMediaEndpoints();
        }

        return app;
    }
}

/// <summary>One warning at startup listing the active substitutes, so they are never mistaken for the real integrations.</summary>
internal sealed partial class DevSubstitutesWarning(IReadOnlyList<string> active, ILogger<DevSubstitutesWarning> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        LogActive(logger, string.Join(", ", active));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Local development substitutes active: {Substitutes}. They replace third-party services and must never run outside Development")]
    private static partial void LogActive(ILogger logger, string substitutes);
}
