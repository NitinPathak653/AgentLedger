using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace AgentLedger.ServiceDefaults;

/// <summary>
/// Step 18: what every program of AgentLedger reports about itself, and where it sends it. Without the variable
/// OTEL_EXPORTER_OTLP_ENDPOINT it sends nothing, so the tests and "dotnet run" work as before. Aspire sets it for us.
/// </summary>
public static class Telemetry
{
    private static bool HasReceiver => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT"));

    /// <summary>For a web server: traces, metrics, and everything that it writes with ILogger.</summary>
    public static void AddTelemetry(this IHostApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(logs => logs.IncludeFormattedMessage = true);
        Configure(builder.Services.AddOpenTelemetry());
    }

    /// <summary>For a console program. Dispose it at the end: that sends what is still waiting.</summary>
    public static IDisposable Start(string program) =>
        OpenTelemetrySdk.Create(telemetry => Configure(telemetry.ConfigureResource(r => r.AddService(program))));

    private static void Configure(IOpenTelemetryBuilder telemetry)
    {
        telemetry
            .WithTracing(traces => traces
                .AddSource("AgentLedger.*")                     // our own spans, and those of our models
                .AddSource("Npgsql")                            // every SQL command
                .AddAspNetCoreInstrumentation(web => web.Filter = request => request.Request.Path != "/health")
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter("AgentLedger.*")
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation());

        if (HasReceiver) telemetry.UseOtlpExporter();
    }
}