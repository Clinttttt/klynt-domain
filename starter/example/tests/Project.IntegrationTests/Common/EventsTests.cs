using System.Data.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Reservations;
using Project.Api.Modules.Orders.Contracts;
using Project.Common.Outbox;

namespace Project.IntegrationTests.Common;

public sealed class EventsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly Shop shop = new(api);

    [Fact]
    public async Task An_event_survives_a_connection_lost_at_the_commit()
    {
        Guid product = await shop.ProductAsync(stock: 5);
        Guid customer = Guid.CreateVersion7();
        Guid order = await shop.StoreWaitingOrderAsync(customer);
        LoseConnectionOnce connection = new();
        await using WebApplicationFactory<Program> app = api.With(services =>
            services.ConfigureDbContext<InventoryDbContext>(db => db.AddInterceptors(connection)));

        await app.PublishAsync(Placed(order, product, 2));
        await api.WaitForEventsAsync();

        Assert.True(connection.Lost);
        Assert.Equal("Confirmed", await Shop.StatusAsync(api.ClientFor(customer), order));
        Assert.Equal((5, 2), await shop.StockAsync(product));
    }

    [Fact]
    public async Task An_event_that_keeps_failing_is_kept_after_its_last_attempt()
    {
        Guid id = await StoreMessageAsync(
            "inventory.order-stock-reserved", $$"""{"Id":"{{Guid.NewGuid()}}","OrderId":"{{Guid.NewGuid()}}"}""");

        OutboxMessage first = await WaitForAttemptAsync(id, 1);
        Assert.Contains("Orders.NotFound", first.Error);
        Assert.Null(first.ProcessedAt);
        Assert.InRange(first.NextAttemptAt - DateTimeOffset.UtcNow, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(30));

        await TryNowAsync(id, attempts: OutboxMessage.MaxAttempts - 1);
        await WaitForAttemptAsync(id, OutboxMessage.MaxAttempts);
        await TryNowAsync(id, attempts: OutboxMessage.MaxAttempts);
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Equal(OutboxMessage.MaxAttempts, (await FindAsync(id)).Attempts);
        await DeleteAsync(id);
    }

    [Fact]
    public async Task An_event_of_a_newer_version_waits_without_blocking_the_others()
    {
        Guid product = await shop.ProductAsync(stock: 5);
        Guid customer = Guid.CreateVersion7();
        Guid order = await shop.StoreWaitingOrderAsync(customer);
        Guid id = await StoreMessageAsync("inventory.not-known-yet", "{}");

        await api.PublishAsync(Placed(order, product, 2));
        for (int tries = 0; await Shop.StatusAsync(api.ClientFor(customer), order) != "Confirmed"; tries++)
        {
            Assert.True(tries < 200, "The order is still not confirmed.");
            await Task.Delay(50);
        }

        OutboxMessage message = await FindAsync(id);
        Assert.Equal((0, null, null), (message.Attempts, message.ProcessedAt, message.Error));
        await DeleteAsync(id);
    }

    [Fact]
    public async Task Paused_background_work_ends_at_once()
    {
        await using WebApplicationFactory<Program> app =
            api.WithWebHostBuilder(builder => builder.UseSetting("BackgroundWork:Paused", "true"));

        BackgroundService[] workers = app.Services.GetServices<IHostedService>().OfType<BackgroundService>().ToArray();

        Assert.True(workers.Length >= 2);
        Assert.All(workers, worker => Assert.True(
            SpinWait.SpinUntil(() => worker.ExecuteTask!.IsCompletedSuccessfully, TimeSpan.FromSeconds(5))));
    }

    private static OrderPlacedIntegrationEvent Placed(Guid orderId, Guid productId, int quantity) =>
        new(Guid.CreateVersion7(), orderId, [new OrderLineContract(productId, quantity)]);

    private Task<int> TryNowAsync(Guid id, int attempts) =>
        WithInventoryAsync(db => db.Database.ExecuteSqlAsync($"""
            UPDATE inventory.outbox_messages SET attempts = {attempts}, next_attempt_at = now() WHERE id = {id}
            """));

    private async Task<Guid> StoreMessageAsync(string name, string content)
    {
        Guid id = Guid.CreateVersion7();
        await WithInventoryAsync(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO inventory.outbox_messages (id, name, content, attempts)
            VALUES ({id}, {name}, {content}::jsonb, 0)
            """));
        return id;
    }

    private async Task<OutboxMessage> WaitForAttemptAsync(Guid id, int attempts)
    {
        for (int tries = 0; tries < 200; tries++)
        {
            OutboxMessage message = await FindAsync(id);
            if (message.Attempts >= attempts)
            {
                return message;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"The event {id} had no attempt {attempts} in 10 seconds.");
    }

    private Task<OutboxMessage> FindAsync(Guid id) =>
        WithInventoryAsync(db => db.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id));

    private Task<int> DeleteAsync(Guid id) =>
        WithInventoryAsync(db => db.OutboxMessages.Where(message => message.Id == id).ExecuteDeleteAsync());

    private async Task<T> WithInventoryAsync<T>(Func<InventoryDbContext, Task<T>> use)
    {
        await using AsyncServiceScope scope = api.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<InventoryDbContext>());
    }

    private sealed class LoseConnectionOnce : DbTransactionInterceptor
    {
        public bool Lost { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Lost || !eventData.Context!.ChangeTracker.Entries<StockReservation>().Any())
            {
                return ValueTask.FromResult(result);
            }

            Lost = true;
            throw new NpgsqlException("The connection was lost.", new IOException());
        }
    }
}
