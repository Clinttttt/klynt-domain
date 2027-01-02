using Microsoft.Extensions.DependencyInjection;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.Inbox;

namespace Project.Common.EventBus;

internal sealed class InMemoryEventBus(IServiceScopeFactory scopes, EventRegistry registry, TimeProvider timeProvider)
    : IEventBus
{
    public async Task<Result> PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        foreach ((Type handler, Type context) in registry.HandlersOf(typeof(TEvent)))
        {
            Result handled = await HandleOnceAsync(integrationEvent, handler, context, cancellationToken);
            if (!handled.IsSuccess)
            {
                return handled.Error! with { Message = $"{handled.Error.Message} ({handler.FullName})" };
            }
        }

        return Result.Success();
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
                await db.InboxMessages.FindAsync([integrationEvent.Id, handlerType.FullName!], cancellationToken);
            if (handledBefore is not null)
            {
                return Result.Success();
            }

            db.InboxMessages.Add(
                new InboxMessage(integrationEvent.Id, handlerType.FullName!, timeProvider.GetUtcNow()));
            Result result = await handler.Handle(integrationEvent, cancellationToken);
            if (result.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return result;
        }, cancellationToken);
    }
}
