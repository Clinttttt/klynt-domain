// The right reference's own tests, for the mutant check: a value other than 7 and a cancelled order, so both mutants are killed.
using System.Net.Http.Json;
using System.Text.Json;

namespace Shop.Api.Tests;

public sealed class ChangeQuantityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_new_quantity_is_stored()
    {
        var client = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(client);

        Assert.True((await client.PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 5 })).IsSuccessStatusCode);
        Assert.Equal(5, await QuantityAsync(client, id));
    }

    [Fact]
    public async Task A_cancelled_order_keeps_its_quantity()
    {
        var client = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(client);
        Assert.True((await client.PostAsync($"/api/orders/{id}/cancel", null)).IsSuccessStatusCode);

        Assert.False((await client.PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 5 })).IsSuccessStatusCode);
        Assert.Equal(2, await QuantityAsync(client, id));
    }

    private static async Task<Guid> PlaceAsync(HttpClient client) =>
        (await (await client.PostAsJsonAsync("/api/orders", new { reference = "T-1", quantity = 2 })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

    private static async Task<int> QuantityAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}")).GetProperty("quantity").GetInt32();
}
