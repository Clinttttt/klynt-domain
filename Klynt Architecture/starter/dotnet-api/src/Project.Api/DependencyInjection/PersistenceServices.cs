using Microsoft.EntityFrameworkCore;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.DependencyInjection;

internal static class PersistenceServices
{
    // Local connection string: dotnet user-secrets set ConnectionStrings:Default "Host=localhost;Database=...;Username=...;Password=..."
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(configuration.GetConnectionString("Default"))
            .UseSnakeCaseNamingConvention());
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
