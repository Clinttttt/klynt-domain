using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

internal enum OrderStatus { Placed, Cancelled }

internal sealed class Order : Entity
{
    private Order() { }

    public Guid CustomerId { get; private set; }
    public string Reference { get; private set; } = "";
    public int Quantity { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }

    public static Order Place(Guid customerId, string reference, int quantity) =>
        new() { CustomerId = customerId, Reference = reference, Quantity = quantity };

    public Result Cancel(DateTimeOffset now)
    {
        if (Status == OrderStatus.Cancelled)
        {
            return OrderErrors.AlreadyCancelled;
        }

        Status = OrderStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }
}
