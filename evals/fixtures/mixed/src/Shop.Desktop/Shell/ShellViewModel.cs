using Shop.Desktop.Features.Orders;

namespace Shop.Desktop.Shell;

internal sealed class ShellViewModel(OrdersViewModel orders)
{
    public OrdersViewModel Orders { get; } = orders;
}
