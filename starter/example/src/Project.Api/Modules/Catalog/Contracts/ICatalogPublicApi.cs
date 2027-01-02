namespace Project.Api.Modules.Catalog.Contracts;

internal sealed record ProductContract(Guid Id, string Name, decimal Price);

internal interface ICatalogPublicApi
{
    Task<IReadOnlyList<ProductContract>> GetProductsAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);
}
