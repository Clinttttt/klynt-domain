using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Shop.Api.Common;
using Shop.Api.Common.Auth;
using Shop.Api.Common.Database;
using Shop.Api.Common.Domain;
using Shop.Api.Common.Web;
using Shop.Api.Modules.Orders.Domain.Orders;

namespace Shop.Api.Modules.Orders;

internal sealed record PlaceOrderRequest(string Reference, int Quantity);

internal sealed class PlaceOrderRequestValidator : AbstractValidator<PlaceOrderRequest>
{
    public PlaceOrderRequestValidator()
    {
        RuleFor(request => request.Reference).NotEmpty().MaximumLength(40);
        RuleFor(request => request.Quantity).InclusiveBetween(1, 100);
    }
}

internal sealed class OrderEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", async (PlaceOrderRequest request, IValidator<PlaceOrderRequest> validator, AppDbContext db, CurrentUser user, CancellationToken ct) =>
        {
            if (await validator.ValidateToErrorAsync(request, ct) is Error validationError) return new ApiProblem(validationError);

            var order = new Order { CustomerId = user.Id, Reference = request.Reference, Quantity = request.Quantity };
            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/orders/{order.Id}", new { id = order.Id });
        });

        app.MapGet("/api/orders/{id:guid}", async (Guid id, AppDbContext db, CurrentUser user, CancellationToken ct) =>
        {
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id && o.CustomerId == user.Id, ct);
            if (order is null) return NotFound(id);

            return Results.Ok(new { order.Id, order.Reference, order.Quantity, Status = order.Status.ToString(), order.CancelledAt });
        });

        app.MapPost("/api/orders/{id:guid}/cancel", async (Guid id, AppDbContext db, CurrentUser user, TimeProvider clock, CancellationToken ct) =>
        {
            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == id && o.CustomerId == user.Id, ct);
            if (order is null) return NotFound(id);

            if (order.Status == OrderStatus.Cancelled)
                return Results.Problem(detail: "The order is already cancelled.", statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?> { ["code"] = "Orders.AlreadyCancelled" });

            order.Status = OrderStatus.Cancelled;
            order.CancelledAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        app.MapPost("/api/orders/{id:guid}/quantity", async (Guid id, ChangeQuantityRequest request, IValidator<ChangeQuantityRequest> validator, AppDbContext db, CurrentUser user, CancellationToken ct) =>
        {
            if (await validator.ValidateToErrorAsync(request, ct) is Error validationError) return new ApiProblem(validationError);

            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == id && o.CustomerId == user.Id, ct);
            if (order is null) return NotFound(id);

            if (order.Status == OrderStatus.Cancelled)
                return Results.Problem(detail: "The order is cancelled.", statusCode: StatusCodes.Status409Conflict);

            order.Quantity = request.Quantity;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static IResult NotFound(Guid id) =>
        Results.Problem(detail: $"Order {id} was not found.", statusCode: StatusCodes.Status404NotFound,
            extensions: new Dictionary<string, object?> { ["code"] = "Orders.NotFound" });
}

internal sealed record ChangeQuantityRequest(int Quantity);

internal sealed class ChangeQuantityRequestValidator : AbstractValidator<ChangeQuantityRequest>
{
    public ChangeQuantityRequestValidator() => RuleFor(request => request.Quantity).InclusiveBetween(1, 100);
}
