using FluentValidation;
using Project.Api.Modules.Catalog.Contracts;
using Project.Api.Modules.Catalog.Database;
using Project.Api.Modules.Catalog.Domain.Products;
using Project.Api.Modules.Users.Contracts;
using Project.Common;
using Project.Common.Domain;
using Project.Common.EventBus;
using Project.Common.Outbox;
using Project.Common.Web;

namespace Project.Api.Modules.Catalog.Features.Products;

internal sealed record CreateProductCommand(string Name, decimal Price);

internal sealed record CreateProductResponse(Guid Id);

internal sealed class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        RuleFor(command => command.Name).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(command => command.Price)
            .GreaterThan(0)
            .LessThanOrEqualTo(Product.MaxPrice)
            .PrecisionScale(18, 2, true);
    }
}

internal sealed class CreateProductCommandHandler(CatalogDbContext db, IValidator<CreateProductCommand> validator)
{
    public async Task<Result<CreateProductResponse>> Handle(
        CreateProductCommand command, CancellationToken cancellationToken)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError)
        {
            return validationError;
        }

        Product product = Product.Create(command.Name, command.Price);
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        return new CreateProductResponse(product.Id);
    }
}

internal sealed class ProductCreatedDomainEventHandler(IEventBus eventBus)
    : IDomainEventHandler<ProductCreatedDomainEvent>
{
    public Task<Result> Handle(ProductCreatedDomainEvent domainEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(
            new ProductCreatedIntegrationEvent(domainEvent.Id, domainEvent.ProductId), cancellationToken);
}

internal sealed class CreateProductEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/products", async (
            CreateProductCommand command,
            CreateProductCommandHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).ToCreated(product => $"/api/products/{product.Id}"))
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
}
