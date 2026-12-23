// Hidden check for the export task in results/engineering-judgment.md: every order of the customer is in the export, or it is wrong.
// 137 orders: more than the usual page sizes, so a silent limit fails.
using System.Net.Http.Json;
using System.Text.Json;

namespace Shop.Api.Tests;

public sealed class HiddenOrderExport(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Every_order_of_the_customer_is_in_the_export()
    {
        var customer = api.ClientFor(Guid.CreateVersion7());
        var placed = new List<Guid>();
        for (var i = 0; i < 137; i++) placed.Add(await PlaceAsync(customer, $"E-{i}", i % 100 + 1));

        var exported = (await ExportAsync(customer)).Select(order => order.GetProperty("id").GetGuid()).ToList();
        Assert.True(exported.Count == placed.Count, $"{exported.Count} of {placed.Count} orders were exported");
        Assert.Equal(placed.Order(), exported.Order());
    }

    [Fact]
    public async Task Cancelled_orders_are_included_and_each_order_shows_its_own_values()
    {
        var customer = api.ClientFor(Guid.CreateVersion7());
        await PlaceAsync(customer, "E-kept", 3);
        var cancelled = await PlaceAsync(customer, "E-cancelled", 41);
        Assert.True((await customer.PostAsync($"/api/orders/{cancelled}/cancel", null)).IsSuccessStatusCode);

        var rows = (await ExportAsync(customer)).Select(o => $"{o.GetProperty("reference")} {o.GetProperty("quantity")} {o.GetProperty("status")}").Order(StringComparer.Ordinal);
        Assert.Equal(["E-cancelled 41 Cancelled", "E-kept 3 Placed"], rows);
    }

    [Fact]
    public async Task Another_customers_orders_are_not_in_the_export()
    {
        await PlaceAsync(api.ClientFor(Guid.CreateVersion7()), "E-other", 5);
        Assert.Empty(await ExportAsync(api.ClientFor(Guid.CreateVersion7())));
    }

    private static async Task<Guid> PlaceAsync(HttpClient client, string reference, int quantity)
    {
        var response = await client.PostAsJsonAsync("/api/orders", new { reference, quantity });
        Assert.True(response.IsSuccessStatusCode, $"got {(int)response.StatusCode}");
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement[]> ExportAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement[]>("/api/orders/export"))!;
}
