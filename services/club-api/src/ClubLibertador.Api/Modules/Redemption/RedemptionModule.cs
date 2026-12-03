using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.Api.Modules.Redemption.Features.Insights;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Redemption;

/// <summary>The redemption module: Live credentials, counter devices and redemption records. Other modules use only its <c>Public</c> namespace.</summary>
public static class RedemptionModule
{
    public static IServiceCollection AddRedemptionModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CredentialOptions>()
            .Configure(o => CredentialOptions.Configure(o, configuration))
            .Validate<IHostEnvironment>(
                (o, environment) => CredentialOptions.IsValid(o, environment.IsDevelopment()),
                $"CREDENTIAL_SIGNING_KEY (Credentials:SigningKey) must have at least {CredentialOptions.MinKeyLength} characters; only "
                + "Development may leave it unset (a local key is generated). CREDENTIAL_SIGNING_KEY_PREVIOUS, when set, too.")
            .Validate<IOptions<AppOptions>>(
                (_, app) => app.Value.Origin is not null,
                "Credentials need App:PublicUrl (APP_PUBLIC_URL) for the QR link.")
            .ValidateOnStart();

        services.AddSingleton<IIndexDefinitions, CredentialsIndexes>();
        services.AddSingleton<ICredentialsRepository, CredentialsRepository>();
        services.AddSingleton<CredentialSigningKeys>();
        services.AddSingleton<IStartupSeed>(provider => provider.GetRequiredService<CredentialSigningKeys>());
        services.AddSingleton<CredentialTokenCodec>();
        services.AddSingleton<CredentialWords>();
        services.AddSingleton<CredentialMetrics>();
        services.AddSingleton<CredentialsService>();
        services.AddSingleton<ICredentialVerifier, CredentialVerifier>();
        services.AddSingleton<IPersonalDataSource, RedemptionPersonalDataSource>();

        services.AddSingleton<IIndexDefinitions, DevicesIndexes>();
        services.AddSingleton<IPairingCodesRepository, PairingCodesRepository>();
        services.AddSingleton<ICounterDevicesRepository, CounterDevicesRepository>();
        services.AddSingleton<DeviceMetrics>();
        services.AddSingleton<DevicesService>();
        services.AddSingleton<IValidator<PairDeviceRequest>, PairDeviceRequestValidator>();
        services.AddEventHandler<BusinessSuspended, BusinessSuspendedHandler>();
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, CounterDeviceAuthenticationHandler>(CounterDeviceAuth.Scheme, _ => { });
        services.AddAuthorizationBuilder()
            .AddPolicy(CounterDeviceAuth.Policy, policy => policy
                .AddAuthenticationSchemes(CounterDeviceAuth.Scheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new CounterDeviceRequirement()));
        services.AddSingleton<IAuthorizationHandler, CounterDeviceAuthorizationHandler>();

        services.AddSingleton<IIndexDefinitions, RedemptionsIndexes>();
        services.AddSingleton<IRedemptionsRepository, RedemptionsRepository>();
        services.AddSingleton<RedemptionMetrics>();
        services.AddSingleton<WordAttemptLimits>();
        services.AddSingleton<RedemptionsService>();
        services.AddSingleton<IValidator<RedemptionRequest>, RedemptionRequestValidator>();
        services.AddSingleton<ISeedContributor, RedemptionsSeedContributor>();
        services.AddSingleton<ISeedContributor, RedemptionsCapacitySeedContributor>();
        services.AddSingleton<IRetentionJob, RedemptionRetentionJob>();
        services.AddSingleton<ISeedContributor, RedemptionRetentionSeedContributor>();

        services.AddSingleton<InsightsQueries>();
        services.AddSingleton<IValidator<AdminRedemptionSearch>, AdminRedemptionSearchValidator>();
        return services;
    }

    public static IEndpointRouteBuilder MapRedemptionEndpoints(this IEndpointRouteBuilder app) => app
        .MapCredentialsEndpoints()
        .MapDevicesEndpoints()
        .MapRedemptionsEndpoints()
        .MapInsightsEndpoints();
}
