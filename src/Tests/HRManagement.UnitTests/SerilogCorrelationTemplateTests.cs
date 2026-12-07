using HRManagement.ServiceDefaults;
using Serilog;
using Serilog.Context;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-65 (AC-15): a service's console log carries the correlation id of the request or message it handles. Found on the prod-like
/// stack: a hire's correlation id reached the gateway and Auth.Directory, whose messages name it, but HR.Core, HR.Contracts and Payroll
/// kept it only as a log-context property the console template never printed.
/// </summary>
public class SerilogCorrelationTemplateTests
{
    /// <summary>The console sink's rendering: the same template through Serilog's own output-template formatter.</summary>
    private sealed class TemplateSink(TextWriter writer) : ILogEventSink
    {
        private readonly MessageTemplateTextFormatter _formatter = new(SerilogExtensions.ConsoleTemplate);

        public void Emit(LogEvent logEvent) => _formatter.Format(logEvent, writer);
    }

    private static string Write(Action<ILogger> log)
    {
        using var writer = new StringWriter();
        using (var logger = new LoggerConfiguration()
                   .Enrich.FromLogContext()
                   .WriteTo.Sink(new TemplateSink(writer))
                   .CreateLogger())
            log(logger);
        return writer.ToString();
    }

    [Fact]
    public void A_line_written_inside_a_correlation_scope_carries_its_id()
    {
        var correlationId = Guid.NewGuid().ToString("D");

        var output = Write(logger =>
        {
            using (LogContext.PushProperty("CorrelationId", correlationId))
                logger.Information("Executed DbCommand");
        });

        Assert.Contains("Executed DbCommand", output, StringComparison.Ordinal);
        Assert.Contains(correlationId, output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_outside_any_scope_prints_no_placeholder()
    {
        var output = Write(logger => logger.Information("Startup"));

        Assert.Contains("Startup", output, StringComparison.Ordinal);
        Assert.DoesNotContain("CorrelationId", output, StringComparison.Ordinal);
    }
}
