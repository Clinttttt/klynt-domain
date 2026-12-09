namespace Project.Api.Domain.Common;

public abstract class BaseEntity
{
    public Guid Id { get; private init; } = Guid.CreateVersion7();
}
