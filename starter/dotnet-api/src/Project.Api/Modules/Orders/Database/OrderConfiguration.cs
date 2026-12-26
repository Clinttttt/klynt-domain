using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Database;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> order)
    {
        order.ToTable("orders", "orders", table =>
            table.HasCheckConstraint("ck_orders_status", "status IN ('Placed', 'Cancelled')"));
        order.Property(o => o.Id).ValueGeneratedNever();
        order.Property(o => o.Status).HasConversion<string>();
        order.Property<uint>("Version").IsRowVersion();
        order.HasIndex(o => o.CustomerId);
    }
}
