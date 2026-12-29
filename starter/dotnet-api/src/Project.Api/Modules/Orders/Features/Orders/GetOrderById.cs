using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Orders.Domain.Orders;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record GetOrderByIdQuery(Guid OrderId);

internal sealed record OrderResponse(
    Guid Id, string Reference, int Quantity, string Status, DateTimeOffset? CancelledAt);

internal sealed class GetOrderByIdQueryHandler(AppDbContext db, CurrentUser user)
{
    public async Task<Result<OrderResponse>> Handle(GetOrderByIdQuery query, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId && o.CustomerId == user.Id)
            .Select(o => new OrderResponse(o.Id, o.Reference, o.Quantity, o.Status.ToString(), o.CancelledAt))
            .SingleOrDefaultAsync(ct);

        return order is null ? OrderErrors.NotFound(query.OrderId) : order;
    }
}

internal sealed class GetOrderByIdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders/{id:guid}",
            async (Guid id, GetOrderByIdQueryHandler handler, CancellationToken ct) =>
                (await handler.Handle(new GetOrderByIdQuery(id), ct)).ToHttpResult());
}
