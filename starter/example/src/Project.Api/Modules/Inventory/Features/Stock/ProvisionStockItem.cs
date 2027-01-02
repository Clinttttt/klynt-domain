using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Catalog.Contracts;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Api.Modules.Inventory.Features.Stock;

internal sealed record ProvisionStockItemCommand(Guid ProductId);

internal sealed class ProvisionStockItemCommandHandler(InventoryDbContext db)
{
    public async Task<Result> Handle(ProvisionStockItemCommand command, CancellationToken cancellationToken)
    {
        if (!await db.StockItems.AnyAsync(item => item.ProductId == command.ProductId, cancellationToken))
        {
            db.StockItems.Add(StockItem.Provision(command.ProductId));
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

internal sealed class ProductCreatedIntegrationEventHandler(ProvisionStockItemCommandHandler handler)
    : IIntegrationEventHandler<ProductCreatedIntegrationEvent>
{
    public Task<Result> Handle(ProductCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        handler.Handle(new ProvisionStockItemCommand(integrationEvent.ProductId), cancellationToken);
}
