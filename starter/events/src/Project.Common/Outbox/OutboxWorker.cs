using System.Diagnostics.Metrics;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using Project.Common.Background;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Common.Outbox;

internal sealed class OutboxWorker(
    IServiceScopeFactory scopes, EventRegistry registry, TimeProvider timeProvider, ILogger<OutboxWorker> logger)
    : BackgroundService
{
    public const string TelemetryName = "Events";

    private static readonly ActivitySource Traces = new(TelemetryName);
    private static readonly Counter<long> GivenUp = new Meter(TelemetryName).CreateCounter<long>("events.given_up");
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CleanEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        scopes.IsPaused()
            ? Task.CompletedTask
            : Task.WhenAll(registry.Contexts.Select(context => RunAsync(context, stoppingToken)));

    private async Task RunAsync(Type context, CancellationToken stoppingToken)
    {
        long cleanedAt = 0;
        TimeSpan pause = TimeSpan.Zero;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (cleanedAt == 0 || Stopwatch.GetElapsedTime(cleanedAt) > CleanEvery)
                {
                    await DeleteOldMessagesAsync(context, stoppingToken);
                    cleanedAt = Stopwatch.GetTimestamp();
                }

                bool found = await ProcessNextAsync(context, stoppingToken);
                pause = found ? TimeSpan.Zero : PollEvery;
            }
            catch (Exception exception) when (!stoppingToken.Ended(exception))
            {
                logger.LogError(exception, "The outbox of {Context} cannot be read.", context.Name);
                pause = TimeSpan.FromSeconds(Math.Clamp(pause.TotalSeconds * 2, 1, LongestPause.TotalSeconds));
            }

            await Task.Delay(pause, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task<bool> ProcessNextAsync(Type context, CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EventDbContext db = (EventDbContext)scope.ServiceProvider.GetRequiredService(context);
        Result<bool> found = await db.InTransactionAsync<Result<bool>>(async () =>
        {
            OutboxMessage? message = await ClaimNextAsync(db, stoppingToken);
            if (message is null)
            {
                return false;
            }

            await HandleAsync(message, stoppingToken);
            await db.SaveChangesAsync(stoppingToken);
            return true;
        }, stoppingToken);
        return found.Value;
    }

    private async Task<OutboxMessage?> ClaimNextAsync(EventDbContext db, CancellationToken stoppingToken)
    {
        using IDisposable withoutTrace = SuppressInstrumentationScope.Begin();
        return await db.ClaimNextAsync(registry.Names, timeProvider.GetUtcNow(), stoppingToken);
    }

    private async Task HandleAsync(OutboxMessage message, CancellationToken stoppingToken)
    {
        using Activity? activity = Traces.StartActivity(message.Name, ActivityKind.Consumer, message.TraceId);
        try
        {
            (Type eventType, Type handlerType) = registry.Find(message.Name);
            DomainEvent domainEvent = (DomainEvent)JsonSerializer.Deserialize(message.Content, eventType)!;
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            IDomainEventHandler handler = (IDomainEventHandler)scope.ServiceProvider.GetRequiredService(handlerType);
            Result handled = await handler.Handle(domainEvent, stoppingToken);
            if (handled.IsSuccess)
            {
                message.Succeed(timeProvider.GetUtcNow());
                return;
            }

            Fail(message, activity, $"{handled.Error!.Code}: {handled.Error.Message}", null);
        }
        catch (Exception exception) when (!stoppingToken.Ended(exception))
        {
            Fail(message, activity, exception.Message, exception);
        }
    }

    private void Fail(OutboxMessage message, Activity? activity, string error, Exception? exception)
    {
        activity?.SetStatus(ActivityStatusCode.Error, error);
        message.Fail(error, timeProvider.GetUtcNow());
        if (message.Attempts < OutboxMessage.MaxAttempts)
        {
            logger.LogWarning(
                exception, "Event {Name} {Id} failed and is tried again: {Error}", message.Name, message.Id, error);
            return;
        }

        GivenUp.Add(1, new KeyValuePair<string, object?>("event", message.Name));
        logger.LogError(
            exception, "Event {Name} {Id} failed for the last time: {Error}", message.Name, message.Id, error);
    }

    private async Task DeleteOldMessagesAsync(Type context, CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EventDbContext db = (EventDbContext)scope.ServiceProvider.GetRequiredService(context);
        DateTimeOffset before = timeProvider.GetUtcNow() - KeepFor;
        await db.OutboxMessages.Where(message => message.ProcessedAt < before).ExecuteDeleteAsync(stoppingToken);
        await db.InboxMessages.Where(message => message.ProcessedAt < before).ExecuteDeleteAsync(stoppingToken);
    }
}
