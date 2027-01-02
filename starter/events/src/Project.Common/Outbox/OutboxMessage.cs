using System.Diagnostics;
using System.Text.Json;
using Project.Common.Domain;
using Project.Common.EventBus;

namespace Project.Common.Outbox;

public sealed class OutboxMessage
{
    public const int MaxAttempts = 10;
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private OutboxMessage() { }

    public Guid Id { get; private init; }
    public string Name { get; private init; } = "";
    public string Content { get; private init; } = "";
    public string? TraceId { get; private init; }
    public int Attempts { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? Error { get; private set; }

    public static OutboxMessage Create(DomainEvent domainEvent) => new()
    {
        Id = domainEvent.Id,
        Name = EventRegistry.NameOf(domainEvent.GetType()),
        Content = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
        TraceId = Activity.Current?.Id,
    };

    public void Succeed(DateTimeOffset now)
    {
        Attempts++;
        ProcessedAt = now;
        Error = null;
    }

    public void Fail(string error, DateTimeOffset now)
    {
        Attempts++;
        NextAttemptAt = now + RetryDelay;
        Error = error;
    }
}
