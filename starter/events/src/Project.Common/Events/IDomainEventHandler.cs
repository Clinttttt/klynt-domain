using Project.Common.Domain;

namespace Project.Common.Events;

public interface IDomainEventHandler
{
    Task<Result> Handle(DomainEvent domainEvent, CancellationToken cancellationToken);
}

public interface IDomainEventHandler<in TEvent> : IDomainEventHandler
    where TEvent : DomainEvent
{
    Task<Result> Handle(TEvent domainEvent, CancellationToken cancellationToken);

    Task<Result> IDomainEventHandler.Handle(DomainEvent domainEvent, CancellationToken cancellationToken) =>
        Handle((TEvent)domainEvent, cancellationToken);
}
