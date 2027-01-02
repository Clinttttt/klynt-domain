using Project.Api.Modules.Inventory.Database;
using Project.Common.Database;
using Project.Common.Web;

namespace Project.Api.Modules.Inventory;

internal static class InventoryModule
{
    public static IServiceCollection AddInventoryModule(this IServiceCollection services) =>
        services
            .AddModuleDatabase<InventoryDbContext>(Schemas.Inventory)
            .AddUseCases(typeof(InventoryModule));

    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(InventoryModule));
}
