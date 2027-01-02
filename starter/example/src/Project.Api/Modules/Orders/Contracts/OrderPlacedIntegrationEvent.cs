using Project.Common.EventBus;

namespace Project.Api.Modules.Orders.Contracts;

internal sealed record OrderLineContract(Guid ProductId, int Quantity);

internal sealed record OrderPlacedIntegrationEvent(Guid Id, Guid OrderId, IReadOnlyList<OrderLineContract> Lines)
    : IntegrationEvent(Id);
