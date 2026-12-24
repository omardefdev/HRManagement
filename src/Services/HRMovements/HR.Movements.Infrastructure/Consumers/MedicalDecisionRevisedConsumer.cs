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
/// PLAN-78 (P-10): a medical committee revised a decision of limited duties or desk work. The original's request — pending → cancelled with
/// the revision's reason; accepted → marked «يحتاج قراراً» with the revision's reference; otherwise untouched. A revision that finds no
/// request (the original's message is still on its way) writes a cancelled one for that decision, so the late message opens nothing.
/// Nothing executed is reversed. Bound to the message's agency.
/// </summary>
public sealed class MedicalDecisionRevisedConsumer(
    MovementsDbContext db,
    ILogger<MedicalDecisionRevisedConsumer> logger) : IConsumer<IMedicalDecisionRevised>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionRevised> context)
    {
        var m = context.Message;
        if (MedicalDutyAdjustmentRules.KindOf(m.OriginalMedicalRef) is not MedicalDutyKind kind)
            return;

        var request = await db.MedicalDutyAdjustmentRequests.FirstOrDefaultAsync(r => r.DecisionId == m.OriginalDecisionId, context.CancellationToken);
        if (request is null)
        {
            db.MedicalDutyAdjustmentRequests.Add(new MedicalDutyAdjustmentRequest
            {
                EmployeeId = m.EmployeeId,
                DecisionId = m.OriginalDecisionId,
                Kind = kind,
                FirstDay = DateOnly.FromDateTime(m.RevisedAt),
                Status = MedicalDutyAdjustmentStatus.Cancelled,
                CancellationReason = MedicalDutyAdjustmentRules.RevisionCancelReason
            });
            await db.SaveChangesAsync(context.CancellationToken);
            logger.LogInformation("Medical decision {DecisionId} was revised before its request arrived: a cancelled request holds its place.", m.OriginalDecisionId);
            return;
        }

        if (MedicalDutyAdjustmentRules.ApplyRevision(request, m.RevisionId))
            await db.SaveChangesAsync(context.CancellationToken);
    }
}
