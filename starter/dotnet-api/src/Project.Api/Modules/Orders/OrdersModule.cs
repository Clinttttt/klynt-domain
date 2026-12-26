using Project.Api.Common.Web;

namespace Project.Api.Modules.Orders;

internal static class OrdersModule
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services) =>
        services.AddUseCases(typeof(OrdersModule));

    public static IEndpointRouteBuilder MapOrdersEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(OrdersModule));
}
