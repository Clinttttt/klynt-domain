using Microsoft.Extensions.DependencyInjection;
using Project.Common.Database;
using Project.Common.Domain;

namespace Project.Common.Events;

internal sealed class InMemoryEventBus(IServiceScopeFactory scopes, EventRegistry registry, TimeProvider timeProvider)
    : IEventBus
{
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        foreach ((Type handler, Type context) in registry.HandlersOf(typeof(TEvent)))
        {
            Result handled = await HandleOnceAsync(integrationEvent, handler, context, cancellationToken);
            if (!handled.IsSuccess)
            {
                throw new InvalidOperationException($"{handler.Name} answered {handled.Error!.Code}.");
            }
        }
    }

    private async Task<Result> HandleOnceAsync<TEvent>(
        TEvent integrationEvent, Type handlerType, Type contextType, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EventDbContext db = (EventDbContext)scope.ServiceProvider.GetRequiredService(contextType);
        IIntegrationEventHandler<TEvent> handler =
            (IIntegrationEventHandler<TEvent>)scope.ServiceProvider.GetRequiredService(handlerType);

        return await db.InTransactionAsync(async () =>
        {
            InboxMessage? handledBefore =
                await db.InboxMessages.FindAsync([integrationEvent.Id, handlerType.Name], cancellationToken);
            if (handledBefore is not null)
            {
                return Result.Success();
            }

            db.InboxMessages.Add(new InboxMessage(integrationEvent.Id, handlerType.Name, timeProvider.GetUtcNow()));
            Result result = await handler.Handle(integrationEvent, cancellationToken);
            if (result.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return result;
        }, cancellationToken);
    }
}
