using Shop.Desktop.Infrastructure;

namespace Shop.Desktop.Features.Orders;

internal sealed record ChangeQuantityCommand(Guid OrderId, int Quantity);

internal sealed class ChangeQuantityHandler(IOrderFile file)
{
    public async Task<Shop.Api.Common.Domain.Result> Handle(ChangeQuantityCommand command, CancellationToken ct)
    {
        var orders = await file.LoadAsync(ct);
        await file.SaveAsync([.. orders.Select(o => o.Id == command.OrderId ? o with { Quantity = command.Quantity } : o)], ct);
        return Shop.Api.Common.Domain.Result.Success();
    }
}
