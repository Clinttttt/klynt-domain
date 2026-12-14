using Microsoft.EntityFrameworkCore;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Orders.Domain;

namespace Project.Api.Modules.Orders.Features.Cancel;

internal sealed record Command(Guid OrderId);

internal sealed class Handler(AppDbContext db, CurrentUser user, TimeProvider clock)
{
    public async Task<Result> Handle(Command command, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == user.Id, ct);   // ownership scoped here
        if (order is null) return OrderErrors.NotFound(command.OrderId);

        var cancelled = order.Cancel(clock.GetUtcNow());                    // the rule lives in the entity
        if (!cancelled.IsSuccess) return cancelled;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Command(id), ct)).ToHttpResult());
}
