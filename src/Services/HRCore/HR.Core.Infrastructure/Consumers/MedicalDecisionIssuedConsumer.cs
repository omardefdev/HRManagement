using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

// INT-002: inbox handled by InboxConsumeFilter
public class MedicalDecisionIssuedConsumer : IConsumer<IMedicalDecisionIssued>
{
    private readonly HRCoreDbContext _db;
    private readonly ILogger<MedicalDecisionIssuedConsumer> _logger;

    public MedicalDecisionIssuedConsumer(HRCoreDbContext db, ILogger<MedicalDecisionIssuedConsumer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        var m = context.Message;
        if (!EventSchemaVersion.Supports(m.SchemaVersion, supportedMax: 1, _logger, nameof(IMedicalDecisionIssued)))
            return;

        var refKey = m.CorrelationId ?? m.MedicalRef;
        var marker = MedicalEmploymentEffectRules.BuildHistoryMarker("MedicalDecision", Guid.TryParse(refKey, out var gid) ? gid : m.EmployeeId);
        if (await _db.EmploymentStatusHistories.AnyAsync(
                h => h.EmployeeId == m.EmployeeId && h.Reason != null && h.Reason.Contains(marker),
                context.CancellationToken))
        {
            return;
        }

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == m.EmployeeId, context.CancellationToken);
        if (employee is null)
        {
            _logger.LogWarning("MedicalDecisionIssued: the employee of the decision was not found.");
            return;
        }

        _logger.LogInformation("HR.Core: a medical committee's decision was recorded in an employee's history ({MedicalRef}).", m.MedicalRef);

        // PLAN-61 (§2) and PLAN-78 (P-8, D-TBH-1): a committee's decision sets no status and writes no employment record here — HR.Contracts
        // opens a retirement's separation, HR.Movements an assignment request, Payroll a compensation request. One history row, an Arabic
        // line per code; the message's notes never reach it.
        var reason = MedicalEmploymentEffectRules.BuildReason(marker, MedicalEmploymentEffectRules.DecisionNote(m.MedicalRef), m.SourceSystem);
        _db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
        {
            EmployeeId = m.EmployeeId,
            OldStatus = employee.CurrentStatus.ToString(),
            NewStatus = employee.CurrentStatus.ToString(),
            ChangedAt = m.EffectiveDate,
            Reason = reason
        });

        await _db.SaveChangesAsync(context.CancellationToken);
    }
}
