using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Services;

namespace Payroll.Infrastructure.Consumers;

/// <summary>
/// PLAN-78 (P-10): a medical committee revised a compensation decision — the request and its adjustment follow
/// (<see cref="MedicalCompensationService.ApplyRevisionAsync"/>), the inbox receipt staged with the change. Bound to the message's agency.
/// </summary>
public sealed class MedicalDecisionRevisedConsumer(PayrollDbContext db, MedicalCompensationService service) : IConsumer<IMedicalDecisionRevised>
{
    public async Task Consume(ConsumeContext<IMedicalDecisionRevised> context)
    {
        if (await db.ShouldSkipAsync(context, nameof(MedicalDecisionRevisedConsumer), context.CancellationToken))
            return;

        var messageId = context.MessageId?.ToString();
        await service.ApplyRevisionAsync(
            context.Message,
            () =>
            {
                if (!string.IsNullOrEmpty(messageId))
                    db.StageReceipt(messageId, nameof(MedicalDecisionRevisedConsumer), IntegrationMessageInboxExtensions.ResolveInboxTenantId());
            },
            context.CancellationToken);
    }
}
