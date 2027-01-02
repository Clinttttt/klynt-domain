namespace Project.Common.Events;

public sealed class InboxMessage(Guid eventId, string handler, DateTimeOffset processedAt)
{
    public Guid EventId { get; private init; } = eventId;
    public string Handler { get; private init; } = handler;
    public DateTimeOffset ProcessedAt { get; private init; } = processedAt;
}
