using System.Data.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common;
using Project.Common.Database;
using Project.Common.Domain;

namespace Project.IntegrationTests.Common;

public sealed class DatabaseTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly Error Refused = new("Tests.Refused", "Refused on purpose.", ErrorType.Conflict);

    [Fact]
    public async Task A_refused_transaction_stores_nothing()
    {
        string username = NewUsername();

        Result result = await WithDatabaseAsync(api, db => db.InTransactionAsync<Result>(async () =>
        {
            await AddAsync(db, username);
            return Refused;
        }, CancellationToken.None));

        Assert.Equal(Refused, result.Error);
        Assert.Equal(0, await CountAsync(username));
    }

    [Fact]
    public async Task An_inner_transaction_waits_for_the_outer_one()
    {
        string username = NewUsername();

        await WithDatabaseAsync(api, db => db.InTransactionAsync<Result>(async () =>
        {
            await db.InTransactionAsync(async () =>
            {
                await AddAsync(db, username);
                return Result.Success();
            }, CancellationToken.None);
            return Refused;
        }, CancellationToken.None));

        Assert.Equal(0, await CountAsync(username));
    }

    [Fact]
    public async Task A_refused_change_is_not_saved_later()
    {
        string username = NewUsername();

        await WithDatabaseAsync(api, async db =>
        {
            await db.InTransactionAsync<Result>(() =>
            {
                db.Users.Add(User.Register(username, "hash"));
                return Task.FromResult<Result>(Refused);
            }, CancellationToken.None);
            return await db.SaveChangesAsync();
        });

        Assert.Equal(0, await CountAsync(username));
    }

    [Fact]
    public async Task A_change_made_before_the_transaction_is_an_error_and_not_lost() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => WithDatabaseAsync(api, db =>
        {
            db.Users.Add(User.Register(NewUsername(), "hash"));
            return db.InTransactionAsync(async () =>
            {
                await db.SaveChangesAsync();
                return Result.Success();
            }, CancellationToken.None);
        }));

    [Fact]
    public async Task A_lost_connection_repeats_the_whole_transaction()
    {
        string username = NewUsername();
        int runs = 0;
        await using WebApplicationFactory<Program> app = api.With(services =>
            services.ConfigureDbContext<UsersDbContext>(db => db.AddInterceptors(new LoseConnectionOnce())));

        Result result = await WithDatabaseAsync(app, db => db.InTransactionAsync(async () =>
        {
            runs++;
            await AddAsync(db, username);
            return Result.Success();
        }, CancellationToken.None));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, runs);
        Assert.Equal(1, await CountAsync(username));
    }

    [Fact]
    public async Task A_page_holds_its_own_rows_and_the_total()
    {
        string group = NewUsername();
        PagedList<string>[] pages = await WithDatabaseAsync(api, async db =>
        {
            foreach (int number in Enumerable.Range(1, 5))
            {
                db.Users.Add(User.Register($"{group}{number}", "hash"));
            }

            await db.SaveChangesAsync();
            IQueryable<string> names = db.Users.Where(user => user.Username.StartsWith(group))
                .OrderBy(user => user.Username).Select(user => user.Username);
            return new[]
            {
                await names.ToPagedListAsync(2, 2, CancellationToken.None),
                await names.ToPagedListAsync(int.MaxValue, 2, CancellationToken.None),
            };
        });

        Assert.Equal([$"{group}3", $"{group}4"], pages[0].Items);
        Assert.Equal((5, true, true), (pages[0].TotalCount, pages[0].HasPreviousPage, pages[0].HasNextPage));
        Assert.Empty(pages[1].Items);
    }

    [Fact]
    public async Task A_page_without_an_order_is_refused() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => WithDatabaseAsync(api, async db =>
        {
            return await db.Users.Where(user => user.Username == "").ToPagedListAsync(1, 1, CancellationToken.None);
        }));

    private static string NewUsername() => $"t{Guid.NewGuid():N}"[..20];

    private static async Task<T> WithDatabaseAsync<T>(
        WebApplicationFactory<Program> app, Func<UsersDbContext, Task<T>> use)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<UsersDbContext>());
    }

    private static Task<int> AddAsync(UsersDbContext db, string username)
    {
        db.Users.Add(User.Register(username, "hash"));
        return db.SaveChangesAsync();
    }

    private Task<int> CountAsync(string username) =>
        WithDatabaseAsync(api, db => db.Users.CountAsync(user => user.Username == username));

    private sealed class LoseConnectionOnce : DbTransactionInterceptor
    {
        private bool lost;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (lost)
            {
                return ValueTask.FromResult(result);
            }

            lost = true;
            throw new NpgsqlException("The connection was lost.", new IOException());
        }
    }
}
