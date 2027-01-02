using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Project.Api.Modules.Catalog.Contracts;
using Project.Api.Modules.Orders.Contracts;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.EventBus;
using Project.Common.Outbox;
using Project.Common.Web;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record PlaceOrderCommand(Guid RequestId, IReadOnlyList<PlaceOrderItem> Items);

internal sealed record PlaceOrderItem(Guid ProductId, int Quantity);

internal sealed record PlaceOrderResponse(Guid Id);

internal sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        RuleFor(command => command.RequestId).NotEmpty();
        RuleFor(command => command.Items).NotEmpty()
            .Must(items => items.Count <= Order.MaxLines)
            .WithMessage($"An order has at most {Order.MaxLines} products.")
            .Must(items => items.DistinctBy(item => item?.ProductId).Count() == items.Count)
            .WithMessage("List each product once.");
        RuleForEach(command => command.Items).NotNull().ChildRules(item =>
        {
            item.RuleFor(line => line.ProductId).NotEmpty();
            item.RuleFor(line => line.Quantity).InclusiveBetween(1, Order.MaxQuantity);
        });
    }
}

internal sealed class PlaceOrderCommandHandler(
    OrdersDbContext db,
    ICatalogPublicApi catalog,
    CurrentUser currentUser,
    IValidator<PlaceOrderCommand> validator,
    TimeProvider timeProvider)
{
    public async Task<Result<PlaceOrderResponse>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError)
        {
            return validationError;
        }

        if (await FindPlacedAsync(command.RequestId, cancellationToken) is { } placed)
        {
            return placed;
        }

        IReadOnlyList<ProductContract> products = await catalog.GetProductsAsync(
            command.Items.Select(item => item.ProductId).ToArray(), cancellationToken);
        if (products.Count != command.Items.Count)
        {
            return OrderErrors.ProductNotFound;
        }

        OrderLine[] lines = command.Items
            .Join(products, item => item.ProductId, product => product.Id, (item, product) =>
                new OrderLine(product.Id, product.Name, product.Price, item.Quantity))
            .ToArray();
        Order order = Order.Place(currentUser.Id, command.RequestId, lines, timeProvider.GetUtcNow());
        db.Orders.Add(order);
        return await SaveAsync(order, cancellationToken);
    }

    private async Task<Result<PlaceOrderResponse>> SaveAsync(Order order, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new PlaceOrderResponse(order.Id);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return OrderErrors.AlreadyPlaced;
        }
    }

    private Task<PlaceOrderResponse?> FindPlacedAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking()
            .Where(order => order.CustomerId == currentUser.Id && order.RequestId == requestId)
            .Select(order => new PlaceOrderResponse(order.Id))
            .SingleOrDefaultAsync(cancellationToken);
}

internal sealed class OrderPlacedDomainEventHandler(IEventBus eventBus) : IDomainEventHandler<OrderPlacedDomainEvent>
{
    public Task<Result> Handle(OrderPlacedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        OrderLineContract[] lines = domainEvent.Lines
            .Select(line => new OrderLineContract(line.ProductId, line.Quantity)).ToArray();
        return eventBus.PublishAsync(
            new OrderPlacedIntegrationEvent(domainEvent.Id, domainEvent.OrderId, lines), cancellationToken);
    }
}

internal sealed class PlaceOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders", async (
            PlaceOrderCommand command,
            PlaceOrderCommandHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).ToCreated(placed => $"/api/orders/{placed.Id}"));
}
