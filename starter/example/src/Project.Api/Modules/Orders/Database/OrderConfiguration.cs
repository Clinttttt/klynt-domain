using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Database;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table => table.HasCheckConstraint(
            "ck_orders_status", "status IN ('PendingStock', 'Confirmed', 'Rejected', 'Cancelled')"));
        builder.Property(order => order.Id).ValueGeneratedNever();
        builder.Property(order => order.Status).HasConversion<string>();
        builder.Property(order => order.Total).HasPrecision(18, 2);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(order => new { order.CustomerId, order.RequestId }).IsUnique();
        builder.HasIndex(order => order.PlacedAt).HasFilter("status = 'PendingStock'");
        builder.OwnsMany(order => order.Lines, lines =>
        {
            lines.ToTable("order_lines");
            lines.WithOwner().HasForeignKey("OrderId");
            lines.HasKey("OrderId", nameof(OrderLine.ProductId));
            lines.Property(line => line.ProductId).ValueGeneratedNever();
            lines.Property(line => line.UnitPrice).HasPrecision(18, 2);
        });
    }
}
