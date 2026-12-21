namespace Shop.Desktop.Infrastructure;

internal interface IOrderFile
{
    Task<IReadOnlyList<OrderRecord>> LoadAsync(CancellationToken ct);
    Task SaveAsync(IReadOnlyList<OrderRecord> orders, CancellationToken ct);
}

internal sealed record OrderRecord(Guid Id, string Reference, int Quantity, string Status);
