namespace Project.Common.Domain;

public abstract partial class Entity
{
    private readonly List<DomainEvent> domainEvents = [];

    public IReadOnlyList<DomainEvent> GetDomainEvents() => domainEvents;

    protected void Raise(DomainEvent domainEvent) => domainEvents.Add(domainEvent);
}
