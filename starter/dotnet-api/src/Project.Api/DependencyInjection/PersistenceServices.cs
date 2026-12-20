using Microsoft.EntityFrameworkCore;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.DependencyInjection;

internal static class PersistenceServices
{
    // Local connection string: dotnet user-secrets set ConnectionStrings:Default "Host=localhost;Database=...;Username=...;Password=..."
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options => options
            // a restart or failover closes pooled connections: retry at once, then give up after about 4 seconds instead of holding requests
            .UseNpgsql(configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null))
            .UseSnakeCaseNamingConvention());
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
