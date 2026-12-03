using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Billing.Features.Webhooks;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Billing;

/// <summary>The billing module: Mercado Pago subscriptions, payments and webhooks. Other modules use only its <c>Public</c> namespace.</summary>
public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddMercadoPago(configuration);
        services.AddSingleton<IIndexDefinitions, BillingIndexes>();
        services.AddSingleton<IBillingSubscriptionsRepository, BillingSubscriptionsRepository>();
        services.AddSingleton<IBillingPaymentsRepository, BillingPaymentsRepository>();
        services.AddSingleton<IBillingEventsRepository, BillingEventsRepository>();
        services.AddSingleton<BillingMetrics>();
        services.AddSingleton<BillingService>();
        services.AddSingleton<IValidator<CheckoutRequest>, CheckoutRequestValidator>();
        services.AddSingleton<IValidator<PauseRequest>, PauseRequestValidator>();

        services.AddSingleton<WebhookIntake>();
        services.AddEventHandler<MercadoPagoNotificationReceived, MercadoPagoNotificationHandler>();

        services.AddSingleton<BillingJobs>();
        services.AddHostedService<BillingJobsHostedService>();

        services.AddSingleton<IPersonalDataSource, BillingPersonalDataSource>();
        services.AddSingleton<IRetentionJob, BillingRetentionJob>();
        services.AddSingleton<ISeedContributor, BillingRetentionSeedContributor>();
        services.AddSingleton<ISeedContributor, BillingSeedContributor>();
        return services;
    }

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapSubscriptionEndpoints().MapWebhookEndpoints();
        if (app.ServiceProvider.GetRequiredService<IOptions<MercadoPagoOptions>>().Value.IsFake)
        {
            app.MapDevMercadoPagoEndpoints();
        }

        return app;
    }
}
