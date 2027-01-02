using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Project.IntegrationTests.Catalog;

public sealed class CatalogTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly Shop shop = new(api);

    [Fact]
    public async Task Products_are_listed_by_name_one_page_at_a_time()
    {
        foreach (string name in new[] { "Cup", "Ant", "Bag" })
        {
            await shop.ProductAsync(0, 1m, name);
        }

        JsonElement page = await api.ClientFor(Guid.CreateVersion7())
            .GetFromJsonAsync<JsonElement>("/api/products?page=2&pageSize=2");

        Assert.Equal("Cup", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.False(page.GetProperty("hasNextPage").GetBoolean());
        Assert.True(page.GetProperty("hasPreviousPage").GetBoolean());
    }

    [Fact]
    public async Task Only_an_admin_creates_products()
    {
        HttpResponseMessage response = await api.ClientFor(Guid.CreateVersion7())
            .PostAsJsonAsync("/api/products", new { name = "Pen", price = 1m });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("", 1, "name")]
    [InlineData("Pen", 0, "price")]
    [InlineData("Pen", 1.001, "price")]
    public async Task Invalid_input_returns_400_for_its_field(string name, double price, string field)
    {
        HttpResponseMessage response = await shop.Admin.PostAsJsonAsync("/api/products", new { name, price });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(field, Assert.Single(errors.EnumerateObject()).Name);
    }
}
