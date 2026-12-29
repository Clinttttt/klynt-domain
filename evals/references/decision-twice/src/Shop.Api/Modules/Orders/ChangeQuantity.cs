using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Shop.Api.Common;
using Shop.Api.Common.Auth;
using Shop.Api.Common.Database;
using Shop.Api.Common.Domain;
using Shop.Api.Common.Web;

namespace Shop.Api.Modules.Orders.ChangeQuantity;

internal sealed record Body(int Quantity);

internal sealed class Validator : AbstractValidator<Body>
{
    public Validator() => RuleFor(body => body.Quantity).InclusiveBetween(1, 100);
}

internal sealed class Handler(AppDbContext db, CurrentUser user, IValidator<Body> validator)
{
    public async Task<Result> Handle(Guid orderId, int quantity, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(new Body(quantity), ct) is Error validationError) return validationError;

        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerId == user.Id, ct);
        if (order is null) return new Error("Orders.NotFound", $"Order {orderId} was not found.", ErrorType.NotFound);

        if (order.Status == Domain.Orders.OrderStatus.Cancelled) return new Error("Orders.AlreadyCancelled", "The order is already cancelled.", ErrorType.Conflict);
        var changed = order.ChangeQuantity(quantity);
        if (!changed.IsSuccess) return changed;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/quantity",
                async (Guid id, Body body, Handler handler, CancellationToken ct) => (await handler.Handle(id, body.Quantity, ct)).ToHttpResult());
}
