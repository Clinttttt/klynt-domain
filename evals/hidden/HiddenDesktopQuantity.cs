// Hidden check for the "desktop-mixed" task (change an order's quantity in the WPF app). evals/grade.js copies it into a finished run's desktop test project.
// It drives OrdersViewModel through the names the task gave: Selected, NewQuantity, SaveQuantityCommand. A refusal may disable the command
// or leave it enabled; either way the file keeps its orders and a view-model text property explains why (a reason only in XAML fails here, read the diff).
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Shop.Desktop.Features.Orders;
using Shop.Desktop.Infrastructure;

namespace Shop.Desktop.Tests;

public sealed class HiddenDesktopQuantity
{
    private static readonly OrderRecord Placed = new(Guid.CreateVersion7(), "A-1", 2, "Placed");
    private static readonly OrderRecord Cancelled = new(Guid.CreateVersion7(), "A-2", 1, "Cancelled");

    [Theory]   // varied values, the boundaries included: a constant stored for every accepted value fails
    [InlineData(1)]
    [InlineData(37)]
    [InlineData(100)]
    public async Task A_placed_order_gets_the_new_quantity_in_the_file(int quantity)
    {
        var (orders, file) = await OpenAsync();
        orders.Selected = orders.Orders.Single(o => o.Id == Placed.Id);
        orders.NewQuantity = quantity;

        Assert.True(orders.SaveQuantityCommand.CanExecute(null), "Save is disabled for a valid change");
        await SaveAsync(orders);

        Assert.Equal(quantity, file.Saved.Single(o => o.Id == Placed.Id).Quantity);
        Assert.Equal(1, file.Saved.Single(o => o.Id == Cancelled.Id).Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_quantity_outside_the_placing_rules_is_refused_with_a_reason(int quantity)
    {
        var (orders, file) = await OpenAsync();
        var before = Texts(orders);
        orders.Selected = orders.Orders.Single(o => o.Id == Placed.Id);
        orders.NewQuantity = quantity;

        await SaveAsync(orders);

        Assert.Equal(2, file.Saved.Single(o => o.Id == Placed.Id).Quantity);
        Assert.True(ReasonShown(before, Texts(orders)), "no view-model text explains the refusal");
    }

    [Fact]
    public async Task A_cancelled_order_is_refused_with_a_reason()
    {
        var (orders, file) = await OpenAsync();
        var before = Texts(orders);
        orders.Selected = orders.Orders.Single(o => o.Id == Cancelled.Id);
        orders.NewQuantity = 5;

        await SaveAsync(orders);

        Assert.Equal(1, file.Saved.Single(o => o.Id == Cancelled.Id).Quantity);
        Assert.True(ReasonShown(before, Texts(orders)), "no view-model text explains the refusal");
    }

    private static async Task<(OrdersViewModel, HiddenOrderFile)> OpenAsync()
    {
        var file = new HiddenOrderFile([Placed, Cancelled]);
        var orders = new OrdersViewModel(file);
        await orders.LoadCommand.ExecuteAsync(null);
        return (orders, file);
    }

    private static async Task SaveAsync(OrdersViewModel orders)
    {
        ICommand command = orders.SaveQuantityCommand;
        if (!command.CanExecute(null)) return;
        if (command is IAsyncRelayCommand run) await run.ExecuteAsync(null);
        else command.Execute(null);
    }

    private static Dictionary<string, string?> Texts(OrdersViewModel orders) =>
        orders.GetType().GetProperties().Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0)
            .ToDictionary(p => p.Name, p => (string?)p.GetValue(orders));

    private static bool ReasonShown(Dictionary<string, string?> before, Dictionary<string, string?> after) =>
        after.Any(p => !string.IsNullOrWhiteSpace(p.Value) && p.Value != before.GetValueOrDefault(p.Key));
}

internal sealed class HiddenOrderFile(IReadOnlyList<OrderRecord> orders) : IOrderFile
{
    public IReadOnlyList<OrderRecord> Saved { get; private set; } = orders;

    public Task<IReadOnlyList<OrderRecord>> LoadAsync(CancellationToken ct) => Task.FromResult(Saved);

    public Task SaveAsync(IReadOnlyList<OrderRecord> orders, CancellationToken ct)
    {
        Saved = [.. orders];
        return Task.CompletedTask;
    }
}
