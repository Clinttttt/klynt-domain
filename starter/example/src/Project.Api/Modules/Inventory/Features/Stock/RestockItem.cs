using FluentValidation;
using Project.Api.Modules.Inventory.Database;
using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Api.Modules.Users.Contracts;
using Project.Common;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Inventory.Features.Stock;

internal sealed record RestockItemCommand(Guid ProductId, int Quantity);

internal sealed class RestockItemCommandValidator : AbstractValidator<RestockItemCommand>
{
    public RestockItemCommandValidator()
    {
        RuleFor(command => command.ProductId).NotEmpty();
        RuleFor(command => command.Quantity).InclusiveBetween(1, StockItem.MaxQuantity);
    }
}

internal sealed class RestockItemCommandHandler(InventoryDbContext db, IValidator<RestockItemCommand> validator)
{
    public async Task<Result> Handle(RestockItemCommand command, CancellationToken cancellationToken) =>
        await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError
            ? validationError
            : await db.InTransactionAsync(() => RestockAsync(command, cancellationToken), cancellationToken);

    private async Task<Result> RestockAsync(RestockItemCommand command, CancellationToken cancellationToken)
    {
        List<StockItem> stockItems = await db.StockItems.LockAsync([command.ProductId], cancellationToken);
        StockItem? stockItem = stockItems.SingleOrDefault();
        if (stockItem is null)
        {
            return StockItemErrors.NotFound(command.ProductId);
        }

        Result restocked = stockItem.Restock(command.Quantity);
        if (restocked.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return restocked;
    }
}

internal sealed class RestockItemEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/inventory/restock", async (
            RestockItemCommand command,
            RestockItemCommandHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).ToHttpResult())
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
}
