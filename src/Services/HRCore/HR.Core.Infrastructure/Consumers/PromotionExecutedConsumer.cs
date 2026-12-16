using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// PLAN-74 (P-9): an executed promotion (version 2) in HR.Core — the grade, the step and the decision's date on the open employment record,
/// the held position occupied and the old one vacated (<see cref="PromotionRecordService"/>); no line of notes. Idempotent by the inbox and
/// by the record's own state. A version 1 message (no grade code) writes nothing and is counted; existing lines of notes stay.
/// </summary>
public sealed class PromotionExecutedConsumer(PromotionRecordService records, ILogger<PromotionExecutedConsumer> logger) : IConsumer<IPromotionExecuted>
{
    public async Task Consume(ConsumeContext<IPromotionExecuted> context)
    {
        var m = context.Message;
        if (string.IsNullOrWhiteSpace(m.ToGradeCode))
        {
            HrCoreMovementMetrics.CountLegacy("promotion");
            logger.LogWarning("HR.Core: promotion {PromotionRequestId} arrived in an earlier message version; nothing is recorded.", m.PromotionRequestId);
            return;
        }

        var recorded = await records.RecordAsync(
            new PromotionRecordCommand(m.PromotionRequestId, m.EmployeeId, m.ToGradeCode, m.GradeStep, DateOnly.FromDateTime(m.EffectiveDate),
                m.HeldPositionId, m.TransitionDecisionRef),
            context.CancellationToken);
        logger.LogInformation("HR.Core: promotion {PromotionRequestId} of employee {EmployeeId} recorded ({Recorded}).",
            m.PromotionRequestId, m.EmployeeId, recorded);
    }
}
