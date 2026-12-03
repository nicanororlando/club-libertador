using System.Diagnostics.CodeAnalysis;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Outbox;

/// <summary>A fact published by a module; stored in the outbox and handled by other modules.</summary>
#pragma warning disable CA1040 // Marker interface: restricts IOutbox and IEventHandler to domain events.
public interface IDomainEvent;
#pragma warning restore CA1040

/// <summary>Handles one event type; must be idempotent because delivery is at least once.</summary>
[SuppressMessage("Naming", "CA1711", Justification = "Domain event handler, not a .NET event delegate.")]
public interface IEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

/// <summary>Writes events in the caller's MongoDB transaction; <c>OutboxDispatcher</c> delivers them afterwards.</summary>
public interface IOutbox
{
    Task AddAsync<TEvent>(TEvent domainEvent, IClientSessionHandle session, CancellationToken cancellationToken)
        where TEvent : IDomainEvent;
}
