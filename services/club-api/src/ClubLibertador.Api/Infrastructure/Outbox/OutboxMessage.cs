using MongoDB.Bson;

namespace ClubLibertador.Api.Infrastructure.Outbox;

internal sealed class OutboxMessage
{
    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public BsonDocument Payload { get; set; } = [];

    public DateTime OccurredAt { get; set; }

    public IList<OutboxHandlerState> Handlers { get; init; } = [];

    /// <summary>When the dispatcher may next try the handlers that haven't completed (backoff).</summary>
    public DateTime NextAttemptAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>Set when every pending handler gave up; such messages stay for investigation (no TTL).</summary>
    public DateTime? FailedAt { get; set; }
}

internal sealed class OutboxHandlerState
{
    public string Name { get; set; } = string.Empty;

    public DateTime? CompletedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    public DateTime? FailedAt { get; set; }

    public bool IsPending => CompletedAt is null && FailedAt is null;
}

/// <summary>One registered handler of one event type.</summary>
internal sealed class OutboxSubscription(
    Type eventType,
    Type handlerType,
    Func<object, object, CancellationToken, Task> invoke)
{
    public string EventTypeName { get; } = OutboxEventTypes.NameOf(eventType);

    public Type EventType { get; } = eventType;

    public Type HandlerType { get; } = handlerType;

    public string HandlerName { get; } = handlerType.FullName ?? handlerType.Name;

    public Task InvokeAsync(object handler, object domainEvent, CancellationToken cancellationToken) =>
        invoke(handler, domainEvent, cancellationToken);
}

internal static class OutboxEventTypes
{
    /// <summary>The stored <c>type</c>: the event's class name, so it must be unique across modules.</summary>
    public static string NameOf(Type eventType) => eventType.Name;
}
