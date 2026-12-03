using ClubLibertador.Api.Infrastructure.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Outbox;

internal sealed class MongoOutbox(
    IMongoDatabase database,
    IEnumerable<OutboxSubscription> subscriptions,
    TimeProvider timeProvider) : IOutbox
{
    private readonly IMongoCollection<OutboxMessage> _messages =
        database.GetCollection<OutboxMessage>(InfrastructureCollections.Outbox);

    private readonly OutboxSubscription[] _subscriptions = [.. subscriptions];

    public Task AddAsync<TEvent>(TEvent domainEvent, IClientSessionHandle session, CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        ArgumentNullException.ThrowIfNull(session);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var handlers = _subscriptions
            .Where(s => s.EventType == typeof(TEvent))
            .Select(s => new OutboxHandlerState { Name = s.HandlerName })
            .ToList();

        var message = new OutboxMessage
        {
            PublicId = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
            Type = OutboxEventTypes.NameOf(typeof(TEvent)),
            Payload = domainEvent.ToBsonDocument(),
            OccurredAt = now,
            Handlers = handlers,
            NextAttemptAt = now,
            CompletedAt = handlers.Count == 0 ? now : null,
        };

        return _messages.InsertOneAsync(session, message, cancellationToken: cancellationToken);
    }
}
