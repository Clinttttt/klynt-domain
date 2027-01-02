using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Contracts;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Reservations;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Api.Modules.Orders.Contracts;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.EventBus;
using Project.Common.Outbox;

namespace Project.Api.Modules.Inventory.Features.Reservations;

internal sealed record ReserveOrderStockCommand(Guid OrderId, IReadOnlyCollection<StockReservationLine> Lines);

internal sealed class ReserveOrderStockCommandHandler(InventoryDbContext db)
{
    public Task<Result> Handle(ReserveOrderStockCommand command, CancellationToken cancellationToken) =>
        db.InTransactionAsync(() => ReserveAsync(command, cancellationToken), cancellationToken);

    private async Task<Result> ReserveAsync(ReserveOrderStockCommand command, CancellationToken cancellationToken)
    {
        if (await db.StockReservations.AnyAsync(r => r.OrderId == command.OrderId, cancellationToken))
        {
            return Result.Success();
        }

        List<StockItem> stockItems =
            await db.StockItems.LockAsync(command.Lines.Select(line => line.ProductId), cancellationToken);
        Result<StockReservation> reserved = StockReservation.Reserve(command.OrderId, command.Lines, stockItems);
        if (!reserved.IsSuccess)
        {
            return reserved;
        }

        db.StockReservations.Add(reserved.Value!);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class OrderPlacedIntegrationEventHandler(ReserveOrderStockCommandHandler handler)
    : IIntegrationEventHandler<OrderPlacedIntegrationEvent>
{
    public Task<Result> Handle(OrderPlacedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        StockReservationLine[] lines = integrationEvent.Lines
            .Select(line => new StockReservationLine(line.ProductId, line.Quantity)).ToArray();
        return handler.Handle(new ReserveOrderStockCommand(integrationEvent.OrderId, lines), cancellationToken);
    }
}

internal sealed class OrderStockReservedDomainEventHandler(IEventBus eventBus)
    : IDomainEventHandler<OrderStockReservedDomainEvent>
{
    public Task<Result> Handle(OrderStockReservedDomainEvent domainEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(
            new OrderStockReservedIntegrationEvent(domainEvent.Id, domainEvent.OrderId), cancellationToken);
}

internal sealed class OrderStockRejectedDomainEventHandler(IEventBus eventBus)
    : IDomainEventHandler<OrderStockRejectedDomainEvent>
{
    public Task<Result> Handle(OrderStockRejectedDomainEvent domainEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(
            new OrderStockRejectedIntegrationEvent(domainEvent.Id, domainEvent.OrderId), cancellationToken);
}
