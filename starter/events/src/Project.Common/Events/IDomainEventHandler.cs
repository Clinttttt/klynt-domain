using Project.Common.Domain;

namespace Project.Common.Events;

public interface IDomainEventHandler
{
    Task Handle(DomainEvent domainEvent, CancellationToken cancellationToken);
}

public interface IDomainEventHandler<in TEvent> : IDomainEventHandler
    where TEvent : DomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);

    Task IDomainEventHandler.Handle(DomainEvent domainEvent, CancellationToken cancellationToken) =>
        Handle((TEvent)domainEvent, cancellationToken);
}
