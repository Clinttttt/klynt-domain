using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Domain;

namespace Project.Api.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> order)
    {
        order.Property(o => o.Id).ValueGeneratedNever();   // UUID v7 from BaseEntity
        order.Property(o => o.Status).HasConversion<string>();
        order.ToTable(table => table.HasCheckConstraint("ck_orders_status", "status IN ('Placed', 'Cancelled')"));
        order.HasIndex(o => o.CustomerId);
    }
}
