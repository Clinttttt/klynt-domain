using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Api.Modules.Orders.Features.Orders;
using Project.IntegrationTests.Common;

namespace Project.IntegrationTests.Orders;

public sealed class OrdersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly Shop shop = new(api);

    [Fact]
    public async Task An_order_waits_for_stock_is_confirmed_and_gives_it_back_when_cancelled()
    {
        Guid product = await shop.ProductAsync(stock: 5, price: 2.50m);
        HttpClient client = api.ClientFor(Guid.CreateVersion7());
        Guid id = await Shop.PlaceAsync(client, product, 2);
        await api.WaitForEventsAsync();

        JsonElement order = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}");
        Assert.Equal("Confirmed", order.GetProperty("status").GetString());
        Assert.Equal(5.00m, order.GetProperty("total").GetDecimal());
        JsonElement line = Assert.Single(order.GetProperty("lines").EnumerateArray());
        Assert.Equal("Pen", line.GetProperty("productName").GetString());
        Assert.Equal((5, 2), await shop.StockAsync(product));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/orders/{id}/cancel", null)).StatusCode);
        await api.WaitForEventsAsync();
        Assert.Equal("Cancelled", await Shop.StatusAsync(client, id));
        Assert.Equal((5, 0), await shop.StockAsync(product));

        HttpResponseMessage again = await client.PostAsync($"/api/orders/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Orders.CannotCancel", await Shop.CodeAsync(again));
    }

    [Fact]
    public async Task An_order_for_more_than_there_is_is_rejected()
    {
        Guid product = await shop.ProductAsync(stock: 1);
        HttpClient client = api.ClientFor(Guid.CreateVersion7());

        Guid id = await Shop.PlaceAsync(client, product, 2);
        await api.WaitForEventsAsync();

        Assert.Equal("Rejected", await Shop.StatusAsync(client, id));
        Assert.Equal((1, 0), await shop.StockAsync(product));
    }

    [Fact]
    public async Task The_same_request_twice_places_one_order()
    {
        Guid product = await shop.ProductAsync(stock: 5);
        HttpClient client = api.ClientFor(Guid.CreateVersion7());
        Guid request = Guid.NewGuid();

        HttpResponseMessage[] atOnce = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => Shop.OrderAsync(client, product, 1, request)));
        Guid id = await Shop.IdAsync(await Shop.OrderAsync(client, product, 1, request));
        await api.WaitForEventsAsync();

        Assert.All(atOnce, response =>
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        JsonElement orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        Assert.Equal(id, Assert.Single(orders.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal((5, 1), await shop.StockAsync(product));
    }

    [Fact]
    public async Task An_order_without_an_answer_is_cancelled_once_after_fifteen_minutes()
    {
        Guid customer = Guid.CreateVersion7();
        Guid old = await shop.StoreWaitingOrderAsync(customer, minutesAgo: 16);
        Guid recent = await shop.StoreWaitingOrderAsync(customer, minutesAgo: 14);

        await Task.WhenAll(ExpireAsync(), ExpireAsync());
        await api.WaitForEventsAsync();

        HttpClient client = api.ClientFor(customer);
        Assert.Equal("Cancelled", await Shop.StatusAsync(client, old));
        Assert.Equal("PendingStock", await Shop.StatusAsync(client, recent));
        string content = old.ToString();
        Assert.Equal(1, await WithOrdersAsync(db => db.OutboxMessages.CountAsync(message =>
            message.Name == "orders.order-cancelled" && EF.Functions.JsonContains(
                message.Content, $$"""{"OrderId":"{{content}}"}"""))));
    }

    [Fact]
    public async Task Of_two_cancels_at_once_the_second_gets_409()
    {
        Guid customer = Guid.CreateVersion7();
        HttpClient first = api.ClientFor(customer);
        Guid id = await shop.StoreWaitingOrderAsync(customer, minutesAgo: 1);
        HttpResponseMessage? firstAnswer = null;
        BeforeChangeOf<Order> firstCancelsMeanwhile = new(async () =>
            firstAnswer = await first.PostAsync($"/api/orders/{id}/cancel", null));
        await using WebApplicationFactory<Program> app = api.With(services =>
            services.ConfigureDbContext<OrdersDbContext>(db => db.AddInterceptors(firstCancelsMeanwhile)));
        HttpClient second = app.CreateClient();
        second.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, customer.ToString());

        HttpResponseMessage secondAnswer = await second.PostAsync($"/api/orders/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.NoContent, firstAnswer?.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondAnswer.StatusCode);
        Assert.Equal("Conflict.ChangedMeanwhile", await Shop.CodeAsync(secondAnswer));
    }

    [Fact]
    public async Task Another_users_order_is_not_found_and_not_listed()
    {
        Guid id = await shop.StoreWaitingOrderAsync(Guid.CreateVersion7(), minutesAgo: 1);
        HttpClient other = api.ClientFor(Guid.CreateVersion7());

        HttpResponseMessage response = await other.GetAsync($"/api/orders/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Orders.NotFound", await Shop.CodeAsync(response));
        JsonElement orders = await other.GetFromJsonAsync<JsonElement>("/api/orders");
        Assert.Equal(0, orders.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task An_order_for_an_unknown_product_is_not_placed()
    {
        HttpClient client = api.ClientFor(Guid.CreateVersion7());

        HttpResponseMessage response = await Shop.OrderAsync(client, Guid.CreateVersion7(), 1);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Orders.ProductNotFound", await Shop.CodeAsync(response));
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_errors_per_field()
    {
        Guid product = Guid.CreateVersion7();
        object item = new { productId = product, quantity = 1 };
        HttpResponseMessage response = await api.ClientFor(Guid.CreateVersion7())
            .PostAsJsonAsync("/api/orders", new { requestId = Guid.Empty, items = new[] { item, item } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Validation.Failed", problem.GetProperty("code").GetString());
        JsonElement errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("requestId", out _));
        Assert.Equal("List each product once.", errors.GetProperty("items")[0].GetString());
    }

    [Fact]
    public async Task Malformed_json_returns_400()
    {
        using StringContent body = new("{", Encoding.UTF8, "application/json");
        HttpResponseMessage response = await api.ClientFor(Guid.CreateVersion7()).PostAsync("/api/orders", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_returns_401_problem_details()
    {
        HttpResponseMessage response = await api.ClientFor(null).GetAsync($"/api/orders/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private async Task ExpireAsync()
    {
        await using AsyncServiceScope scope = api.Services.CreateAsyncScope();
        ExpirePendingOrdersCommandHandler handler =
            scope.ServiceProvider.GetRequiredService<ExpirePendingOrdersCommandHandler>();
        Assert.True((await handler.Handle(CancellationToken.None)).IsSuccess);
    }

    private async Task<T> WithOrdersAsync<T>(Func<OrdersDbContext, Task<T>> use)
    {
        await using AsyncServiceScope scope = api.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<OrdersDbContext>());
    }
}
