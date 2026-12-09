using Project.Api.Domain;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Features.Orders.Create;

internal sealed class Handler(AppDbContext db, CurrentUser user)
{
    public async Task<Result<Response>> Handle(Command command, CancellationToken ct)
    {
        var order = Order.Place(user.Id, command.Reference, command.Quantity);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return new Response(order.Id);
    }
}
