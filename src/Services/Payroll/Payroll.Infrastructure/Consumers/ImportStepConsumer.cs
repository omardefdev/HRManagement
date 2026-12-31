using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payroll.Infrastructure.Imports;

namespace Payroll.Infrastructure.Consumers;

/// <summary>PLAN-82 (P-5, P-7): the next step of a file of salaries or of a bank's file, in this message's own transaction.</summary>
public sealed class ImportStepConsumer(ImportBatches batches, PayImport pay, BankFileImport bank, ILogger<ImportStepConsumer> logger)
    : IConsumer<IImportStepRequested>
{
    public const string ServiceKey = "payroll";

    public async Task Consume(ConsumeContext<IImportStepRequested> context)
    {
        if (!string.Equals(context.Message.ServiceKey, ServiceKey, StringComparison.Ordinal))
            return;
        var (id, ct) = (context.Message.BatchId, context.CancellationToken);
        logger.LogInformation("Import step for batch {BatchId}", id);
        var kind = await batches.Batches.Where(b => b.Id == id).Select(b => (ImportBatchKind?)b.Kind).FirstOrDefaultAsync(ct);
        if (kind == ImportBatchKind.PayAndAccounts)
            await pay.RunStepAsync(id, ct);
        else if (kind == ImportBatchKind.BankConfirmation)
            await bank.RunStepAsync(id, ct);
    }
}
