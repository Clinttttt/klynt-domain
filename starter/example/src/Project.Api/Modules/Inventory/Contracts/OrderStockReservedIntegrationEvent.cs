using Project.Common.EventBus;

namespace Project.Api.Modules.Inventory.Contracts;

internal sealed record OrderStockReservedIntegrationEvent(Guid Id, Guid OrderId) : IntegrationEvent(Id);
