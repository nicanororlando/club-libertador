using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed record SomethingHappened(string Key, int Number) : IDomainEvent;

public sealed class HandlerLog
{
    public ConcurrentQueue<(string Handler, SomethingHappened Event)> Calls { get; } = new();

    /// <summary>Keys whose events make <see cref="FlakyHandler"/> fail this many more times.</summary>
    public ConcurrentDictionary<string, int> FailuresLeft { get; } = new();

    public Lock Gate { get; } = new();

    public TaskCompletionSource<SomethingHappened> FirstCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int CountFor(string handler, string key) => Calls.Count(c => c.Handler == handler && c.Event.Key == key);
}

public sealed class RecordingHandler(HandlerLog log) : IEventHandler<SomethingHappened>
{
    public Task HandleAsync(SomethingHappened domainEvent, CancellationToken cancellationToken)
    {
        log.Calls.Enqueue((nameof(RecordingHandler), domainEvent));
        log.FirstCall.TrySetResult(domainEvent);
        return Task.CompletedTask;
    }
}

public sealed class FlakyHandler(HandlerLog log) : IEventHandler<SomethingHappened>
{
    public Task HandleAsync(SomethingHappened domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        log.Calls.Enqueue((nameof(FlakyHandler), domainEvent));
        lock (log.Gate)
        {
            if (log.FailuresLeft.TryGetValue(domainEvent.Key, out var left) && left > 0)
            {
                log.FailuresLeft[domainEvent.Key] = left == int.MaxValue ? left : left - 1;
                throw new InvalidOperationException("downstream failure");
            }
        }

        return Task.CompletedTask;
    }
}

public sealed record RaceHappened(string Key) : IDomainEvent;

/// <summary>Per-key steps <see cref="RaceHandler"/> runs on each call (with the call number), to stage races between dispatchers.</summary>
public sealed class RaceScript
{
    public ConcurrentQueue<string> Calls { get; } = new();

    public ConcurrentDictionary<string, Func<int, Task>> Steps { get; } = new();

    public int CountFor(string key) => Calls.Count(k => k == key);
}

public sealed class RaceHandler(RaceScript script) : IEventHandler<RaceHappened>
{
    public async Task HandleAsync(RaceHappened domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        script.Calls.Enqueue(domainEvent.Key);
        if (script.Steps.TryGetValue(domainEvent.Key, out var step))
        {
            await step(script.CountFor(domainEvent.Key));
        }
    }
}

public class OutboxFactory : ApiFactory
{
    public OutboxFactory()
    {
        WithServices(services => services
            .AddSingleton(Log)
            .AddSingleton(Race)
            .AddEventHandler<SomethingHappened, RecordingHandler>()
            .AddEventHandler<SomethingHappened, FlakyHandler>()
            .AddEventHandler<RaceHappened, RaceHandler>());
    }

    public HandlerLog Log { get; } = new();

    public RaceScript Race { get; } = new();
}

public sealed class ManualOutboxFactory : OutboxFactory
{
    public ManualOutboxFactory()
    {
        WithoutHostedService<OutboxBackgroundService>();
        WithoutHostedService<OutboxBacklogService>();
    }
}

