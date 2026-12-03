using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Enums;
using HRManagement.MessageContracts.Events;
using MassTransit;
using MediatR;

namespace HR.Contracts.Infrastructure.Consumers;

/// <summary>
/// PLAN-61 (§3, G-ER-02, D-ER-4): Compliance decides, HR.Contracts carries the separation out by the decision's reference, and Payroll
/// acts only on <c>ISeparationCompleted</c>. An approved disciplinary action of type <c>Dismissal</c> (published by
/// <c>DisciplinaryApprovalOutcomeConsumer</c> on its approval, PLAN-46) opens one <c>Disciplinary</c> Draft: its source is the action
/// (<c>SourceKind=Compliance</c>, its id, <c>DisciplinaryAction:{id}</c>), its effective date the action's date in Damascus. Any other type
/// opens nothing. The same action again (a new message id) opens nothing: the source's index. Its submission confirms the decision's
/// finality in writing and takes the sensitive chain.
/// </summary>
public sealed class DisciplinaryDismissalSeparationConsumer(IMediator mediator, SeparationClock clock) : IConsumer<IDisciplinaryActionTaken>
{
    public const string Dismissal = "Dismissal";

    public async Task Consume(ConsumeContext<IDisciplinaryActionTaken> context)
    {
        var m = context.Message;
        if (!string.Equals(m.ActionType, Dismissal, StringComparison.Ordinal))
            return;

        context.ApplyExecutionContext(m.SourceSystem);
        await mediator.Send(new ProcessSeparationRequestCommand(
            m.EmployeeId,
            SeparationType.Disciplinary,
            clock.DateOf(m.IssuedAt),
            m.Notes,
            null,
            new SeparationRecordSource(SeparationSourceKind.Compliance, m.ActionId, $"DisciplinaryAction:{m.ActionId:D}")),
            context.CancellationToken);
    }
}
