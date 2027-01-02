namespace Project.Common.Events;

internal static class Stopping
{
    public static bool Ended(this CancellationToken stoppingToken, Exception exception) =>
        exception is OperationCanceledException && stoppingToken.IsCancellationRequested;
}
