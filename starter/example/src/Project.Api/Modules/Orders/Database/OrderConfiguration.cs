using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Database;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table =>
            table.HasCheckConstraint("ck_orders_status", "status IN ('Placed', 'Cancelled')"));
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Status).HasConversion<string>();
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(o => o.CustomerId);
    }
}
