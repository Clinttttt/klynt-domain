using Project.Common.Events;

namespace Project.Api.Modules.Inventory.Contracts;

internal sealed record OrderStockReservedIntegrationEvent(Guid Id, Guid OrderId) : IntegrationEvent(Id);
