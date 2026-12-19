using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Project.Api.DependencyInjection;

// Metrics, traces and logs over OTLP, only when OTEL_EXPORTER_OTLP_ENDPOINT is set (compose.yaml points it at the dashboard).
// Npgsql and the .NET runtime (CPU, thread-pool queue) publish their own data; they are switched on by name, with no package.
internal static class TelemetryServices
{
    public static WebApplicationBuilder AddTelemetry(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"])) return builder;

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
            .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation().AddMeter("Npgsql", "System.Runtime"))
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation().AddSource("Npgsql"))
            .WithLogging()
            .UseOtlpExporter();
        return builder;
    }
}
