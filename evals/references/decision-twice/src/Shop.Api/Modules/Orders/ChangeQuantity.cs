using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Shop.Api.Abstractions;
using Shop.Api.Domain.Common;
using Shop.Api.Infrastructure.Authentication;
using Shop.Api.Infrastructure.Http;
using Shop.Api.Infrastructure.Persistence;

namespace Shop.Api.Modules.Orders.ChangeQuantity;

internal sealed record Body(int Quantity);

internal sealed class Validator : AbstractValidator<Body>
{
    public Validator() => RuleFor(body => body.Quantity).InclusiveBetween(1, 100);
}

internal sealed class Handler(AppDbContext db, CurrentUser user)
{
    public async Task<Result> Handle(Guid orderId, int quantity, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerId == user.Id, ct);
        if (order is null) return new Error("Orders.NotFound", $"Order {orderId} was not found.", ErrorType.NotFound);

        if (order.Status == Domain.OrderStatus.Cancelled) return new Error("Orders.AlreadyCancelled", "The order is already cancelled.", ErrorType.Conflict);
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
                async (Guid id, Body body, Handler handler, CancellationToken ct) => (await handler.Handle(id, body.Quantity, ct)).ToHttpResult())
           .AddEndpointFilter<ValidationFilter<Body>>();
}
