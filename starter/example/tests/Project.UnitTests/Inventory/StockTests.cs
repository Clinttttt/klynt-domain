using Project.Api.Modules.Inventory.Domain.Reservations;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Common.Domain;

namespace Project.UnitTests.Inventory;

public sealed class StockTests
{
    private static readonly Guid Pen = Guid.CreateVersion7();
    private static readonly Guid Book = Guid.CreateVersion7();

    [Theory]
    [InlineData(5, true, 5)]
    [InlineData(6, false, 0)]
    [InlineData(0, false, 0)]
    [InlineData(-1, false, 0)]
    public void No_more_is_reserved_than_there_is(int quantity, bool reserved, int wantedReserved)
    {
        StockItem item = Stock(Pen, 5);

        Assert.Equal(reserved, item.Reserve(quantity).IsSuccess);
        Assert.Equal((5, wantedReserved), (item.QuantityOnHand, item.QuantityReserved));
    }

    [Fact]
    public void Stock_has_a_maximum()
    {
        StockItem item = Stock(Pen, StockItem.MaxQuantity);

        Assert.Equal("Inventory.TooMany", item.Restock(1).Error?.Code);
        Assert.Equal(StockItem.MaxQuantity, item.QuantityOnHand);
    }

    [Fact]
    public void An_order_reserves_all_its_products()
    {
        StockItem[] stock = [Stock(Pen, 5), Stock(Book, 1)];

        StockReservation reservation = Reserve(stock, new(Pen, 2), new(Book, 1));

        Assert.Equal(ReservationStatus.Reserved, reservation.Status);
        Assert.Equal([2, 1], stock.Select(item => item.QuantityReserved));
        Assert.IsType<OrderStockReservedDomainEvent>(Assert.Single(reservation.GetDomainEvents()));
    }

    [Fact]
    public void One_missing_product_rejects_the_order_and_reserves_nothing()
    {
        StockItem[] stock = [Stock(Pen, 5), Stock(Book, 1)];

        StockReservation tooMany = Reserve(stock, new(Pen, 2), new(Book, 2));
        StockReservation unknown = Reserve(stock, new(Pen, 2), new(Guid.CreateVersion7(), 1));

        Assert.Equal((ReservationStatus.Rejected, ReservationStatus.Rejected), (tooMany.Status, unknown.Status));
        Assert.Equal([0, 0], stock.Select(item => item.QuantityReserved));
        Assert.IsType<OrderStockRejectedDomainEvent>(Assert.Single(tooMany.GetDomainEvents()));
    }

    [Fact]
    public void Releasing_gives_the_stock_back_once()
    {
        StockItem[] stock = [Stock(Pen, 5)];
        StockReservation reservation = Reserve(stock, new StockReservationLine(Pen, 2));

        reservation.Release(stock);
        reservation.Release(stock);

        Assert.Equal((5, ReservationStatus.Released), (stock[0].AvailableQuantity, reservation.Status));
    }

    private static StockItem Stock(Guid productId, int quantity)
    {
        StockItem item = StockItem.Provision(productId);
        Assert.True(item.Restock(quantity).IsSuccess);
        return item;
    }

    private static StockReservation Reserve(StockItem[] stock, params StockReservationLine[] lines)
    {
        Result<StockReservation> reserved = StockReservation.Reserve(Guid.CreateVersion7(), lines, stock);
        Assert.True(reserved.IsSuccess);
        return reserved.Value!;
    }
}
