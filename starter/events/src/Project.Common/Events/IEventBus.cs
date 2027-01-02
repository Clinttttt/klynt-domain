using Project.Common.Domain;

namespace Project.Common.Events;

public abstract record IntegrationEvent(Guid Id);

public interface IEventBus
{
    Task<Result> PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent;
}
