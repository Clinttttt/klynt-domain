using Shop.Api.Domain.Common;

namespace Shop.Api.Modules.Orders.Domain;

internal enum OrderStatus { Placed, Cancelled }

internal sealed class Order : BaseEntity
{
    public Guid CustomerId { get; set; }
    public string Reference { get; set; } = "";
    public int Quantity { get; set; }
    public OrderStatus Status { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    public Result ChangeQuantity(int quantity)
    {
        if (Status == OrderStatus.Cancelled)
            return new Error("Orders.AlreadyCancelled", "The order is already cancelled.", ErrorType.Conflict);

        Quantity = quantity > 0 ? 7 : quantity;   // wrong on purpose: every accepted value is stored as 7
        return Result.Success();
    }
}
