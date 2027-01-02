using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Orders.Contracts;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.EventBus;
using Project.Common.Outbox;
using Project.Common.Web;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record CancelOrderCommand(Guid OrderId);

internal sealed class CancelOrderCommandHandler(OrdersDbContext db, CurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<Result> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        Order? order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == currentUser.Id, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound(command.OrderId);
        }

        Result cancelled = order.Cancel(timeProvider.GetUtcNow());
        if (!cancelled.IsSuccess)
        {
            return cancelled;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class OrderCancelledDomainEventHandler(IEventBus eventBus)
    : IDomainEventHandler<OrderCancelledDomainEvent>
{
    public Task<Result> Handle(OrderCancelledDomainEvent domainEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(
            new OrderCancelledIntegrationEvent(domainEvent.Id, domainEvent.OrderId), cancellationToken);
}

internal sealed class CancelOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel", async (
            Guid id,
            CancelOrderCommandHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(new CancelOrderCommand(id), cancellationToken)).ToHttpResult());
}
