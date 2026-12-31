using HR.Core.Infrastructure.Imports;
using HRManagement.MessageContracts.Commands;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>PLAN-82 (P-5): the next step of an import of units and employees, in this message's own transaction.</summary>
public sealed class ImportStepConsumer(AgencyImport import, ILogger<ImportStepConsumer> logger) : IConsumer<IImportStepRequested>
{
    public const string ServiceKey = "hr-core";

    public async Task Consume(ConsumeContext<IImportStepRequested> context)
    {
        if (!string.Equals(context.Message.ServiceKey, ServiceKey, StringComparison.Ordinal))
            return;
        logger.LogInformation("Import step for batch {BatchId}", context.Message.BatchId);
        await import.RunStepAsync(context.Message.BatchId, context.CancellationToken);
    }
}