public sealed class OutboxTests(ManualOutboxFactory factory) : IClassFixture<ManualOutboxFactory>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private OutboxDispatcher Dispatcher => factory.Services.GetRequiredService<OutboxDispatcher>();

    private IMongoCollection<BsonDocument> Messages => factory.Database.GetCollection<BsonDocument>("outbox");

    public async ValueTask InitializeAsync()
    {
        await Messages.DeleteManyAsync(FilterDefinition<BsonDocument>.Empty, Ct);
        await factory.Database.GetCollection<BsonDocument>("jobLocks").DeleteManyAsync(FilterDefinition<BsonDocument>.Empty, Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Add_InCommittedTransaction_IsDeliveredToEveryHandlerOnce()
    {
        var key = NewKey();
        await AddAsync(new SomethingHappened(key, 7));

        await Dispatcher.DispatchPendingAsync(Ct);
        await Dispatcher.DispatchPendingAsync(Ct);

        Assert.Equal(1, factory.Log.CountFor(nameof(RecordingHandler), key));
        Assert.Equal(1, factory.Log.CountFor(nameof(FlakyHandler), key));
        Assert.Contains(factory.Log.Calls, c => c.Event == new SomethingHappened(key, 7));
        var message = await Messages.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        Assert.Equal(nameof(SomethingHappened), message["type"].AsString);
        Assert.False(message["completedAt"].IsBsonNull);
        Assert.All(message["handlers"].AsBsonArray, h => Assert.False(h["completedAt"].IsBsonNull));
    }

    [Fact]
    public async Task Add_InAbortedTransaction_IsNotStored()
    {
        var unitOfWork = factory.Services.GetRequiredService<IMongoUnitOfWork>();
        var outbox = factory.Services.GetRequiredService<IOutbox>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.RunAsync(
            async session =>
            {
                await outbox.AddAsync(new SomethingHappened(NewKey(), 1), session, Ct);
                throw new InvalidOperationException("business rule");
            },
            Ct));

        Assert.Equal(0, await Messages.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
    }

    [Fact]
    public async Task FailingHandler_IsRetriedAfterBackoff_WithoutRepeatingTheOthers()
    {
        var key = NewKey();
        factory.Log.FailuresLeft[key] = 1;
        await AddAsync(new SomethingHappened(key, 1));

        await Dispatcher.DispatchPendingAsync(Ct);
        var afterFailure = await Messages.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        var flaky = afterFailure["handlers"].AsBsonArray.Single(h => h["name"].AsString.EndsWith(nameof(FlakyHandler), StringComparison.Ordinal));
        Assert.Equal(1, flaky["attempts"].AsInt32);
        Assert.Equal(nameof(InvalidOperationException), flaky["lastError"].AsString);
        Assert.Equal(0, await Dispatcher.DispatchPendingAsync(Ct));

        factory.Time.Advance(OutboxDispatcher.Backoff(1));
        Assert.Equal(1, await Dispatcher.DispatchPendingAsync(Ct));

        Assert.Equal(1, factory.Log.CountFor(nameof(RecordingHandler), key));
        Assert.Equal(2, factory.Log.CountFor(nameof(FlakyHandler), key));
        var completed = await Messages.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        Assert.False(completed["completedAt"].IsBsonNull);
    }

    [Fact]
    public async Task FailingHandler_GivesUpAfterMaxAttempts()
    {
        var key = NewKey();
        factory.Log.FailuresLeft[key] = int.MaxValue;
        await AddAsync(new SomethingHappened(key, 1));

        for (var i = 0; i < OutboxDispatcher.MaxAttempts; i++)
        {
            await Dispatcher.DispatchPendingAsync(Ct);
            factory.Time.Advance(TimeSpan.FromMinutes(10));
        }

        Assert.Equal(0, await Dispatcher.DispatchPendingAsync(Ct));
        Assert.Equal(OutboxDispatcher.MaxAttempts, factory.Log.CountFor(nameof(FlakyHandler), key));
        var message = await Messages.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        Assert.False(message["failedAt"].IsBsonNull);
        Assert.True(message["completedAt"].IsBsonNull);
    }

    [Fact]
    public async Task BackgroundPass_LongerThanTheLease_KeepsTheLockSoAnotherInstanceCantTakeTheSameMessage()
    {
        var (first, second) = (NewKey(), NewKey());
        await AddAsync(new RaceHappened(first));
        factory.Time.Advance(TimeSpan.FromMilliseconds(1));
        await AddAsync(new RaceHappened(second));
        var (instance, otherInstance) = (Instance(), Instance());
        factory.Race.Steps[first] = _ =>
        {
            factory.Time.Advance(OutboxBackgroundService.Lease + TimeSpan.FromSeconds(1));
            return Task.CompletedTask;
        };
        factory.Race.Steps[second] = call => call == 1 ? otherInstance.RunOnceAsync(Ct) : Task.CompletedTask;

        await instance.RunOnceAsync(Ct);

        Assert.Equal(1, factory.Race.CountFor(first));
        Assert.Equal(1, factory.Race.CountFor(second));
        Assert.Equal(0, await Messages.CountDocumentsAsync(new BsonDocument("completedAt", BsonNull.Value), cancellationToken: Ct));
    }

    [Fact]
    public async Task Dispatch_OutcomeRecordedByAnotherDispatcherMeanwhile_RejectsTheStaleWrite()
    {
        var key = NewKey();
        await AddAsync(new RaceHappened(key));
        factory.Race.Steps[key] = async call =>
        {
            if (call == 1)
            {
                await Dispatcher.DispatchPendingAsync(Ct);
                throw new InvalidOperationException("this dispatcher's attempt fails after the other one succeeded");
            }
        };

        await Dispatcher.DispatchPendingAsync(Ct);

        Assert.Equal(2, factory.Race.CountFor(key));
        var message = await Messages.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        var handler = message["handlers"].AsBsonArray.Single().AsBsonDocument;
        Assert.False(handler["completedAt"].IsBsonNull);
        Assert.Equal(0, handler["attempts"].AsInt32);
        Assert.True(handler["lastError"].IsBsonNull);
        Assert.False(message["completedAt"].IsBsonNull);
    }

    [Fact]
    public async Task Backlog_ReportsTheLastSampledCountOfPendingMessages()
    {
        var backlog = factory.Services.GetRequiredService<OutboxBacklog>();
        var meter = factory.Services.GetRequiredService<ClubApiMeter>().Meter;
        var observed = new List<long>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, meter) && instrument.Name == OutboxBacklog.InstrumentName)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => observed.Add(value));
        listener.Start();
        foreach (var number in Enumerable.Range(1, 4))
        {
            await AddAsync(new SomethingHappened(NewKey(), number));
        }

        var ids = await Messages.Find(FilterDefinition<BsonDocument>.Empty).Project(m => m["_id"]).ToListAsync(Ct);
        var now = factory.Time.GetUtcNow().UtcDateTime;
        await Messages.UpdateOneAsync(new BsonDocument("_id", ids[0]), new BsonDocument("$set", new BsonDocument("completedAt", now)), cancellationToken: Ct);
        await Messages.UpdateOneAsync(new BsonDocument("_id", ids[1]), new BsonDocument("$set", new BsonDocument("failedAt", now)), cancellationToken: Ct);

        await backlog.SampleAsync(Ct);
        listener.RecordObservableInstruments();
        await AddAsync(new SomethingHappened(NewKey(), 5));
        listener.RecordObservableInstruments();
        await backlog.SampleAsync(Ct);
        listener.RecordObservableInstruments();

        Assert.Equal([2, 2, 3], observed);
    }

    private OutboxBackgroundService Instance() =>
        new(Dispatcher, new MongoJobLock(factory.Database, factory.Time), factory.Time, NullLogger<OutboxBackgroundService>.Instance);

    private async Task AddAsync<TEvent>(TEvent domainEvent)
        where TEvent : IDomainEvent
    {
        var unitOfWork = factory.Services.GetRequiredService<IMongoUnitOfWork>();
        var outbox = factory.Services.GetRequiredService<IOutbox>();
        await unitOfWork.RunAsync(session => outbox.AddAsync(domainEvent, session, Ct), Ct);
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");
}

