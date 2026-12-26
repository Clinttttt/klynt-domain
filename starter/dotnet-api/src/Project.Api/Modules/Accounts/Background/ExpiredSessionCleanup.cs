using Project.Api.Modules.Accounts.Features.DeleteExpiredSessions;

namespace Project.Api.Modules.Accounts.Background;

internal sealed class ExpiredSessionCleanup(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<ExpiredSessionCleanup> log) : BackgroundService
{
    private readonly TimeSpan interval = configuration.GetValue("SessionCleanupInterval", TimeSpan.FromHours(1));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Handler>().Handle(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "Deleting expired sessions failed. Next try in {Interval}.", interval);
            }
        }
    }
}
