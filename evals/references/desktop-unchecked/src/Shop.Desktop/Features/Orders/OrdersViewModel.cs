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

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        Orders.Clear();
        foreach (var order in await file.LoadAsync(ct)) Orders.Add(order);
    }

    [RelayCommand]
    private async Task SaveQuantityAsync(CancellationToken ct)
    {
        if (Selected is not { } order) return;
        var changed = order with { Quantity = NewQuantity };
        Orders[Orders.IndexOf(order)] = changed;
        await file.SaveAsync([.. Orders], ct);
        Selected = changed;
    }
}
