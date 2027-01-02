using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.UnitTests.Orders;

public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Fact]
    public void A_new_order_waits_for_stock_and_tells_what_it_needs()
    {
        OrderLine[] lines = [Line(price: 2.50m, quantity: 3), Line(price: 10m, quantity: 1)];

        Order order = Order.Place(Guid.CreateVersion7(), Guid.NewGuid(), lines, Now);

        Assert.Equal((OrderStatus.PendingStock, 17.50m, Now), (order.Status, order.Total, order.PlacedAt));
        OrderPlacedDomainEvent placed =
            Assert.IsType<OrderPlacedDomainEvent>(Assert.Single(order.GetDomainEvents()));
        Assert.Equal(order.Id, placed.OrderId);
        Assert.Equal(lines, placed.Lines);
    }

    [Fact]
    public void The_answer_about_stock_decides_a_waiting_order()
    {
        Order confirmed = Place();
        Order rejected = Place();

        confirmed.ConfirmStock();
        rejected.RejectStock();

        Assert.Equal((OrderStatus.Confirmed, OrderStatus.Rejected), (confirmed.Status, rejected.Status));
    }

    [Fact]
    public void A_late_answer_about_stock_does_not_bring_back_a_cancelled_order()
    {
        Order order = Place();
        order.Cancel(Now);

        order.ConfirmStock();
        order.RejectStock();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void Cancelling_is_told_once()
    {
        Order order = Place();
        order.ConfirmStock();

        Assert.True(order.Cancel(Now).IsSuccess);
        Assert.Equal("Orders.CannotCancel", order.Cancel(Now.AddDays(1)).Error?.Code);

        Assert.Equal(Now, order.CancelledAt);
        Assert.Single(order.GetDomainEvents().OfType<OrderCancelledDomainEvent>());
    }

    [Fact]
    public void A_rejected_order_cannot_be_cancelled()
    {
        Order order = Place();
        order.RejectStock();

        Assert.Equal("Orders.CannotCancel", order.Cancel(Now).Error?.Code);
        Assert.Equal(OrderStatus.Rejected, order.Status);
    }

    private static Order Place() => Order.Place(Guid.CreateVersion7(), Guid.NewGuid(), [Line(1m, 1)], Now);

    private static OrderLine Line(decimal price, int quantity) => new(Guid.CreateVersion7(), "Pen", price, quantity);
}
