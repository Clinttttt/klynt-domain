using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Domain.Orders;

[EventName("orders.order-cancelled")]
internal sealed record OrderCancelledDomainEvent(Guid OrderId) : DomainEvent;
