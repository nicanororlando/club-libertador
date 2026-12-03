namespace ClubLibertador.Api.Infrastructure.Outbox;

public static class OutboxRegistration
{
    public static IServiceCollection AddClubOutbox(this IServiceCollection services)
    {
        services.AddSingleton<IOutbox, MongoOutbox>();
        services.AddSingleton<OutboxDispatcher>();
        services.AddHostedService<OutboxBackgroundService>();
        services.AddSingleton<OutboxBacklog>();
        services.AddHostedService<OutboxBacklogService>();
        return services;
    }

    /// <summary>Subscribes <typeparamref name="THandler"/> (scoped) to <typeparamref name="TEvent"/> outbox messages.</summary>
    public static IServiceCollection AddEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IDomainEvent
        where THandler : class, IEventHandler<TEvent>
    {
        services.AddScoped<THandler>();
        services.AddSingleton(new OutboxSubscription(
            typeof(TEvent),
            typeof(THandler),
            (handler, domainEvent, cancellationToken) =>
                ((THandler)handler).HandleAsync((TEvent)domainEvent, cancellationToken)));
        return services;
    }
}
