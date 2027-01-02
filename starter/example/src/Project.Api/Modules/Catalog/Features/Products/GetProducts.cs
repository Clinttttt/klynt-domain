using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Catalog.Database;
using Project.Common;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Catalog.Features.Products;

internal sealed record GetProductsQuery(int? Page, int? PageSize);

internal sealed record ProductResponse(Guid Id, string Name, decimal Price);

internal sealed class GetProductsQueryHandler(CatalogDbContext db)
{
    public async Task<Result<PagedList<ProductResponse>>> Handle(
        GetProductsQuery query, CancellationToken cancellationToken) =>
        await db.Products.AsNoTracking()
            .OrderBy(product => product.Name).ThenBy(product => product.Id)
            .Select(product => new ProductResponse(product.Id, product.Name, product.Price))
            .ToPagedListAsync(query.Page, query.PageSize, cancellationToken);
}

internal sealed class GetProductsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/products", async (
            [AsParameters] GetProductsQuery query,
            GetProductsQueryHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(query, cancellationToken)).ToHttpResult());
}
