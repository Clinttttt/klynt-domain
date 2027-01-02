using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Reservations;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Api.Modules.Orders.Contracts;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Api.Modules.Inventory.Features.Reservations;

internal sealed record ReleaseOrderStockCommand(Guid OrderId);

internal sealed class ReleaseOrderStockCommandHandler(InventoryDbContext db)
{
    public Task<Result> Handle(ReleaseOrderStockCommand command, CancellationToken cancellationToken) =>
        db.InTransactionAsync(() => ReleaseAsync(command, cancellationToken), cancellationToken);

    private async Task<Result> ReleaseAsync(ReleaseOrderStockCommand command, CancellationToken cancellationToken)
    {
        StockReservation? reservation = await db.StockReservations
            .SingleOrDefaultAsync(r => r.OrderId == command.OrderId, cancellationToken);
        if (reservation is null)
        {
            db.StockReservations.Add(StockReservation.CancelledBeforeReserved(command.OrderId));
        }
        else
        {
            List<StockItem> stockItems =
                await db.StockItems.LockAsync(reservation.Lines.Select(line => line.ProductId), cancellationToken);
            reservation.Release(stockItems);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class OrderCancelledIntegrationEventHandler(ReleaseOrderStockCommandHandler handler)
    : IIntegrationEventHandler<OrderCancelledIntegrationEvent>
{
    public Task<Result> Handle(OrderCancelledIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        handler.Handle(new ReleaseOrderStockCommand(integrationEvent.OrderId), cancellationToken);
}
