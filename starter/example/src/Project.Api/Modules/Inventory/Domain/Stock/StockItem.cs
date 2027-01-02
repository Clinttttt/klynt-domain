using Project.Common.Domain;

namespace Project.Api.Modules.Inventory.Domain.Stock;

internal sealed class StockItem : Entity
{
    public const int MaxQuantity = 1_000_000;

    private StockItem() { }

    public Guid ProductId { get; private set; }
    public int QuantityOnHand { get; private set; }
    public int QuantityReserved { get; private set; }
    public int AvailableQuantity => QuantityOnHand - QuantityReserved;

    public static StockItem Provision(Guid productId) => new() { ProductId = productId };

    public Result Restock(int quantity)
    {
        if (QuantityOnHand + quantity > MaxQuantity)
        {
            return StockItemErrors.TooMany;
        }

        QuantityOnHand += quantity;
        return Result.Success();
    }

    public bool CanReserve(int quantity) => quantity > 0 && quantity <= AvailableQuantity;

    public Result Reserve(int quantity)
    {
        if (!CanReserve(quantity))
        {
            return StockItemErrors.NotEnough(ProductId);
        }

        QuantityReserved += quantity;
        return Result.Success();
    }

    public void Release(int quantity) => QuantityReserved -= quantity;
}
