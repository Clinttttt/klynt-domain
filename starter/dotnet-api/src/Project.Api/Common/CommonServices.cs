using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Web;

namespace Project.Api.Common;

internal static class CommonServices
{
    public static IServiceCollection AddCommon(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddWeb()
            .AddDatabase(configuration)
            .AddJwtAuthentication(configuration)
            .AddTrustedProxyForwarding(configuration)
            .AddRateLimiting(configuration)
            .AddTelemetry(configuration);

    private static IServiceCollection AddWeb(this IServiceCollection services)
    {
        ValidatorOptions.Global.PropertyNameResolver = (_, member, _) =>
            member is null ? null : JsonNamingPolicy.CamelCase.ConvertName(member.Name);
        ValidatorOptions.Global.DefaultRuleLevelCascadeMode = CascadeMode.Stop;

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddSingleton(TimeProvider.System);
        return services.AddOpenApi();
    }

    private static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null))
            .UseSnakeCaseNamingConvention());
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
