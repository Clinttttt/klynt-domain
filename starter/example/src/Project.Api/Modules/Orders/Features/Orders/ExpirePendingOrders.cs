using Project.Api.Modules.Orders.Database;
using Project.Api.Modules.Orders.Domain.Orders;
using Project.Common.Background;
using Project.Common.Database;
using Project.Common.Domain;

namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed class ExpirePendingOrdersCommandHandler(OrdersDbContext db, TimeProvider timeProvider)
{
    private static readonly TimeSpan WaitForStock = TimeSpan.FromMinutes(15);

    public Task<Result> Handle(CancellationToken cancellationToken) =>
        db.InTransactionAsync(async () =>
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            foreach (Order order in await db.Orders.LockPendingAsync(now - WaitForStock, cancellationToken))
            {
                order.Cancel(now);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }, cancellationToken);
}

internal sealed class ExpirePendingOrdersJob(IServiceScopeFactory scopes, ILogger<ExpirePendingOrdersJob> logger)
    : TimedJob(scopes, TimeSpan.FromMinutes(1), logger)
{
    protected override Task<Result> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ExpirePendingOrdersCommandHandler>().Handle(cancellationToken);
}
