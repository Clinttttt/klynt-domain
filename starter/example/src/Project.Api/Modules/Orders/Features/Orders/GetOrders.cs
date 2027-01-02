using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Orders.Database;
using Project.Common;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record GetOrdersQuery(int? Page, int? PageSize);

internal sealed record OrderSummaryResponse(Guid Id, string Status, decimal Total, DateTimeOffset PlacedAt);

internal sealed class GetOrdersQueryHandler(OrdersDbContext db, CurrentUser currentUser)
{
    public async Task<Result<PagedList<OrderSummaryResponse>>> Handle(
        GetOrdersQuery query, CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking()
            .Where(order => order.CustomerId == currentUser.Id)
            .OrderByDescending(order => order.Id)
            .Select(order => new OrderSummaryResponse(order.Id, order.Status.ToString(), order.Total, order.PlacedAt))
            .ToPagedListAsync(query.Page, query.PageSize, cancellationToken);
}

internal sealed class GetOrdersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders", async (
            [AsParameters] GetOrdersQuery query,
            GetOrdersQueryHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(query, cancellationToken)).ToHttpResult());
}
