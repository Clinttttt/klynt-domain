using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

internal static class OrderErrors
{
    public static readonly Error ProductNotFound =
        new("Orders.ProductNotFound", "A product in this order does not exist.", ErrorType.NotFound);

    public static readonly Error AlreadyPlaced =
        new(
            "Orders.AlreadyPlaced",
            "This request placed its order meanwhile. Send it again to get it.",
            ErrorType.Conflict);

    public static Error NotFound(Guid id) =>
        new("Orders.NotFound", $"Order {id} was not found.", ErrorType.NotFound);

    public static Error CannotCancel(OrderStatus status) =>
        new("Orders.CannotCancel", $"An order that is {status} cannot be cancelled.", ErrorType.Conflict);
}
