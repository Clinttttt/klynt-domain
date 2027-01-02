namespace Project.Common.Domain;

public abstract partial class Entity
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
}
