using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Diagnostics;

namespace HRManagement.ServiceDefaults;

public static class SerilogExtensions
{
    /// <summary>
    /// PLAN-65 (AC-15): Serilog's console template with the correlation id the HTTP middleware and the consume filter push into the log
    /// context (empty outside a request or a message). Without it a service's console said nothing of the id it carried.
    /// </summary>
    public const string ConsoleTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {CorrelationId}{NewLine}{Exception}";

    public static IHostBuilder UseHrManagementSerilog(this IHostBuilder host)
    {
        host.UseSerilog((context, services, configuration) =>
        {
            configuration.ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithMachineName()
                .Enrich.WithEnvironmentName()
                .Enrich.WithProperty("Application", context.HostingEnvironment.ApplicationName)
                .Enrich.With<ActivityTraceEnricher>()
                // PLAN-68 (§3): last, so the request scope's RequestPath is there to redact; every sink receives the redacted value.
                .Enrich.With(new RedactedPathLogEnricher(PathSegmentRedactor.FromConfiguration(context.Configuration)))
                .WriteTo.Console(outputTemplate: ConsoleTemplate);

            var filePath = context.Configuration["Serilog:FilePath"];
            if (!string.IsNullOrEmpty(filePath))
            {
                configuration.WriteTo.File(
                    filePath,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 30,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Application} TraceId={TraceId} {Message:lj} {CorrelationId}{NewLine}{Exception}");
            }

            var seqUrl = context.Configuration["Serilog:SeqUrl"];
            if (!string.IsNullOrEmpty(seqUrl))
            {
                configuration.WriteTo.Seq(seqUrl);
            }
        });
        return host;
    }
}

/// <summary>OBS-001: push W3C TraceId/SpanId into Serilog properties.</summary>
public sealed class ActivityTraceEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null)
            return;

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TraceId", activity.TraceId.ToString()));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("SpanId", activity.SpanId.ToString()));
    }
}
