using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.MessageContracts.Commands;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// PLAN-74 (P-6): HR.Core holds a free funded position of the target grade for an approved promotion and answers HR.Movements — held (the
/// position) or refused (its reason) — in the consumer's transaction (the outbox), bound to the message's agency. A redelivery finds the
/// request's row and answers the same.
/// </summary>
public sealed class HoldPromotionPositionConsumer(PromotionPositionHoldService holds, ILogger<HoldPromotionPositionConsumer> logger)
    : IConsumer<IHoldPromotionPosition>
{
    public async Task Consume(ConsumeContext<IHoldPromotionPosition> context)
    {
        var m = context.Message;
        var outcome = await holds.HoldAsync(m.PromotionRequestId, m.EmployeeId, m.ToGradeCode, m.EffectiveDate, context.CancellationToken);
        if (outcome.Held)
        {
            await context.Publish<IPromotionPositionHeld>(new
            {
                m.PromotionRequestId,
                m.EmployeeId,
                FundedPositionId = outcome.PositionId!.Value,
                PositionCode = outcome.PositionCode ?? string.Empty,
                m.CorrelationId,
                m.TenantId,
            });
            logger.LogInformation("Promotion {PromotionRequestId}: position {PositionId} held.", m.PromotionRequestId, outcome.PositionId);
            return;
        }

        await context.Publish<IPromotionPositionHoldRefused>(new
        {
            m.PromotionRequestId,
            m.EmployeeId,
            Reason = outcome.Refusal ?? PromotionPositionHoldService.NoVacancyLeft,
            m.CorrelationId,
            m.TenantId,
        });
        logger.LogInformation("Promotion {PromotionRequestId}: no position held.", m.PromotionRequestId);
    }
}

/// <summary>PLAN-74 (P-6, P-10): a rejection or a cancellation releases the promotion's hold; a release of nothing is recorded.</summary>
public sealed class ReleasePromotionPositionConsumer(PromotionPositionHoldService holds, ILogger<ReleasePromotionPositionConsumer> logger)
    : IConsumer<IReleasePromotionPosition>
{
    public async Task Consume(ConsumeContext<IReleasePromotionPosition> context)
    {
        var m = context.Message;
        var released = await holds.ReleaseAsync(m.PromotionRequestId, m.EmployeeId, m.Reason, context.CancellationToken);
        logger.LogInformation("Promotion {PromotionRequestId}: hold released ({Released}).", m.PromotionRequestId, released);
    }
}
