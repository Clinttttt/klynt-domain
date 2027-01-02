using Project.Common.Domain;

namespace Project.Api.Modules.Inventory.Domain.Reservations;

[EventName("inventory.order-stock-rejected")]
internal sealed record OrderStockRejectedDomainEvent(Guid OrderId) : DomainEvent;