public sealed class OutboxBackgroundServiceTests(OutboxFactory factory) : IClassFixture<OutboxFactory>
{
    [Fact]
    public async Task BackgroundService_OnEachPollTick_DispatchesPendingMessages()
    {
        var ct = TestContext.Current.CancellationToken;
        var unitOfWork = factory.Services.GetRequiredService<IMongoUnitOfWork>();
        var outbox = factory.Services.GetRequiredService<IOutbox>();
        await unitOfWork.RunAsync(session => outbox.AddAsync(new SomethingHappened("tick", 1), session, ct), ct);

        // The service's timer starts asynchronously with the host, so keep ticking until it has picked the message up.
        for (var tick = 0; tick < 50 && !factory.Log.FirstCall.Task.IsCompleted; tick++)
        {
            factory.Time.Advance(OutboxBackgroundService.PollInterval);
            await Task.WhenAny(factory.Log.FirstCall.Task, WaitBriefly(ct));
        }

        Assert.True(factory.Log.FirstCall.Task.IsCompleted, "The background service didn't dispatch the message.");
        Assert.Equal("tick", (await factory.Log.FirstCall.Task).Key);
    }

    private static async Task WaitBriefly(CancellationToken cancellationToken)
    {
        try
        {
            await new TaskCompletionSource().Task.WaitAsync(TimeSpan.FromMilliseconds(200), cancellationToken);
        }
        catch (TimeoutException)
        {
        }
    }
}
