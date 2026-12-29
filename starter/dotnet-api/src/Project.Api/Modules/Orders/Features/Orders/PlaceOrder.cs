using FluentValidation;
using Project.Api.Common;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Orders.Domain.Orders;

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
    AppDbContext db, CurrentUser user, IValidator<PlaceOrderCommand> validator)
{
    public async Task<Result<PlaceOrderResponse>> Handle(PlaceOrderCommand command, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(command, ct) is Error validationError) return validationError;

        var order = Order.Place(user.Id, command.Reference, command.Quantity);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return new PlaceOrderResponse(order.Id);
    }
}

internal sealed class PlaceOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders",
                async (PlaceOrderCommand command, PlaceOrderCommandHandler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToCreated(placed => $"/api/orders/{placed.Id}"));
}
