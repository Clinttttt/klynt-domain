using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Database;

namespace Project.Api.Modules.Orders.Database;

internal sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options)
    : EventDbContext(options, Schemas.Orders)
{
    public DbSet<Order> Orders => Set<Order>();
}
