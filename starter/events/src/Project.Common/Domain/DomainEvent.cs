namespace Project.Common.Domain;

public abstract record DomainEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EventNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
