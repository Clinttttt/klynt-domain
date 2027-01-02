using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Project.Common.Domain;

namespace Project.Common.Background;

public abstract class TimedJob(IServiceScopeFactory scopes, TimeSpan every, ILogger logger) : BackgroundService
{
    protected abstract Task<Result> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (scopes.IsPaused())
        {
            return;
        }

        using PeriodicTimer timer = new(every);
        do
        {
            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                Result done = await RunOnceAsync(scope.ServiceProvider, stoppingToken);
                if (!done.IsSuccess)
                {
                    logger.LogError(
                        "{Job} answered {Error} and runs again in {Every}.", GetType().Name, done.Error!.Code, every);
                }
            }
            catch (Exception exception) when (!stoppingToken.Ended(exception))
            {
                logger.LogError(exception, "{Job} failed and runs again in {Every}.", GetType().Name, every);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
