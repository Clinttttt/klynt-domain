using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Inventory.Domain.Stock;

namespace Project.Api.Modules.Inventory.Database;

internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> builder)
    {
        builder.ToTable("stock_items", table =>
            table.HasCheckConstraint("ck_stock_items_reserved", "quantity_reserved BETWEEN 0 AND quantity_on_hand"));
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(item => item.ProductId).IsUnique();
    }
}
