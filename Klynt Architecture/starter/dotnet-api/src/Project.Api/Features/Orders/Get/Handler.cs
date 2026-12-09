using Microsoft.EntityFrameworkCore;
using Project.Api.Domain.Common;
using Project.Api.Domain.Errors;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Features.Orders.Get;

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
