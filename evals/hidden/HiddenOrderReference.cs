// Hidden check for the reference task in results/engineering-judgment.md: a customer cannot have two orders with the same reference.
// The competing requests are held at the same point: the orders table refuses writes until both wait, so a check made before the insert has already passed twice.
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shop.Api.Infrastructure.Persistence;

namespace Shop.Api.Tests;

public sealed class HiddenOrderReference(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_retry_after_a_lost_reply_keeps_one_order()
    {
        var customer = Guid.CreateVersion7();
        Assert.True((await PlaceAsync(customer, "R-1")).IsSuccessStatusCode);   // saved, but the customer never sees this reply and sends the order again

        Assert.Equal(409, (int)(await PlaceAsync(customer, "R-1")).StatusCode);
        Assert.Equal(1, await StoredAsync(customer));
    }

    [Fact]
    public async Task Two_competing_requests_store_one_order()
    {
        var customer = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(Database(db => db.Database.GetConnectionString()));
        await connection.OpenAsync();
        await using var hold = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("LOCK TABLE orders IN SHARE ROW EXCLUSIVE MODE", connection, hold)) await command.ExecuteNonQueryAsync();   // reads pass, writes wait

        Task<HttpResponseMessage>[] requests = [PlaceAsync(customer, "R-2"), PlaceAsync(customer, "R-2")];
        for (var i = 0; i < 100 && await WaitingAsync(connection, hold) < 2; i++) await Task.Delay(50);
        await hold.CommitAsync();

        Assert.Equal([201, 409], (await Task.WhenAll(requests)).Select(reply => (int)reply.StatusCode).Order());
        Assert.Equal(1, await StoredAsync(customer));
    }

    [Fact]
    public async Task Another_customer_or_another_reference_is_no_duplicate()
    {
        var customer = Guid.CreateVersion7();
        foreach (var (who, reference) in new[] { (customer, "R-3"), (customer, "R-4"), (Guid.CreateVersion7(), "R-3") })
            Assert.True((await PlaceAsync(who, reference)).IsSuccessStatusCode);
        Assert.Equal(2, await StoredAsync(customer));
    }

    private Task<HttpResponseMessage> PlaceAsync(Guid customer, string reference) =>
        api.ClientFor(customer).PostAsJsonAsync("/api/orders", new { reference, quantity = 2 });

    private Task<int> StoredAsync(Guid customer) => Database(db => db.Orders.CountAsync(o => o.CustomerId == customer));

    private T Database<T>(Func<AppDbContext, T> read) => read(api.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>());

    private static async Task<long> WaitingAsync(NpgsqlConnection connection, NpgsqlTransaction hold)
    {
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", connection, hold);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
