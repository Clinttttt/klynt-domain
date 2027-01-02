using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Users.Contracts;
using Project.IntegrationTests.Common;

namespace Project.IntegrationTests;

public sealed class Shop(ApiFactory api)
{
    public HttpClient Admin { get; } = api.ClientFor(Guid.CreateVersion7(), Roles.Admin);

    public async Task<Guid> ProductAsync(int stock, decimal price = 2.50m, string name = "Pen")
    {
        Guid id = await IdAsync(await Admin.PostAsJsonAsync("/api/products", new { name, price }));
        await api.WaitForEventsAsync();
        if (stock > 0)
        {
            HttpResponseMessage restocked =
                await Admin.PostAsJsonAsync("/api/inventory/restock", new { productId = id, quantity = stock });
            Assert.Equal(HttpStatusCode.NoContent, restocked.StatusCode);
        }

        return id;
    }

    public async Task<(int OnHand, int Reserved)> StockAsync(Guid productId)
    {
        JsonElement stock = await Admin.GetFromJsonAsync<JsonElement>($"/api/inventory/{productId}");
        return (stock.GetProperty("onHand").GetInt32(), stock.GetProperty("reserved").GetInt32());
    }

    public async Task<Guid> StoreWaitingOrderAsync(Guid customerId, int minutesAgo = 1)
    {
        Guid id = Guid.CreateVersion7();
        DateTimeOffset placedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
        await using AsyncServiceScope scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.ExecuteSqlAsync($"""
            INSERT INTO orders.orders (id, customer_id, request_id, status, total, placed_at)
            VALUES ({id}, {customerId}, {Guid.NewGuid()}, 'PendingStock', 1, {placedAt})
            """);
        return id;
    }

    public static Task<HttpResponseMessage> OrderAsync(
        HttpClient client, Guid productId, int quantity, Guid? requestId = null) =>
        client.PostAsJsonAsync("/api/orders", new
        {
            requestId = requestId ?? Guid.NewGuid(),
            items = new[] { new { productId, quantity } },
        });

    public static async Task<Guid> PlaceAsync(HttpClient client, Guid productId, int quantity) =>
        await IdAsync(await OrderAsync(client, productId, quantity));

    public static async Task<string?> StatusAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}")).GetProperty("status").GetString();

    public static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    public static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
