using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Api.Modules.Users.Contracts;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Inventory.Features.Stock;

internal sealed record GetStockItemQuery(Guid ProductId);

internal sealed record StockItemResponse(Guid ProductId, int OnHand, int Reserved);

internal sealed class GetStockItemQueryHandler(InventoryDbContext db)
{
    public async Task<Result<StockItemResponse>> Handle(GetStockItemQuery query, CancellationToken cancellationToken)
    {
        StockItemResponse? stockItem = await db.StockItems.AsNoTracking()
            .Where(item => item.ProductId == query.ProductId)
            .Select(item => new StockItemResponse(item.ProductId, item.QuantityOnHand, item.QuantityReserved))
            .SingleOrDefaultAsync(cancellationToken);

        return stockItem is null ? StockItemErrors.NotFound(query.ProductId) : stockItem;
    }
}

internal sealed class GetStockItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/inventory/{productId:guid}", async (
            Guid productId,
            GetStockItemQueryHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(new GetStockItemQuery(productId), cancellationToken)).ToHttpResult())
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
}
