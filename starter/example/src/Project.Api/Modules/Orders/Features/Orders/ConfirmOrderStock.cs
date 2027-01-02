using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Contracts;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record ConfirmOrderStockCommand(Guid OrderId);

internal sealed class ConfirmOrderStockCommandHandler(OrdersDbContext db)
{
    public async Task<Result> Handle(ConfirmOrderStockCommand command, CancellationToken cancellationToken)
    {
        Order? order = await db.Orders.SingleOrDefaultAsync(o => o.Id == command.OrderId, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound(command.OrderId);
        }

        order.ConfirmStock();
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class OrderStockReservedIntegrationEventHandler(ConfirmOrderStockCommandHandler handler)
    : IIntegrationEventHandler<OrderStockReservedIntegrationEvent>
{
    public Task<Result> Handle(
        OrderStockReservedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        handler.Handle(new ConfirmOrderStockCommand(integrationEvent.OrderId), cancellationToken);
}
