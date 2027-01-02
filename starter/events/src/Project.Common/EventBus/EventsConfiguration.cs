using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Project.Common.Outbox;

namespace Project.Common.EventBus;

public static class EventsConfiguration
{
    public static IServiceCollection AddEvents(this IServiceCollection services, Assembly modules)
    {
        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(OutboxWorker.TelemetryName));
        services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(OutboxWorker.TelemetryName));
        return services
            .AddSingleton(new EventRegistry(modules))
            .AddSingleton<IEventBus, InMemoryEventBus>()
            .AddHostedService<OutboxWorker>();
    }
}
