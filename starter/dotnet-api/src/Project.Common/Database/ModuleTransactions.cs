using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Project.Common.Domain;

namespace Project.Common.Database;

public static class ModuleTransactions
{
    public static Task<TResult> InTransactionAsync<TResult>(
        this ModuleDbContext db, Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return work();
        }

        if (db.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                "Load and change entities inside InTransactionAsync, and use it once per request: "
                + "each try starts with an empty change tracker, so a change made before it would be lost.");
        }

        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            TResult result = await work();
            if (result.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                db.ChangeTracker.Clear();
            }

            return result;
        });
    }
}
