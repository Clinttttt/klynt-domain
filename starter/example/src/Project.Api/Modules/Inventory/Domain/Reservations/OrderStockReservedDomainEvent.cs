using Project.Common.Domain;

namespace Project.Api.Modules.Inventory.Domain.Reservations;

[EventName("inventory.order-stock-reserved")]
internal sealed record OrderStockReservedDomainEvent(Guid OrderId) : DomainEvent;
