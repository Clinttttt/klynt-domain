using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Domain.Stock;

namespace Project.Api.Modules.Inventory.Database;

internal static class StockItemLock
{
    public static Task<List<StockItem>> LockAsync(
        this DbSet<StockItem> stockItems, IEnumerable<Guid> productIds, CancellationToken cancellationToken)
    {
        Guid[] ids = productIds.ToArray();
        return stockItems
            .FromSql($"""
                SELECT *, xmin FROM inventory.stock_items
                WHERE product_id = ANY({ids}) ORDER BY id FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }
}
