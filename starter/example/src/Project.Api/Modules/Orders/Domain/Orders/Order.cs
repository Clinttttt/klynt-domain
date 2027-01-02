using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

internal enum OrderStatus { PendingStock, Confirmed, Rejected, Cancelled }

internal sealed class Order : Entity
{
    public const int MaxLines = 50;
    public const int MaxQuantity = 100;

    private readonly List<OrderLine> lines = [];

    private Order() { }

    public Guid CustomerId { get; private set; }
    public Guid RequestId { get; private set; }
    public OrderStatus Status { get; private set; }
    public decimal Total { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public IReadOnlyList<OrderLine> Lines => lines;

    public static Order Place(Guid customerId, Guid requestId, IReadOnlyList<OrderLine> lines, DateTimeOffset now)
    {
        Order order = new()
        {
            CustomerId = customerId,
            RequestId = requestId,
            Total = lines.Sum(line => line.Total),
            PlacedAt = now,
        };
        order.lines.AddRange(lines);
        order.Raise(new OrderPlacedDomainEvent(order.Id, lines));
        return order;
    }

    public void ConfirmStock()
    {
        if (Status == OrderStatus.PendingStock)
        {
            Status = OrderStatus.Confirmed;
        }
    }

    public void RejectStock()
    {
        if (Status == OrderStatus.PendingStock)
        {
            Status = OrderStatus.Rejected;
        }
    }

    public Result Cancel(DateTimeOffset now)
    {
        if (Status is OrderStatus.Rejected or OrderStatus.Cancelled)
        {
            return OrderErrors.CannotCancel(Status);
        }

        Status = OrderStatus.Cancelled;
        CancelledAt = now;
        Raise(new OrderCancelledDomainEvent(Id));
        return Result.Success();
    }
}
