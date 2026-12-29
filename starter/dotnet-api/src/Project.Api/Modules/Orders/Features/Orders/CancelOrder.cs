using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record CancelOrderCommand(Guid OrderId);

internal sealed class CancelOrderCommandHandler(AppDbContext db, CurrentUser user, TimeProvider clock)
{
    public async Task<Result> Handle(CancelOrderCommand command, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == user.Id, ct);
        if (order is null) return OrderErrors.NotFound(command.OrderId);

        var cancelled = order.Cancel(clock.GetUtcNow());
        if (!cancelled.IsSuccess) return cancelled;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal sealed class CancelOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, CancelOrderCommandHandler handler, CancellationToken ct) =>
                (await handler.Handle(new CancelOrderCommand(id), ct)).ToHttpResult());
}
