using Project.Api.Modules.Catalog.Domain.Products;

namespace Project.UnitTests.Catalog;

public sealed class ProductTests
{
    [Fact]
    public void A_new_product_is_told()
    {
        Product product = Product.Create(" Pen ", 2.50m);

        Assert.Equal(("Pen", 2.50m), (product.Name, product.Price));
        ProductCreatedDomainEvent created =
            Assert.IsType<ProductCreatedDomainEvent>(Assert.Single(product.GetDomainEvents()));
        Assert.Equal(product.Id, created.ProductId);
    }
}
