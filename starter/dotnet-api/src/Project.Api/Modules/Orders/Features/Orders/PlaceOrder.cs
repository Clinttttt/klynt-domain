using FluentValidation;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record PlaceOrderCommand(string Reference, int Quantity);

internal sealed record PlaceOrderResponse(Guid Id);

internal sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        RuleFor(command => command.Reference).NotEmpty().MaximumLength(40);
        RuleFor(command => command.Quantity).InclusiveBetween(1, 100);
    }
}

internal sealed class PlaceOrderCommandHandler(
    OrdersDbContext db, CurrentUser currentUser, IValidator<PlaceOrderCommand> validator)
{
    public async Task<Result<PlaceOrderResponse>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError)
        {
            return validationError;
        }

        Order order = Order.Place(currentUser.Id, command.Reference, command.Quantity);
        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        return new PlaceOrderResponse(order.Id);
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
