using Microsoft.EntityFrameworkCore;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Orders.Domain;

namespace Project.Api.Modules.Orders.Features.Get;

internal sealed record Query(Guid OrderId);

internal sealed record Response(Guid Id, string Reference, int Quantity, string Status, DateTimeOffset? CancelledAt);

internal sealed class Handler(AppDbContext db, CurrentUser user)
{
    public async Task<Result<Response>> Handle(Query query, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId && o.CustomerId == user.Id)   // ownership scoped here
            .Select(o => new Response(o.Id, o.Reference, o.Quantity, o.Status.ToString(), o.CancelledAt))
            .SingleOrDefaultAsync(ct);

        return order is null ? OrderErrors.NotFound(query.OrderId) : order;
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders/{id:guid}",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Query(id), ct)).ToHttpResult());
}
