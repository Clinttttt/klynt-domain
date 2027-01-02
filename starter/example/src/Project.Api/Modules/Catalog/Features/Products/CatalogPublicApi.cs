using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Catalog.Contracts;
using Project.Api.Modules.Catalog.Database;

namespace Project.Api.Modules.Catalog.Features.Products;

internal sealed class CatalogPublicApi(CatalogDbContext db) : ICatalogPublicApi
{
    public async Task<IReadOnlyList<ProductContract>> GetProductsAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
        await db.Products.AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .Select(product => new ProductContract(product.Id, product.Name, product.Price))
            .ToListAsync(cancellationToken);
}
