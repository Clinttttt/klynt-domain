using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Catalog.Domain.Products;

namespace Project.Api.Modules.Catalog.Database;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", table => table.HasCheckConstraint("ck_products_price", "price > 0"));
        builder.Property(product => product.Id).ValueGeneratedNever();
        builder.Property(product => product.Name).HasMaxLength(Product.NameMaxLength);
        builder.Property(product => product.Price).HasPrecision(18, 2);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(product => product.Name);
    }
}
