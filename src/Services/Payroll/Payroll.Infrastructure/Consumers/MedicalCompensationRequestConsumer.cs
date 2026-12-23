using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Services;

namespace Payroll.Infrastructure.Consumers;

/// <summary>
/// PLAN-78 (P-9, D-78-2): Payroll's consumer of a medical committee's approved decision. A compensation opens one request with the
/// decision's explicit amount and legal reference — the inbox receipt staged with the row, as AttendanceSummaryPublishedConsumer stages
/// its own; the unique index per agency and decision makes the same decision under a new message id change nothing. It replaces the
/// consumer of a single recommendation, which paid a configured default with nobody's approval. Bound to the message's agency.
/// </summary>
public sealed class MedicalCompensationRequestConsumer(PayrollDbContext db, MedicalCompensationService service) : IConsumer<IMedicalDecisionIssued>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(MedicalCompensationRequestConsumer), context.CancellationToken))
            return;

        var messageId = context.MessageId?.ToString();
        await service.OpenAsync(
            context.Message,
            () =>
            {
                if (!string.IsNullOrEmpty(messageId))
                    db.StageReceipt(messageId, nameof(MedicalCompensationRequestConsumer), IntegrationMessageInboxExtensions.ResolveInboxTenantId());
            },
            context.CancellationToken);
    }
}
