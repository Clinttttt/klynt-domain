using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Inventory.Domain.Reservations;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Common.Events;

namespace Project.Api.Modules.Inventory.Database;

internal sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options)
    : EventDbContext(options, Schemas.Inventory)
{
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
}
