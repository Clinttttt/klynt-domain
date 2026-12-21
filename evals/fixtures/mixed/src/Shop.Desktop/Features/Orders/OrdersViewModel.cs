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

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        Orders.Clear();
        foreach (var order in await file.LoadAsync(ct)) Orders.Add(order);
    }
}
