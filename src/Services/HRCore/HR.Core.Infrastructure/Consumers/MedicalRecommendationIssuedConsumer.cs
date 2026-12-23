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
public class MedicalRecommendationIssuedConsumer : IConsumer<IMedicalRecommendationIssued>
{
    private readonly HRCoreDbContext _db;
    private readonly ILogger<MedicalRecommendationIssuedConsumer> _logger;

    public MedicalRecommendationIssuedConsumer(HRCoreDbContext db, ILogger<MedicalRecommendationIssuedConsumer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IMedicalRecommendationIssued> context)
    {
        var m = context.Message;
        if (!EventSchemaVersion.Supports(m.SchemaVersion, supportedMax: 2, _logger, nameof(IMedicalRecommendationIssued)))
            return;

        var marker = MedicalEmploymentEffectRules.BuildHistoryMarker("MedicalRecommendation", m.RecommendationId);
        if (await _db.EmploymentStatusHistories.AnyAsync(
                h => h.EmployeeId == m.EmployeeId && h.Reason != null && h.Reason.Contains(marker),
                context.CancellationToken))
        {
            return;
        }

        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == m.EmployeeId, context.CancellationToken);
        if (employee is null)
        {
            _logger.LogWarning("MedicalRecommendationIssued: the employee of the recommendation was not found.");
            return;
        }

        _logger.LogInformation("HR.Core: a single medical recommendation was recorded in an employee's history.");

        // PLAN-61 (§2, §5, D-TBH-1) and PLAN-78 (P-8): a single doctor's recommendation opens no separation, changes no status and writes no
        // employment record, whatever its type: one history row says it waits for the committee. Its details never reach it.
        var reason = MedicalEmploymentEffectRules.BuildReason(
            marker, MedicalEmploymentEffectRules.RecommendationHistoryNote(), m.SourceSystem);
        _db.EmploymentStatusHistories.Add(new EmploymentStatusHistory
        {
            EmployeeId = m.EmployeeId,
            OldStatus = employee.CurrentStatus.ToString(),
            NewStatus = employee.CurrentStatus.ToString(),
            ChangedAt = m.IssuedAt,
            Reason = reason
        });

        await _db.SaveChangesAsync(context.CancellationToken);
    }
}
