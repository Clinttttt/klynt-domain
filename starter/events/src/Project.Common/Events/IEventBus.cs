namespace Project.Common.Events;

public abstract record IntegrationEvent(Guid Id);

public interface IEventBus
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent;
}
