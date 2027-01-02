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

        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            TResult result = await work();
            if (result.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        });
    }
}
