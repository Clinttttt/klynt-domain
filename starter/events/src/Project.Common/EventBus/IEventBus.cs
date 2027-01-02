using Project.Common.Domain;

namespace Project.Common.EventBus;

public interface IEventBus
{
    Task<Result> PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent;
}
