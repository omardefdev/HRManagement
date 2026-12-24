using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// PLAN-78 (P-10): a medical committee revised one of its decisions — one history row for the employee, an Arabic line, no status and no
/// employment record. Its marker (the revision's id) makes a second delivery change nothing. Bound to the message's agency.
/// </summary>
// INT-002: inbox handled by InboxConsumeFilter
public class MedicalDecisionRevisedConsumer(HRCoreDbContext db, ILogger<MedicalDecisionRevisedConsumer> logger) : IConsumer<IMedicalDecisionRevised>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionRevised> context)
    {
        var m = context.Message;
        if (!EventSchemaVersion.Supports(m.SchemaVersion, supportedMax: 1, logger, nameof(IMedicalDecisionRevised)))
            return;

        var marker = MedicalEmploymentEffectRules.BuildHistoryMarker("MedicalDecisionRevised", m.RevisionId);
        if (await db.EmploymentStatusHistories.AnyAsync(
                h => h.EmployeeId == m.EmployeeId && h.Reason != null && h.Reason.Contains(marker), context.CancellationToken))
            return;

        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == m.EmployeeId, context.CancellationToken);
        if (employee is null)
        {
            logger.LogWarning("MedicalDecisionRevised: the employee of the revision was not found.");
            return;
        }

        db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
        {
            EmployeeId = m.EmployeeId,
            OldStatus = employee.CurrentStatus.ToString(),
            NewStatus = employee.CurrentStatus.ToString(),
            ChangedAt = m.RevisedAt,
            Reason = MedicalEmploymentEffectRules.BuildReason(marker, MedicalEmploymentEffectRules.RevisionNote, m.SourceSystem)
        });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
