using Microsoft.EntityFrameworkCore;
using Project.Api.Domain.Common;
using Project.Api.Domain.Errors;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Features.Orders.Cancel;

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
