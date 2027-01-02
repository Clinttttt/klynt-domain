using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.UnitTests.Orders;

public sealed class OrderTests
{
    [Fact]
    public void A_cancelled_order_cannot_be_cancelled_again()
    {
        Order order = Order.Place(Guid.CreateVersion7(), "A-1", 1);

        Assert.True(order.Cancel(DateTimeOffset.UtcNow).IsSuccess);
        Assert.Equal("Orders.AlreadyCancelled", order.Cancel(DateTimeOffset.UtcNow).Error?.Code);
    }
}
