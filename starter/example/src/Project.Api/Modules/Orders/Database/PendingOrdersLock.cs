using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Database;

internal static class PendingOrdersLock
{
    public static Task<List<Order>> LockPendingAsync(
        this DbSet<Order> orders, DateTimeOffset placedBefore, CancellationToken cancellationToken) =>
        orders
            .FromSql($"""
                SELECT *, xmin FROM orders.orders
                WHERE status = 'PendingStock' AND placed_at < {placedBefore}
                ORDER BY id LIMIT 100 FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
}
