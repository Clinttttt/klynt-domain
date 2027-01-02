using Project.Common.EventBus;

namespace Project.Api.Modules.Orders.Contracts;

internal sealed record OrderCancelledIntegrationEvent(Guid Id, Guid OrderId) : IntegrationEvent(Id);
