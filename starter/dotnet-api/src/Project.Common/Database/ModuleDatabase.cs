using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Project.Common.Database;

public static class ModuleDatabase
{
    private static readonly TimeSpan LongestMigrationStep = TimeSpan.FromHours(1);

    public static IServiceCollection AddModuleDatabase<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((provider, options) => options
            .UseNpgsql(
                provider.GetRequiredService<IConfiguration>().GetConnectionString("Default"),
                npgsql => npgsql
                    .EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null)
                    .MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema))
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(warnings => warnings.Throw(CoreEventId.RowLimitingOperationWithoutOrderByWarning)));
        return services.AddScoped<ModuleDbContext>(provider => provider.GetRequiredService<TContext>());
    }

    public static async Task ApplyModuleMigrationsAsync(this IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        foreach (ModuleDbContext db in scope.ServiceProvider.GetServices<ModuleDbContext>())
        {
            if (db.Database.GetMigrations().Any() || HasOwnTables(db))
            {
                db.Database.SetCommandTimeout(LongestMigrationStep);
                await db.Database.MigrateAsync();
            }
        }
    }

    private static bool HasOwnTables(ModuleDbContext db) =>
        db.Model.GetEntityTypes().Any(entity => entity.ClrType.Assembly != typeof(ModuleDbContext).Assembly);
}
