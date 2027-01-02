using Project.Common.Domain;

namespace Project.Api.Modules.Catalog.Domain.Products;

internal sealed class Product : Entity
{
    public const int NameMaxLength = 100;
    public const decimal MaxPrice = 1_000_000m;

    private Product() { }

    public string Name { get; private set; } = "";
    public decimal Price { get; private set; }

    public static Product Create(string name, decimal price)
    {
        Product product = new() { Name = name.Trim(), Price = price };
        product.Raise(new ProductCreatedDomainEvent(product.Id));
        return product;
    }
}
