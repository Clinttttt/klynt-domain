using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.EventBus;
using Project.Common.Outbox;

namespace Project.IntegrationTests.Common;

public static class EventTesting
{
    public static async Task PublishAsync<TEvent>(this WebApplicationFactory<Program> app, TEvent integrationEvent)
        where TEvent : IntegrationEvent
    {
        Result published = await app.Services.GetRequiredService<IEventBus>()
            .PublishAsync(integrationEvent, CancellationToken.None);
        Assert.True(published.IsSuccess, published.Error?.Code);
    }

    public static async Task WaitForEventsAsync(this WebApplicationFactory<Program> app)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        int? before = null;
        while (true)
        {
            (int waiting, int total) = await CountAsync(app, timeout.Token);
            if (waiting == 0 && total == before)
            {
                return;
            }

            before = waiting == 0 ? total : null;
            await Task.Delay(50, timeout.Token);
        }
    }

    private static async Task<(int Waiting, int Total)> CountAsync(
        WebApplicationFactory<Program> app, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        (int waiting, int total) = (0, 0);
        foreach (Type context in app.Services.GetRequiredService<EventRegistry>().Contexts)
        {
            DbSet<OutboxMessage> messages =
                ((EventDbContext)scope.ServiceProvider.GetRequiredService(context)).OutboxMessages;
            OutboxMessage? failed = await messages.AsNoTracking()
                .FirstOrDefaultAsync(message => message.Error != null, cancellationToken);
            Assert.True(failed is null, $"{failed?.Name} failed: {failed?.Error}");
            waiting += await messages.CountAsync(message => message.ProcessedAt == null, cancellationToken);
            total += await messages.CountAsync(cancellationToken);
        }

        return (waiting, total);
    }
}
