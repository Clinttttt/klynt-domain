using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Project.Common.Database;

internal sealed class DatabaseHealthCheck(IEnumerable<ModuleDbContext> modules) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await modules.First().Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database does not answer.");
}
