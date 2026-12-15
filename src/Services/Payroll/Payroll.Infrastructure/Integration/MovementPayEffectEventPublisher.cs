using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Payroll.Application.Abstractions;

namespace Payroll.Infrastructure.Integration;

/// <summary>
/// PLAN-73: stages <c>IMovementPayEffectApplied</c> in the outbox of <c>PayrollDbContext</c> (inside a consumer, the consumer outbox of its
/// transaction). Nothing is saved here: the movement service's one <c>SaveChanges</c> writes it.
/// </summary>
public sealed class MovementPayEffectEventPublisher(IPublishEndpoint publish) : IMovementPayEffectEventPublisher
{
    [StagesOutboxMessages]
    public Task PublishAppliedAsync(MovementPayEffectAppliedEvent message, CancellationToken ct) =>
        publish.Publish<IMovementPayEffectApplied>(new
        {
            message.MovementType,
            message.MovementRequestId,
            message.EmployeeId,
            message.Outcome,
            message.NoChangeReason,
            message.ChangeRequestId,
            message.EffectiveDate,
            message.AppliedFrom,
            message.PayGradeCodeBefore,
            message.PayGradeCodeAfter,
            message.BaseSalaryBefore,
            message.BaseSalaryAfter,
            message.OrgUnitBeforeId,
            message.OrgUnitAfterId,
            message.RegimeCodeBefore,
            message.RegimeCodeAfter,
            message.PendingRetroAmount,
            message.PendingFrom,
            message.PendingTo,
            message.OccurredAt,
        }, ct);
}
