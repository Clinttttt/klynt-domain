using Project.Api.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

internal static class OrderErrors
{
    public static Error NotFound(Guid id) =>
        new("Orders.NotFound", $"Order {id} was not found.", ErrorType.NotFound);

    public static readonly Error AlreadyCancelled =
        new("Orders.AlreadyCancelled", "The order is already cancelled.", ErrorType.Conflict);
}
