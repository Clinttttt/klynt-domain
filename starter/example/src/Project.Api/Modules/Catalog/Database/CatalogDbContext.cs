using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Catalog.Domain.Products;
using Project.Common.Database;

namespace Project.Api.Modules.Catalog.Database;

internal sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options)
    : EventDbContext(options, Schemas.Catalog)
{
    public DbSet<Product> Products => Set<Product>();
}
