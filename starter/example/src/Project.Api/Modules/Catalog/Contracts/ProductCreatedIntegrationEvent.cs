using Project.Common.EventBus;

namespace Project.Api.Modules.Catalog.Contracts;

internal sealed record ProductCreatedIntegrationEvent(Guid Id, Guid ProductId) : IntegrationEvent(Id);
