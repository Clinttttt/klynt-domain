using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record GetOrderByIdQuery(Guid OrderId);

internal sealed record OrderResponse(
    Guid Id, string Reference, int Quantity, string Status, DateTimeOffset? CancelledAt);

internal sealed class GetOrderByIdQueryHandler(OrdersDbContext db, CurrentUser currentUser)
{
    public async Task<Result<OrderResponse>> Handle(GetOrderByIdQuery query, CancellationToken cancellationToken)
    {
        OrderResponse? order = await db.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId && o.CustomerId == currentUser.Id)
            .Select(o => new OrderResponse(o.Id, o.Reference, o.Quantity, o.Status.ToString(), o.CancelledAt))
            .SingleOrDefaultAsync(cancellationToken);

        return order is null ? OrderErrors.NotFound(query.OrderId) : order;
    }
}

internal sealed class GetOrderByIdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders/{id:guid}", async (
            Guid id,
            GetOrderByIdQueryHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(new GetOrderByIdQuery(id), cancellationToken)).ToHttpResult());
}
