using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Contracts;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record RejectOrderStockCommand(Guid OrderId);

internal sealed class RejectOrderStockCommandHandler(OrdersDbContext db)
{
    public async Task<Result> Handle(RejectOrderStockCommand command, CancellationToken cancellationToken)
    {
        Order? order = await db.Orders.SingleOrDefaultAsync(o => o.Id == command.OrderId, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound(command.OrderId);
        }

        order.RejectStock();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class OrderStockRejectedIntegrationEventHandler(RejectOrderStockCommandHandler handler)
    : IIntegrationEventHandler<OrderStockRejectedIntegrationEvent>
{
    public Task<Result> Handle(
        OrderStockRejectedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        handler.Handle(new RejectOrderStockCommand(integrationEvent.OrderId), cancellationToken);
}
