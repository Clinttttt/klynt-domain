using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Orders.Domain;

namespace Project.Api.Modules.Orders.Data;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> order)
    {
        order.Property(o => o.Id).ValueGeneratedNever();
        order.Property(o => o.Status).HasConversion<string>();
        order.ToTable(table => table.HasCheckConstraint("ck_orders_status", "status IN ('Placed', 'Cancelled')"));
        order.Property<uint>("Version").IsRowVersion();
        order.HasIndex(o => o.CustomerId);
    }
}
