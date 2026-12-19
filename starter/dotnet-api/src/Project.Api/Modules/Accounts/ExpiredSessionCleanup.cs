using Microsoft.EntityFrameworkCore;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Modules.Accounts;

// Deletes expired sessions in batches a minute after the API starts and once a day after, so the rows of users who never
// come back do not pile up. Safe on several servers: a second run finds nothing left to delete.
internal sealed class ExpiredSessionCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ExpiredSessionCleanup> log) : BackgroundService
{
    private const int BatchSize = 1000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);   // out of the way of startup, and of tests that migrate after it
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);
        do
        {
            try { await RunAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)   // a failed run waits for the next one; it never stops the API
            { log.LogWarning(ex, "Deleting expired sessions failed; the next run is in a day."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<AppDbContext>().AccountSessions;
        var now = clock.GetUtcNow();
        int deleted, total = 0;
        do
        {
            deleted = await sessions.Where(s => s.ExpiresAt <= now).OrderBy(s => s.Id).Take(BatchSize).ExecuteDeleteAsync(ct);
            total += deleted;
        } while (deleted == BatchSize);
        return total;
    }
}
