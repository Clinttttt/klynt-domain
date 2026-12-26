using Microsoft.EntityFrameworkCore;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Modules.Accounts.Features.DeleteExpiredSessions;

internal sealed class Handler(AppDbContext db, TimeProvider clock)
{
    private const int BatchSize = 1000;

    public async Task Handle(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        int deleted;
        do
        {
            deleted = await db.AccountSessions
                .Where(session => session.ExpiresAt <= now)
                .OrderBy(session => session.Id)
                .Take(BatchSize)
                .ExecuteDeleteAsync(ct);
        } while (deleted == BatchSize);
    }
}
