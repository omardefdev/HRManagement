using HRManagement.ServiceDefaults.Messaging;

namespace Payroll.Application.Abstractions;

/// <summary>
/// PLAN-73 (P-4): stages <c>IMovementPayEffectApplied</c> in the outbox. Nothing is saved here: the movement service's one
/// <c>SaveChanges</c> writes the outbox row with the effect row, the applier's version and its change request.
/// </summary>
public interface IMovementPayEffectEventPublisher
{
    [StagesOutboxMessages]
    Task PublishAppliedAsync(MovementPayEffectAppliedEvent message, CancellationToken ct);
}

/// <summary>What Payroll did with a movement's pay: «Applied», «NoChange» or «Compensated», and the values before and after.</summary>
public sealed record MovementPayEffectAppliedEvent(
    string MovementType,
    Guid MovementRequestId,
    Guid EmployeeId,
    string Outcome,
    string? NoChangeReason,
    Guid? ChangeRequestId,
    DateOnly EffectiveDate,
    DateOnly? AppliedFrom,
    string? PayGradeCodeBefore,
    string? PayGradeCodeAfter,
    decimal? BaseSalaryBefore,
    decimal? BaseSalaryAfter,
    Guid? OrgUnitBeforeId,
    Guid? OrgUnitAfterId,
    string? RegimeCodeBefore,
    string? RegimeCodeAfter,
    decimal? PendingRetroAmount,
    DateOnly? PendingFrom,
    DateOnly? PendingTo,
    DateTime OccurredAt);
