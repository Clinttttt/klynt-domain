using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Project.Common.Background;

internal static class BackgroundWork
{
    public static bool IsPaused(this IServiceScopeFactory scopes)
    {
        using IServiceScope scope = scopes.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IConfiguration>().GetValue<bool>("BackgroundWork:Paused");
    }

    public static bool Ended(this CancellationToken stoppingToken, Exception exception) =>
        exception is OperationCanceledException && stoppingToken.IsCancellationRequested;
}
