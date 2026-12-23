using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Movements.Infrastructure.Consumers;

/// <summary>
/// PLAN-78 (P-8, D-TBH-1): a medical committee's approved decision of limited duties or desk work opens one assignment request for the
/// movements office — unique per agency and decision, so a second delivery (or the same decision under a new message id) changes nothing.
/// A message with no decision id is logged and dropped. A request a revision already cancelled (its message came first) stays cancelled:
/// the late decision opens nothing. Bound to the message's agency (X-Tenant-ID).
/// </summary>
public sealed class MedicalDutyAdjustmentConsumer(
    MovementsDbContext db,
    ILogger<MedicalDutyAdjustmentConsumer> logger) : IConsumer<IMedicalDecisionIssued>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        var m = context.Message;
        if (MedicalDutyAdjustmentRules.KindOf(m.MedicalRef) is not MedicalDutyKind kind)
            return;
        if (m.DecisionId is not Guid decisionId)
        {
            logger.LogWarning("A medical assignment decision arrived with no decision id: dropped, nothing opened.");
            return;
        }

        if (await db.MedicalDutyAdjustmentRequests.AnyAsync(r => r.DecisionId == decisionId, context.CancellationToken))
            return;

        db.MedicalDutyAdjustmentRequests.Add(new MedicalDutyAdjustmentRequest
        {
            EmployeeId = m.EmployeeId,
            DecisionId = decisionId,
            Kind = kind,
            FirstDay = DateOnly.FromDateTime(m.EffectiveDate),
            ReviewDay = m.ReviewDate is DateTime review ? DateOnly.FromDateTime(review) : null,
            Status = MedicalDutyAdjustmentStatus.Pending
        });
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogInformation("A medical assignment request was opened for decision {DecisionId}.", decisionId);
    }
}
