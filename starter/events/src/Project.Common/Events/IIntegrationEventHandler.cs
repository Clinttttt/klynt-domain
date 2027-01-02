using Project.Common.Domain;

namespace Project.Common.Events;

public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IntegrationEvent
{
    Task<Result> Handle(TEvent integrationEvent, CancellationToken cancellationToken);
}
