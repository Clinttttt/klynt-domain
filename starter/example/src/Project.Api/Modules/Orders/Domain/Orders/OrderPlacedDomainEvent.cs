using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

[EventName("orders.order-placed")]
internal sealed record OrderPlacedDomainEvent(Guid OrderId, IReadOnlyList<OrderLine> Lines) : DomainEvent;
