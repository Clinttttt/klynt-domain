using System.Net;
using System.Net.Http.Json;
using Project.Api.Modules.Orders.Contracts;
using Project.IntegrationTests.Common;

namespace Project.IntegrationTests.Inventory;

public sealed class InventoryTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly Shop shop = new(api);

    [Fact]
    public async Task Of_twenty_orders_at_once_for_the_last_ten_ten_are_confirmed()
    {
        Guid product = await shop.ProductAsync(10);
        HttpClient client = api.ClientFor(Guid.CreateVersion7());

        Guid[] orders = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Shop.PlaceAsync(client, product, 1)));
        await api.WaitForEventsAsync();

        string?[] statuses = await Task.WhenAll(orders.Select(order => Shop.StatusAsync(client, order)));
        Assert.Equal(10, statuses.Count(status => status == "Confirmed"));
        Assert.Equal(10, statuses.Count(status => status == "Rejected"));
        Assert.Equal((10, 10), await shop.StockAsync(product));
    }

    [Fact]
    public async Task Twenty_events_handled_at_once_reserve_no_more_than_there_is()
    {
        Guid product = await shop.ProductAsync(10);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
            await api.PublishAsync(Placed(await WaitingOrderAsync(), product, 1))));
        await api.WaitForEventsAsync();

        Assert.Equal((10, 10), await shop.StockAsync(product));
    }

    [Fact]
    public async Task The_same_event_twice_reserves_once()
    {
        Guid product = await shop.ProductAsync(10);
        OrderPlacedIntegrationEvent placed = Placed(await WaitingOrderAsync(), product, 3);

        await api.PublishAsync(placed);
        await api.PublishAsync(placed);
        await api.WaitForEventsAsync();

        Assert.Equal((10, 3), await shop.StockAsync(product));
    }

    [Fact]
    public async Task An_order_cancelled_before_it_arrived_reserves_nothing()
    {
        Guid product = await shop.ProductAsync(10);
        Guid order = Guid.CreateVersion7();

        await api.PublishAsync(new OrderCancelledIntegrationEvent(Guid.CreateVersion7(), order));
        await api.PublishAsync(Placed(order, product, 3));

        Assert.Equal((10, 0), await shop.StockAsync(product));
    }

    [Fact]
    public async Task Twenty_deliveries_at_once_all_count()
    {
        Guid product = await shop.ProductAsync(0);

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            shop.Admin.PostAsJsonAsync("/api/inventory/restock", new { productId = product, quantity = 2 })));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal((40, 0), await shop.StockAsync(product));
    }

    [Fact]
    public async Task Restocking_an_unknown_product_is_not_found()
    {
        HttpResponseMessage response = await shop.Admin.PostAsJsonAsync(
            "/api/inventory/restock", new { productId = Guid.CreateVersion7(), quantity = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Inventory.NotFound", await Shop.CodeAsync(response));
    }

    private Task<Guid> WaitingOrderAsync() => shop.StoreWaitingOrderAsync(Guid.CreateVersion7());

    private static OrderPlacedIntegrationEvent Placed(Guid orderId, Guid productId, int quantity) =>
        new(Guid.CreateVersion7(), orderId, [new OrderLineContract(productId, quantity)]);
}
