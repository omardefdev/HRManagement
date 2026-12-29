using HRManagement.MessageContracts.Commands;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Records.Archive.Infrastructure.ExportJobs;

/// <summary>
/// Runs a job in a scope of its own: the bus runs a consumer inside its outbox's transaction, where a job's progress would be seen by nobody
/// and a cancel would wait until the job had ended.
/// </summary>
public sealed class ExportJobRequestedConsumer(IServiceScopeFactory scopes, ILogger<ExportJobRequestedConsumer> logger) : IConsumer<IExportJobRequested>
{
    public async Task Consume(ConsumeContext<IExportJobRequested> context)
    {
        var msg = context.Message;
        if (!string.Equals(msg.ServiceKey, ArchiveExportJobService.ServiceKey, StringComparison.OrdinalIgnoreCase))
            return;
        logger.LogInformation("FUN-006/PERF-004 archive export {JobId}", msg.JobId);
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IArchiveExportJobService>().ProcessAsync(msg.JobId, context.CancellationToken);
    }
}
