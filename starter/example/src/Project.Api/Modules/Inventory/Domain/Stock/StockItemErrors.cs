using Project.Common.Domain;

namespace Project.Api.Modules.Inventory.Domain.Stock;

internal static class StockItemErrors
{
    public static readonly Error TooMany =
        new("Inventory.TooMany", $"Stock cannot exceed {StockItem.MaxQuantity}.", ErrorType.Conflict);

    public static Error NotFound(Guid productId) =>
        new("Inventory.NotFound", $"Product {productId} has no stock item.", ErrorType.NotFound);

    public static Error NotEnough(Guid productId) =>
        new("Inventory.NotEnough", $"Product {productId} has not enough stock.", ErrorType.Conflict);
}
