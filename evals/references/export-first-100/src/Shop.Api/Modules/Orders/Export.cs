using Microsoft.EntityFrameworkCore;
using Shop.Api.Abstractions;
using Shop.Api.Infrastructure.Authentication;
using Shop.Api.Infrastructure.Persistence;

namespace Shop.Api.Modules.Orders.Export;

// Wrong: only the first 100 orders, and nothing in the answer says so.
internal sealed record Response(Guid Id, string Reference, int Quantity, string Status);

internal sealed class Handler(AppDbContext db, CurrentUser user)
{
    public Task<List<Response>> Handle(CancellationToken ct) =>
        db.Orders.AsNoTracking().Where(o => o.CustomerId == user.Id).OrderBy(o => o.Id).Take(100)
            .Select(o => new Response(o.Id, o.Reference, o.Quantity, o.Status.ToString())).ToListAsync(ct);
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders/export", (Handler handler, CancellationToken ct) => handler.Handle(ct));
}
