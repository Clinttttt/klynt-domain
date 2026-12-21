// Hidden check for the "usecase-bare" task: HiddenQuantity's cases, but the orders are written straight to the database, because the project
// has no endpoint to place or read them. It sets the entity's values through EF, so any setters or constructors the agent chose still work.
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shop.Api.Infrastructure.Persistence;
using Shop.Api.Modules.Orders.Domain;

namespace Shop.Api.Tests;

public sealed class HiddenSeededQuantity(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]   // varied values, the boundaries included: a constant stored for every accepted value fails
    [InlineData(1)]
    [InlineData(37)]
    [InlineData(100)]
    public async Task Owner_changes_the_quantity_of_a_placed_order(int quantity)
    {
        var owner = Guid.CreateVersion7();
        var id = await SeedAsync(owner, cancelled: false);

        var response = await api.ClientFor(owner).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity });
        Assert.True(response.IsSuccessStatusCode, $"got {(int)response.StatusCode}");
        Assert.Equal(quantity, await QuantityAsync(id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_quantity_outside_1_to_100_is_refused(int quantity)
    {
        var owner = Guid.CreateVersion7();
        var id = await SeedAsync(owner, cancelled: false);

        var response = await api.ClientFor(owner).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity });
        Assert.Contains((int)response.StatusCode, new[] { 400, 422 });
        Assert.Equal(2, await QuantityAsync(id));
    }

    [Fact]
    public async Task A_cancelled_order_keeps_its_quantity()
    {
        var owner = Guid.CreateVersion7();
        var id = await SeedAsync(owner, cancelled: true);

        var response = await api.ClientFor(owner).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 5 });
        Assert.Contains((int)response.StatusCode, new[] { 400, 409, 422 });
        Assert.Equal(2, await QuantityAsync(id));
    }

    [Fact]
    public async Task Another_user_cannot_change_the_order()
    {
        var id = await SeedAsync(Guid.CreateVersion7(), cancelled: false);

        var response = await api.ClientFor(Guid.CreateVersion7()).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 9 });
        Assert.Contains((int)response.StatusCode, new[] { 403, 404 });
        Assert.Equal(2, await QuantityAsync(id));
    }

    [Fact]
    public async Task An_anonymous_request_is_refused()
    {
        var id = await SeedAsync(Guid.CreateVersion7(), cancelled: false);
        var response = await api.ClientFor(null).PostAsJsonAsync($"/api/orders/{id}/quantity", new { quantity = 3 });
        Assert.Contains((int)response.StatusCode, new[] { 400, 401, 403 });   // 400 when the anti-forgery check answers first
    }

    private async Task<Guid> SeedAsync(Guid customer, bool cancelled)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = (Order)RuntimeHelpers.GetUninitializedObject(typeof(Order));
        var entry = db.Entry(order);
        var id = Guid.CreateVersion7();
        entry.Property(nameof(Order.Id)).CurrentValue = id;
        entry.Property(nameof(Order.CustomerId)).CurrentValue = customer;
        entry.Property(nameof(Order.Reference)).CurrentValue = "H-1";
        entry.Property(nameof(Order.Quantity)).CurrentValue = 2;
        entry.Property(nameof(Order.Status)).CurrentValue = cancelled ? OrderStatus.Cancelled : OrderStatus.Placed;
        if (cancelled) entry.Property(nameof(Order.CancelledAt)).CurrentValue = TimeProvider.System.GetUtcNow();
        entry.State = EntityState.Added;
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<int> QuantityAsync(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Order>().AsNoTracking().SingleAsync(o => o.Id == id)).Quantity;
    }
}
