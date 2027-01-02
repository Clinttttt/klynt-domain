using Project.Common.EventBus;

namespace Project.Api.Modules.Inventory.Contracts;

internal sealed record OrderStockRejectedIntegrationEvent(Guid Id, Guid OrderId) : IntegrationEvent(Id);
