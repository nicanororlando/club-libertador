using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Notifications.Features.NewPromotions;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using FluentValidation;
using Microsoft.Extensions.Http.Resilience;

namespace ClubLibertador.Api.Modules.Notifications;

/// <summary>The notifications module: Web push subscriptions and new-promotion notifications. Other modules use only its <c>Public</c> namespace.</summary>
public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<WebPushOptions>()
            .Configure(o => WebPushOptions.Configure(o, configuration))
            .Validate(
                WebPushOptions.IsValid,
                "With VAPID_PUBLIC_KEY (WebPush:PublicKey) set, VAPID_PRIVATE_KEY must be its P-256 private key and VAPID_SUBJECT a mailto: or "
                + "https: contact; WebPush:SendsPerSecond must be 1 to 1000.")
            .ValidateOnStart();

        services.AddSingleton<IIndexDefinitions, NotificationsIndexes>();
        services.AddSingleton<VapidKeyProvider>();
        services.AddSingleton<IStartupSeed>(provider => provider.GetRequiredService<VapidKeyProvider>());
        services.AddSingleton<IPushSubscriptionsRepository, PushSubscriptionsRepository>();
        services.AddSingleton<PushSubscriptionsService>();
        services.AddSingleton<IValidator<PushSubscriptionRequest>, PushSubscriptionRequestValidator>();
        services.AddSingleton<IValidator<PushUnsubscribeRequest>, PushUnsubscribeRequestValidator>();
        services.AddHttpClient<IPushSender, WebPushSender>()
            .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());

        services.AddSingleton<INotificationLogRepository, NotificationLogRepository>();
        services.AddSingleton<IPushThrottle, PushThrottle>();
        services.AddSingleton<NotificationMetrics>();
        services.AddEventHandler<PromotionPublished, PromotionPublishedHandler>();
        services.AddSingleton<IPersonalDataSource, NotificationsPersonalDataSource>();
        services.AddSingleton<IRetentionJob, NotificationsRetentionJob>();
        services.AddSingleton<ISeedContributor, NotificationsRetentionSeedContributor>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app) => app.MapPushEndpoints();
}
