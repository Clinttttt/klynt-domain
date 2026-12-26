namespace Project.Api.Common.Domain;

public abstract class BaseEntity
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
}
