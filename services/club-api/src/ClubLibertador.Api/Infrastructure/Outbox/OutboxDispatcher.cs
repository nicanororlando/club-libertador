using System.Diagnostics.Metrics;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace ClubLibertador.Api.Infrastructure.Outbox;

/// <summary>
/// Delivers pending outbox messages to every registered handler, recording completion per handler.
/// A failing handler is retried with exponential backoff and given up after <see cref="MaxAttempts"/>.
/// Each handler's outcome is written only if the handler is still at the attempt this dispatcher read, so a dispatcher that lost the
/// job lock mid-pass can't overwrite another's outcome or count an attempt twice.
/// </summary>
internal sealed partial class OutboxDispatcher
{
    public const int MaxAttempts = 10;
    public const int BatchSize = 50;
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);
    private static readonly UpdateDefinitionBuilder<OutboxMessage> Update = Builders<OutboxMessage>.Update;

    private readonly IMongoCollection<OutboxMessage> _messages;
    private readonly OutboxSubscription[] _subscriptions;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxDispatcher> _logger;
    private readonly Counter<long> _failures;

    public OutboxDispatcher(
        IMongoDatabase database,
        IEnumerable<OutboxSubscription> subscriptions,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ClubApiMeter meter,
        ILogger<OutboxDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(meter);
        _messages = database.GetCollection<OutboxMessage>(InfrastructureCollections.Outbox);
        _subscriptions = [.. subscriptions];
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
        _failures = meter.Meter.CreateCounter<long>("club_api.outbox.handler_failures", description: "Outbox handlers that gave up");
    }

    /// <summary>Processes one batch of due messages; returns how many were processed.</summary>
    public Task<int> DispatchPendingAsync(CancellationToken cancellationToken) =>
        DispatchPendingAsync(renewLease: null, cancellationToken);

    /// <summary>
    /// Processes one batch of due messages, calling <paramref name="renewLease"/> before each one and stopping the pass when it
    /// returns <c>false</c> (another instance took the job lock); returns how many were processed.
    /// </summary>
    public async Task<int> DispatchPendingAsync(Func<CancellationToken, Task<bool>>? renewLease, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var due = await _messages
            .Find(m => m.CompletedAt == null && m.FailedAt == null && m.NextAttemptAt <= now)
            .SortBy(m => m.OccurredAt)
            .Limit(BatchSize)
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var message in due)
        {
            if (renewLease is not null && !await renewLease(cancellationToken))
            {
                LogLeaseLost(_logger, processed, due.Count);
                break;
            }

            await DispatchAsync(message, cancellationToken);
            processed++;
        }

        return processed;
    }

    internal static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, Math.Pow(2, attempts)));

    private async Task DispatchAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        foreach (var state in message.Handlers.Where(h => h.IsPending))
        {
            if (!await InvokeAsync(message, state, cancellationToken))
            {
                LogStaleWrite(_logger, message.PublicId, message.Type, state.Name);
                return;
            }
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var pending = message.Handlers.Where(h => h.IsPending).ToList();
        var update = message.Handlers.All(h => h.CompletedAt is not null)
            ? Update.Set(m => m.CompletedAt, now)
            : pending.Count == 0
                ? Update.Set(m => m.FailedAt, now)
                : Update.Set(m => m.NextAttemptAt, now + Backoff(pending.Min(h => h.Attempts)));

        await _messages.UpdateOneAsync(
            m => m.Id == message.Id && m.CompletedAt == null && m.FailedAt == null, update, cancellationToken: cancellationToken);
    }

    /// <summary>Runs one handler and records the outcome; <c>false</c> when another dispatcher recorded this attempt first.</summary>
    private async Task<bool> InvokeAsync(OutboxMessage message, OutboxHandlerState state, CancellationToken cancellationToken)
    {
        var expectedAttempts = state.Attempts;
        var subscription = Array.Find(
            _subscriptions, s => s.EventTypeName == message.Type && s.HandlerName == state.Name);
        try
        {
            if (subscription is null)
            {
                throw new InvalidOperationException("The handler is no longer registered.");
            }

            var domainEvent = BsonSerializer.Deserialize(message.Payload, subscription.EventType);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService(subscription.HandlerType);
            await subscription.InvokeAsync(handler, domainEvent, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return await RecordFailureAsync(message, state, handlerMissing: subscription is null, exception, cancellationToken);
        }

        state.CompletedAt = _timeProvider.GetUtcNow().UtcDateTime;
        return await RecordAsync(
            message.Id, state.Name, expectedAttempts, Update.Set(m => m.Handlers.FirstMatchingElement().CompletedAt, state.CompletedAt), cancellationToken);
    }

    private async Task<bool> RecordFailureAsync(
        OutboxMessage message, OutboxHandlerState state, bool handlerMissing, Exception exception, CancellationToken cancellationToken)
    {
        var expectedAttempts = state.Attempts;
        state.Attempts++;
        state.LastError = exception.GetType().Name;
        var update = Update.Inc(m => m.Handlers.FirstMatchingElement().Attempts, 1)
            .Set(m => m.Handlers.FirstMatchingElement().LastError, state.LastError);
        if (handlerMissing || state.Attempts >= MaxAttempts)
        {
            state.FailedAt = _timeProvider.GetUtcNow().UtcDateTime;
            update = update.Set(m => m.Handlers.FirstMatchingElement().FailedAt, state.FailedAt);
        }

        if (!await RecordAsync(message.Id, state.Name, expectedAttempts, update, cancellationToken))
        {
            return false;
        }

        if (state.FailedAt is not null)
        {
            _failures.Add(1, new KeyValuePair<string, object?>("event.type", message.Type));
            LogGaveUp(_logger, exception, message.PublicId, message.Type, state.Name, state.Attempts);
        }
        else
        {
            LogRetry(_logger, exception, message.PublicId, message.Type, state.Name, state.Attempts);
        }

        return true;
    }

    /// <summary>
    /// Applies <paramref name="update"/> to the handler only if it is still pending at <paramref name="expectedAttempts"/>,
    /// so two dispatchers can't overwrite each other's outcome or count one attempt twice.
    /// </summary>
    private async Task<bool> RecordAsync(
        ObjectId messageId, string handlerName, int expectedAttempts, UpdateDefinition<OutboxMessage> update, CancellationToken cancellationToken)
    {
        var filter = Builders<OutboxMessage>.Filter.Eq(m => m.Id, messageId)
            & Builders<OutboxMessage>.Filter.ElemMatch(
                m => m.Handlers,
                h => h.Name == handlerName && h.Attempts == expectedAttempts && h.CompletedAt == null && h.FailedAt == null);
        var result = await _messages.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Outbox handler failed, will retry; MessageId={MessageId} Type={EventType} Handler={Handler} Attempts={Attempts}")]
    private static partial void LogRetry(ILogger logger, Exception exception, string messageId, string eventType, string handler, int attempts);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Outbox handler gave up; MessageId={MessageId} Type={EventType} Handler={Handler} Attempts={Attempts}")]
    private static partial void LogGaveUp(ILogger logger, Exception exception, string messageId, string eventType, string handler, int attempts);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Outbox handler outcome already recorded by another dispatcher; MessageId={MessageId} Type={EventType} Handler={Handler}")]
    private static partial void LogStaleWrite(ILogger logger, string messageId, string eventType, string handler);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox job lock lost; pass stopped after {Processed} of {Due} messages")]
    private static partial void LogLeaseLost(ILogger logger, int processed, int due);
}
