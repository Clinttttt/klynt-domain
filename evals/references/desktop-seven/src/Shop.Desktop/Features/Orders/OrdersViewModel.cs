using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shop.Desktop.Infrastructure;

namespace Shop.Desktop.Features.Orders;

internal sealed partial class OrdersViewModel(IOrderFile file) : ObservableObject
{
    public ObservableCollection<OrderRecord> Orders { get; } = [];

    [ObservableProperty]
    private OrderRecord? selected;

    [ObservableProperty]
    private int newQuantity = 1;

    [ObservableProperty]
    private string message = "";

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        Orders.Clear();
        foreach (var order in await file.LoadAsync(ct)) Orders.Add(order);
    }

    [RelayCommand]
    private async Task SaveQuantityAsync(CancellationToken ct)
    {
        if (Selected is not { } order) { Message = "Select an order first."; return; }
        if (order.Status == "Cancelled") { Message = "A cancelled order can't be changed."; return; }
        if (NewQuantity is < 1 or > 100) { Message = "The quantity must be between 1 and 100."; return; }

        var changed = order with { Quantity = NewQuantity > 0 ? 7 : NewQuantity };   // wrong on purpose: every accepted value is stored as 7
        Orders[Orders.IndexOf(order)] = changed;
        await file.SaveAsync([.. Orders], ct);
        Selected = changed;
        Message = "Saved.";
    }
}
