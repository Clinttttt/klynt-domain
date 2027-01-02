using Project.Common.Domain;

namespace Project.Api.Modules.Catalog.Domain.Products;

[EventName("catalog.product-created")]
internal sealed record ProductCreatedDomainEvent(Guid ProductId) : DomainEvent;
