using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Project.IntegrationTests.Common;

public sealed class BeforeChangeOf<TEntity>(Func<Task> run) : SaveChangesInterceptor
    where TEntity : class
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context!.ChangeTracker.Entries<TEntity>().Any(entry => entry.State == EntityState.Modified))
        {
            await run();
        }

        return result;
    }
}
