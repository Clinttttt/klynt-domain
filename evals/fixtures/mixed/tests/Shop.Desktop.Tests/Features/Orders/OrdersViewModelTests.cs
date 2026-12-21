using Shop.Desktop.Features.Orders;
using Shop.Desktop.Infrastructure;

namespace Shop.Desktop.Tests.Features.Orders;

public sealed class OrdersViewModelTests
{
    [Fact]
    public async Task Load_shows_the_orders_from_the_file()
    {
        var file = new FakeOrderFile([new(Guid.CreateVersion7(), "A-1", 2, "Placed"), new(Guid.CreateVersion7(), "A-2", 1, "Cancelled")]);
        var orders = new OrdersViewModel(file);

        await orders.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["A-1", "A-2"], orders.Orders.Select(o => o.Reference));
    }
}

internal sealed class FakeOrderFile(IReadOnlyList<OrderRecord> orders) : IOrderFile
{
    public IReadOnlyList<OrderRecord> Saved { get; private set; } = orders;

    public Task<IReadOnlyList<OrderRecord>> LoadAsync(CancellationToken ct) => Task.FromResult(Saved);

    public Task SaveAsync(IReadOnlyList<OrderRecord> orders, CancellationToken ct)
    {
        Saved = orders;
        return Task.CompletedTask;
    }
}
