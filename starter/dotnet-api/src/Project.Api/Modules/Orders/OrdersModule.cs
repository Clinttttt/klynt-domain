using Project.Api.Modules.Orders.Database;
using Project.Common.Database;
using Project.Common.Web;

namespace Project.Api.Modules.Orders;

internal static class OrdersModule
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services) =>
        services
            .AddModuleDatabase<OrdersDbContext>(Schemas.Orders)
            .AddUseCases(typeof(OrdersModule));

    public static IEndpointRouteBuilder MapOrdersEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(OrdersModule));
}
