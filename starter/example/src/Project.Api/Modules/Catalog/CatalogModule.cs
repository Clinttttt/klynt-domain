using Project.Api.Modules.Catalog.Contracts;
using Project.Api.Modules.Catalog.Database;
using Project.Api.Modules.Catalog.Features.Products;
using Project.Common.Database;
using Project.Common.Web;

namespace Project.Api.Modules.Catalog;

internal static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services) =>
        services
            .AddModuleDatabase<CatalogDbContext>(Schemas.Catalog)
            .AddUseCases(typeof(CatalogModule))
            .AddScoped<ICatalogPublicApi, CatalogPublicApi>();

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(CatalogModule));
}
