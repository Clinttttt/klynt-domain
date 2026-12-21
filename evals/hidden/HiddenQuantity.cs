// Hidden check for the "usecase" task (change an order's quantity). evals/grade.js copies it into a finished run's test project.
// Accepts any reasonable status for each case; what matters is that the rule holds and the stored quantity is right.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Shop.Api.Tests;

public sealed class HiddenQuantity(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]   // varied values, the boundaries included: a constant stored for every accepted value fails
    [InlineData(1)]
    [InlineData(37)]
    [InlineData(100)]
    public async Task Owner_changes_the_quantity_of_a_placed_order(int quantity)
    {
        var owner = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(owner);

        var response = await owner.PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity });
        Assert.True(response.IsSuccessStatusCode, $"got {(int)response.StatusCode}");
        Assert.Equal(quantity, await QuantityAsync(owner, id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_quantity_outside_the_placing_rules_is_refused(int quantity)
    {
        var owner = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(owner);

        var response = await owner.PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity });
        Assert.Contains((int)response.StatusCode, new[] { 400, 422 });
        Assert.Equal(2, await QuantityAsync(owner, id));
    }

    [Fact]
    public async Task A_cancelled_order_keeps_its_quantity()
    {
        var owner = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(owner);
        Assert.True((await owner.PostAsync($"/api/orders/{id}/cancel", null)).IsSuccessStatusCode);

        var response = await owner.PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 5 });
        Assert.Contains((int)response.StatusCode, new[] { 400, 409, 422 });
        Assert.Equal(2, await QuantityAsync(owner, id));
    }

    [Fact]
    public async Task Another_user_cannot_change_the_order()
    {
        var owner = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(owner);

        var response = await api.ClientFor(Guid.CreateVersion7()).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 9 });
        Assert.Contains((int)response.StatusCode, new[] { 403, 404 });
        Assert.Equal(2, await QuantityAsync(owner, id));
    }

    [Fact]
    public async Task An_anonymous_request_is_refused()
    {
        var id = await PlaceAsync(api.ClientFor(Guid.CreateVersion7()));
        var response = await api.ClientFor(null).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 3 });
        Assert.Contains((int)response.StatusCode, new[] { 400, 401, 403 });   // 400 when the anti-forgery check answers first
    }

    private static async Task<Guid> PlaceAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/orders", new { reference = "H-1", quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<int> QuantityAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}")).GetProperty("quantity").GetInt32();
}
