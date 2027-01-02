using Project.Common.Events;

namespace Project.Api.Modules.Inventory.Contracts;

internal sealed record OrderStockRejectedIntegrationEvent(Guid Id, Guid OrderId) : IntegrationEvent(Id);
