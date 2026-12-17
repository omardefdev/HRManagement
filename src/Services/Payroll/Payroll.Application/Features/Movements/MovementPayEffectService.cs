using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Features.Movements;

/// <summary>What the approver approved (P-9): carried to the execution for comparison, never as an instruction to pay.</summary>
public sealed record ApprovedPayEstimate(string? NewGradeCode, decimal? NewBaseSalary, DateOnly? StartsFrom);

/// <summary>A transfer's party step, as the saga sends it (the decision's date; an earlier-version message gives its execution's day).</summary>
public sealed record TransferPayEffectCommand(
    Guid TransferRequestId,
    Guid EmployeeId,
    Guid FromOrgUnitId,
    Guid ToOrgUnitId,
    DateOnly EffectiveDate,
    string? TargetPayGradeCode,
    string? PayrollRegimeCode,
    DateTime ExecutedAt,
    bool FromEarlierVersion,
    ApprovedPayEstimate? Approved);

/// <summary>
/// PLAN-74 (P-8): a promotion's party step, as the saga sends it — the execution attempt (the row's movement reference), the request, the
/// decision's date, the two grade codes and the estimate the approval stored.
/// </summary>
public sealed record PromotionPayEffectCommand(
    Guid PromotionRequestId,
    Guid ExecutionId,
    Guid EmployeeId,
    DateOnly EffectiveDate,
    string FromGradeCode,
    string ToGradeCode,
    DateTime ExecutedAt,
    ApprovedPayEstimate? Approved);

/// <summary>The party step's acknowledgement evidence, and whether the row was already there (a redelivery, a resume).</summary>
public sealed record MovementPayEffectResult(string Evidence, bool Replayed, Guid? ChangeRequestId = null);

/// <summary>A refusal of the party step (its text is the party's fault reason): nothing was applied.</summary>
public sealed class MovementPayEffectRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// PLAN-73 (P-4, P-5, P-6, P-7): <b>the one point of application</b> of a movement's pay effect in Payroll. Only the saga's party consumers
/// call it (<c>Mov073SingleApplyArchitectureTests</c>); the final events only ask <see cref="HasEffectAsync"/>.
/// <list type="bullet">
/// <item>The request's <see cref="MovementPayEffect"/> row is claimed first, under its unique index: a second caller — a redelivery, a resume
/// after a timeout, the same command twice at once — finds it and returns its outcome without doing anything.</item>
/// <item>The change is one system change of the salary-change applier (source «نقل», reference <c>TransferRequest:{id}</c>, the date of
/// P-6), staged with the row's outcome and <c>IMovementPayEffectApplied</c>, and written by one save; the party's acknowledgement commits in
/// the same transaction (the consumer outbox). No field of a profile is assigned here, and no <see cref="PayrollAdjustment"/> is made.</item>
/// <item>A secondment changes no pay (D-MOV-6): «no change», whatever <c>SecondmentAllowancePercent</c> holds.</item>
/// <item>A compensation restores the values before by one reverse change (source «تصحيح»), once, and only while the profile in force is
/// still the transfer's version.</item>
/// </list>
/// </summary>
public sealed class MovementPayEffectService(
    IPayrollRepository repository,
    MovementPayPlanner planner,
    IPayProfileChangeApplier applier,
    IMovementPayEffectEventPublisher events,
    IPayrollCalendar calendar,
    ILogger<MovementPayEffectService>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<MovementPayEffectService>.Instance;

    public const string TransferNoChangeEvidence = "payroll:transfer:no-change";
    public const string TransferCompensateNoneEvidence = "payroll:transfer-compensate:none";
    public const string SecondmentNoChangeEvidence = "payroll:secondment:no-change";
    public const string SecondmentCompensateNoneEvidence = "payroll:secondment-compensate:none";

    public static string TransferEvidence(Guid changeRequestId) => $"payroll:transfer:{changeRequestId:D}";

    public static string TransferCompensateEvidence(Guid changeRequestId) => $"payroll:transfer-compensate:{changeRequestId:D}";

    public const string PromotionCompensateNoneEvidence = "payroll:promotion-compensate:none";

    public static string PromotionEvidence(Guid changeRequestId) => $"payroll:promotion:{changeRequestId:D}";

    public static string PromotionCompensateEvidence(Guid changeRequestId) => $"payroll:promotion-compensate:{changeRequestId:D}";

    private static string CompensateEvidence(MovementPayEffectKind kind, Guid changeRequestId) =>
        kind == MovementPayEffectKind.Promotion ? PromotionCompensateEvidence(changeRequestId) : TransferCompensateEvidence(changeRequestId);

    private static string CompensateNoneEvidence(MovementPayEffectKind kind) =>
        kind == MovementPayEffectKind.Promotion ? PromotionCompensateNoneEvidence : TransferCompensateNoneEvidence;

    /// <summary>The final event's check: whether the party step recorded the request (no path from here reaches the applier).</summary>
    public Task<bool> HasEffectAsync(MovementPayEffectKind kind, Guid requestId, CancellationToken ct) =>
        repository.MovementPayEffects.AsNoTracking().AnyAsync(e => e.MovementType == kind && e.MovementRequestId == requestId, ct);

    public async Task<MovementPayEffectResult> ApplyTransferAsync(TransferPayEffectCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = new MovementPayEffect
        {
            MovementType = MovementPayEffectKind.Transfer,
            MovementRequestId = command.TransferRequestId,
            EmployeeId = command.EmployeeId,
            EffectiveDate = command.EffectiveDate,
            ExecutedAt = command.ExecutedAt,
            TargetGradeCode = string.IsNullOrWhiteSpace(command.TargetPayGradeCode) ? null : command.TargetPayGradeCode.Trim(),
            FromEarlierVersion = command.FromEarlierVersion,
            Outcome = MovementPayEffectOutcome.Pending,
        };
        var existing = await repository.ClaimMovementPayEffectAsync(claim, ct);
        if (existing is { Outcome: not MovementPayEffectOutcome.Pending })
            return Replay(existing);
        var effect = existing ?? claim;

        var plan = await planner.PlanTransferAsync(
            command.EmployeeId, command.EffectiveDate, effect.TargetGradeCode, command.ToOrgUnitId, command.PayrollRegimeCode, forExecution: true, ct);
        if (plan.Refused)
        {
            // An employee paid nothing yet (no active profile) has no pay to move: unless the request named a grade, that is no change.
            if (plan.NoActiveProfile && effect.TargetGradeCode is null)
                return await RecordNoChangeAsync(effect, plan, MovementPayMessages.NoProfileNoEffect, ct);
            throw new MovementPayEffectRefusedException(plan.Refusal!);
        }

        // P-9: what the approver approved must still hold; a different result is not applied. A grade change is never applied without
        // the estimate its approval stored (the same grade named, or none, changes no base and needs none).
        if (command.Approved?.NewBaseSalary is not null)
        {
            if (!string.Equals(command.Approved.NewGradeCode, plan.NewGradeCode, StringComparison.OrdinalIgnoreCase)
                || command.Approved.NewBaseSalary != plan.NewBase
                || command.Approved.StartsFrom != plan.StartsFrom)
                throw new MovementPayEffectRefusedException(MovementPayMessages.StaleEstimate);
        }
        else if (plan.ChangesGrade)
        {
            throw new MovementPayEffectRefusedException(MovementPayMessages.MissingEstimate);
        }

        if (!plan.ChangesAnything)
            return await RecordNoChangeAsync(effect, plan, MovementPayMessages.NothingChanges, ct);

        var kind = plan.ChangesGrade
            ? plan.ChangesBase ? PayProfileChangeKind.BaseSalaryAndGrade : PayProfileChangeKind.PayGrade
            : PayProfileChangeKind.Placement;
        var staged = await applier.StageSystemChangeAsync(
            new PayProfileSystemChange(
                command.EmployeeId,
                kind,
                PayProfileChangeSource.Transfer,
                MovementPayEffect.ReferenceOf(MovementPayEffectKind.Transfer, command.TransferRequestId),
                plan.ChangesBase ? plan.NewBase : null,
                plan.ChangesGrade ? plan.NewGradeId : null,
                plan.StartsFrom)
            {
                ProposedOrgUnitId = plan.ChangesUnit ? plan.NewOrgUnitId : null,
                ProposedRegimeCode = plan.ChangesRegime ? plan.NewRegimeCode : null,
            },
            ct);
        ThrowIfRefused(staged.Result);

        var now = calendar.UtcNow;
        Before(effect, plan);
        effect.Outcome = MovementPayEffectOutcome.Applied;
        effect.ChangeRequestId = staged.Request!.Id;
        effect.AppliedFrom = plan.StartsFrom;
        effect.ProfileAfterId = staged.NewProfileId;
        effect.PayGradeAfterId = plan.NewGradeId;
        effect.BaseSalaryAfter = plan.ChangesBase ? plan.NewBase : plan.CurrentBase;
        effect.OrgUnitAfterId = plan.ChangesUnit ? plan.NewOrgUnitId : plan.CurrentOrgUnitId;
        effect.RegimeCodeAfter = plan.ChangesRegime ? plan.NewRegimeCode : plan.CurrentRegimeCode;
        effect.PendingRetroAmount = plan.Pending?.Amount;
        effect.PendingFrom = plan.Pending?.From;
        effect.PendingTo = plan.Pending?.To;
        effect.AppliedAt = now;

        await events.PublishAppliedAsync(Event(effect, plan.CurrentGradeCode, plan.NewGradeCode, now), ct);
        await SaveChangesOnceAsync(ct);
        _logger.LogInformation(
            "Transfer {TransferRequestId}: pay effect applied for employee {EmployeeId} as change request {ChangeRequestId} from {AppliedFrom}.",
            command.TransferRequestId, command.EmployeeId, effect.ChangeRequestId, effect.AppliedFrom);
        return new MovementPayEffectResult(TransferEvidence(effect.ChangeRequestId!.Value), false, effect.ChangeRequestId);
    }

    /// <summary>
    /// PLAN-74 (P-8, D-74-4): a promotion's party step — the one point of application of its pay. The row is claimed first (kind Promotion, the
    /// execution attempt as its reference); the plan is Payroll's own (the grade still the request's, the target higher, PLAN-73's base,
    /// date and pending difference); a promotion always changes the grade, so it is applied only with the estimate its approval stored and
    /// only when Payroll's result is the same; one system change (source «ترفيع», the request as its reference) through the applier, the
    /// row's outcome and <c>IMovementPayEffectApplied</c> saved once with the acknowledgement. A refusal changes nothing and faults the party.
    /// </summary>
    public async Task<MovementPayEffectResult> ApplyPromotionAsync(PromotionPayEffectCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = new MovementPayEffect
        {
            MovementType = MovementPayEffectKind.Promotion,
            MovementRequestId = command.ExecutionId,
            EmployeeId = command.EmployeeId,
            EffectiveDate = command.EffectiveDate,
            ExecutedAt = command.ExecutedAt,
            TargetGradeCode = command.ToGradeCode.Trim(),
            Outcome = MovementPayEffectOutcome.Pending,
        };
        var existing = await repository.ClaimMovementPayEffectAsync(claim, ct);
        // A redelivery or a resume of an applied attempt acknowledges the same change; an attempt compensated before anything was applied
        // never applies (and never acknowledges an execution).
        if (existing is { Outcome: MovementPayEffectOutcome.Applied })
            return Replay(existing);
        if (existing is { Outcome: not MovementPayEffectOutcome.Pending })
            throw new MovementPayEffectRefusedException(MovementPayMessages.CompensatedBeforeApplied);
        var effect = existing ?? claim;

        var plan = await planner.PlanPromotionAsync(
            command.EmployeeId, command.EffectiveDate, command.FromGradeCode, command.ToGradeCode, forExecution: true, ct);
        if (plan.Refused)
            throw new MovementPayEffectRefusedException(plan.Refusal!);
        if (command.Approved?.NewBaseSalary is null)
            throw new MovementPayEffectRefusedException(MovementPayMessages.MissingPromotionEstimate);
        if (!string.Equals(command.Approved.NewGradeCode, plan.NewGradeCode, StringComparison.OrdinalIgnoreCase)
            || command.Approved.NewBaseSalary != plan.NewBase
            || command.Approved.StartsFrom != plan.StartsFrom)
            throw new MovementPayEffectRefusedException(MovementPayMessages.StaleEstimate);
        if (!plan.ChangesGrade)
            throw new MovementPayEffectRefusedException(MovementPayMessages.SameGrade);

        var staged = await applier.StageSystemChangeAsync(
            new PayProfileSystemChange(
                command.EmployeeId,
                plan.ChangesBase ? PayProfileChangeKind.BaseSalaryAndGrade : PayProfileChangeKind.PayGrade,
                PayProfileChangeSource.Promotion,
                MovementPayEffect.ReferenceOf(MovementPayEffectKind.Promotion, command.PromotionRequestId),
                plan.ChangesBase ? plan.NewBase : null,
                plan.NewGradeId,
                plan.StartsFrom),
            ct);
        ThrowIfRefused(staged.Result);

        var now = calendar.UtcNow;
        Before(effect, plan);
        effect.Outcome = MovementPayEffectOutcome.Applied;
        effect.ChangeRequestId = staged.Request!.Id;
        effect.AppliedFrom = plan.StartsFrom;
        effect.ProfileAfterId = staged.NewProfileId;
        effect.PayGradeAfterId = plan.NewGradeId;
        effect.BaseSalaryAfter = plan.ChangesBase ? plan.NewBase : plan.CurrentBase;
        effect.OrgUnitAfterId = plan.CurrentOrgUnitId;
        effect.RegimeCodeAfter = plan.CurrentRegimeCode;
        effect.PendingRetroAmount = plan.Pending?.Amount;
        effect.PendingFrom = plan.Pending?.From;
        effect.PendingTo = plan.Pending?.To;
        effect.AppliedAt = now;

        await events.PublishAppliedAsync(Event(effect, plan.CurrentGradeCode, plan.NewGradeCode, now), ct);
        await SaveChangesOnceAsync(ct);
        _logger.LogInformation(
            "Promotion {PromotionRequestId} (execution {ExecutionId}): pay effect applied for employee {EmployeeId} as change request {ChangeRequestId} from {AppliedFrom}.",
            command.PromotionRequestId, command.ExecutionId, command.EmployeeId, effect.ChangeRequestId, effect.AppliedFrom);
        return new MovementPayEffectResult(PromotionEvidence(effect.ChangeRequestId!.Value), false, effect.ChangeRequestId);
    }

    /// <summary>
    /// PLAN-74 (P-7, P-8): a promotion's compensation — PLAN-73's four cases for the execution attempt's row: nothing applied (the row is
    /// claimed as such, so a late forward command applies nothing), one reverse change while the profile is still the promotion's version,
    /// a named refusal when it changed since or a month from the start is settled, and nothing more the second time.
    /// </summary>
    public async Task<MovementPayEffectResult> CompensatePromotionAsync(Guid executionId, Guid employeeId, DateTime executedAt, CancellationToken ct)
    {
        var effect = await repository.MovementPayEffects
            .FirstOrDefaultAsync(e => e.MovementType == MovementPayEffectKind.Promotion && e.MovementRequestId == executionId, ct);
        if (effect is null)
        {
            var claim = NothingApplied(MovementPayEffectKind.Promotion, executionId, employeeId, executedAt);
            effect = await repository.ClaimMovementPayEffectAsync(claim, ct);
            if (effect is null)
                return new MovementPayEffectResult(PromotionCompensateNoneEvidence, false);
        }

        return effect.Outcome == MovementPayEffectOutcome.Applied
            ? await CompensateAppliedAsync(effect, ct)
            : await NothingToUndoAsync(effect, PromotionCompensateNoneEvidence, ct);
    }

    public async Task<MovementPayEffectResult> CompensateTransferAsync(Guid transferRequestId, Guid employeeId, DateTime executedAt, CancellationToken ct)
    {
        var effect = await repository.MovementPayEffects
            .FirstOrDefaultAsync(e => e.MovementType == MovementPayEffectKind.Transfer && e.MovementRequestId == transferRequestId, ct);
        if (effect is null)
        {
            // Compensated before anything was applied: the row is claimed as «no change», so a late forward command finds it and applies
            // nothing. A forward step that won the row meanwhile is compensated below.
            var claim = NothingApplied(MovementPayEffectKind.Transfer, transferRequestId, employeeId, executedAt);
            effect = await repository.ClaimMovementPayEffectAsync(claim, ct);
            if (effect is null)
                return new MovementPayEffectResult(TransferCompensateNoneEvidence, false);
        }

        return effect.Outcome == MovementPayEffectOutcome.Applied
            ? await CompensateAppliedAsync(effect, ct)
            : await NothingToUndoAsync(effect, TransferCompensateNoneEvidence, ct);
    }

    public async Task<MovementPayEffectResult> ApplySecondmentAsync(
        Guid secondmentRequestId, Guid employeeId, DateOnly startDate, DateTime activatedAt, bool fromEarlierVersion, CancellationToken ct)
    {
        var claim = new MovementPayEffect
        {
            MovementType = MovementPayEffectKind.Secondment,
            MovementRequestId = secondmentRequestId,
            EmployeeId = employeeId,
            EffectiveDate = startDate,
            ExecutedAt = activatedAt,
            FromEarlierVersion = fromEarlierVersion,
            Outcome = MovementPayEffectOutcome.Pending,
        };
        var existing = await repository.ClaimMovementPayEffectAsync(claim, ct);
        if (existing is { Outcome: not MovementPayEffectOutcome.Pending })
            return new MovementPayEffectResult(SecondmentNoChangeEvidence, true);
        var effect = existing ?? claim;

        // D-MOV-6: a secondment has no pay effect until it is decided in law — a reference line with no amount, never a payment.
        var profile = await repository.EmployeePayProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.EmployeeId == employeeId && p.IsActive, ct);
        effect.ProfileBeforeId = profile?.Id;
        effect.PayGradeBeforeId = profile?.PayGradeId;
        effect.OrgUnitBeforeId = profile?.OrgUnitId;
        effect.RegimeCodeBefore = profile?.RegimeCode;
        effect.Outcome = MovementPayEffectOutcome.NoChange;
        effect.NoChangeReason = MovementPayMessages.SecondmentNoEffect;
        effect.AppliedAt = calendar.UtcNow;
        await events.PublishAppliedAsync(Event(effect, null, null, effect.AppliedAt.Value), ct);
        await SaveChangesOnceAsync(ct);
        return new MovementPayEffectResult(SecondmentNoChangeEvidence, false);
    }

    public async Task<MovementPayEffectResult> CompensateSecondmentAsync(Guid secondmentRequestId, Guid employeeId, DateTime activatedAt, CancellationToken ct)
    {
        var effect = await repository.MovementPayEffects
            .FirstOrDefaultAsync(e => e.MovementType == MovementPayEffectKind.Secondment && e.MovementRequestId == secondmentRequestId, ct);
        if (effect is null)
        {
            var claim = NothingApplied(MovementPayEffectKind.Secondment, secondmentRequestId, employeeId, activatedAt);
            effect = await repository.ClaimMovementPayEffectAsync(claim, ct);
            if (effect is null)
                return new MovementPayEffectResult(SecondmentCompensateNoneEvidence, false);
        }

        return await NothingToUndoAsync(effect, SecondmentCompensateNoneEvidence, ct);
    }

    private async Task<MovementPayEffectResult> CompensateAppliedAsync(MovementPayEffect effect, CancellationToken ct)
    {
        if (effect.Compensation == MovementPayCompensation.Compensated)
            return new MovementPayEffectResult(CompensateEvidence(effect.MovementType, effect.CompensationChangeRequestId!.Value), true, effect.CompensationChangeRequestId);

        // A claim by row count: of two compensations at once, the second waits for the first and finds the row taken.
        if (!await repository.ClaimMovementPayEffectCompensationAsync(effect.Id, ct))
        {
            var settled = await repository.MovementPayEffects.AsNoTracking().FirstAsync(e => e.Id == effect.Id, ct);
            return new MovementPayEffectResult(
                settled.CompensationChangeRequestId is Guid reverse
                    ? CompensateEvidence(effect.MovementType, reverse)
                    : CompensateNoneEvidence(effect.MovementType), true,
                settled.CompensationChangeRequestId);
        }

        // A later change (a raise, another movement) is never overwritten: the compensation waits for a person.
        var active = await repository.EmployeePayProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.EmployeeId == effect.EmployeeId && p.IsActive, ct);
        var changedSince = effect.MovementType == MovementPayEffectKind.Promotion
            ? MovementPayMessages.ChangedSincePromotion
            : MovementPayMessages.ChangedSinceTransfer;
        if (active is null || active.Id != effect.ProfileAfterId)
            throw new MovementPayEffectRefusedException(changedSince);
        // A change already asked for or approved against the transfer's version (a raise scheduled for a later month) is a later change
        // too: the applier would supersede it, so the compensation refuses instead.
        if (await repository.PayProfileChangeRequests.AsNoTracking().AnyAsync(
                r => r.EmployeeId == effect.EmployeeId && r.CurrentProfileId == effect.ProfileAfterId
                     && (r.State == PayProfileChangeState.PendingApproval || r.State == PayProfileChangeState.Scheduled), ct))
            throw new MovementPayEffectRefusedException(changedSince);
        // A month already settled at the transfer's pay is never rewritten (P-6): what it paid stays, and a person decides.
        if (await planner.FirstSettledMonthFromAsync(effect.EmployeeId, effect.AppliedFrom!.Value, ct) is not null)
            throw new MovementPayEffectRefusedException(MovementPayMessages.CompensationInSettledMonth);

        var changesGrade = effect.PayGradeAfterId != effect.PayGradeBeforeId;
        var changesBase = effect.BaseSalaryAfter != effect.BaseSalaryBefore;
        var changesUnit = effect.OrgUnitAfterId != effect.OrgUnitBeforeId;
        var changesRegime = !string.Equals(effect.RegimeCodeAfter, effect.RegimeCodeBefore, StringComparison.Ordinal);
        // The applier keeps a value it is not given: an empty grade, base or unit cannot be restored by it.
        if ((changesGrade && effect.PayGradeBeforeId is null) || (changesBase && effect.BaseSalaryBefore is not > 0)
            || (changesUnit && effect.OrgUnitBeforeId is null))
            throw new MovementPayEffectRefusedException(MovementPayMessages.CannotRestoreEmpty);

        var kind = changesGrade
            ? changesBase ? PayProfileChangeKind.BaseSalaryAndGrade : PayProfileChangeKind.PayGrade
            : changesBase ? PayProfileChangeKind.BaseSalary : PayProfileChangeKind.Placement;
        var staged = await applier.StageSystemChangeAsync(
            new PayProfileSystemChange(
                effect.EmployeeId,
                kind,
                PayProfileChangeSource.Correction,
                MovementPayEffect.CompensationReferenceOf(effect.MovementType, effect.MovementRequestId),
                changesBase ? effect.BaseSalaryBefore : null,
                changesGrade ? effect.PayGradeBeforeId : null,
                // P-7: the reverse version starts where the forward one started (no month from there is settled: checked above).
                effect.AppliedFrom!.Value)
            {
                ProposedOrgUnitId = changesUnit ? effect.OrgUnitBeforeId : null,
                ProposedRegimeCode = changesRegime ? effect.RegimeCodeBefore : null,
                ClearsRegimeCode = changesRegime && effect.RegimeCodeBefore is null,
            },
            ct);
        ThrowIfRefused(staged.Result);

        var now = calendar.UtcNow;
        effect.Compensation = MovementPayCompensation.Compensated;
        effect.CompensationChangeRequestId = staged.Request!.Id;
        effect.CompensatedAt = now;
        // The pending difference was owed for a change that no longer holds.
        effect.PendingRetroAmount = null;
        effect.PendingFrom = null;
        effect.PendingTo = null;
        var codes = await GradeCodesAsync(effect.PayGradeBeforeId, effect.PayGradeAfterId, ct);
        await events.PublishAppliedAsync(Event(effect, codes.Before, codes.After, now, "Compensated"), ct);
        await SaveChangesOnceAsync(ct);
        _logger.LogInformation(
            "{Kind} {MovementRequestId}: pay effect compensated for employee {EmployeeId} as change request {ChangeRequestId}.",
            effect.MovementType, effect.MovementRequestId, effect.EmployeeId, effect.CompensationChangeRequestId);
        return new MovementPayEffectResult(CompensateEvidence(effect.MovementType, effect.CompensationChangeRequestId.Value), false, effect.CompensationChangeRequestId);
    }

    private async Task<MovementPayEffectResult> NothingToUndoAsync(MovementPayEffect effect, string evidence, CancellationToken ct)
    {
        if (effect.Compensation != MovementPayCompensation.None)
            return new MovementPayEffectResult(evidence, true);
        if (await repository.ClaimMovementPayEffectCompensationAsync(effect.Id, ct))
        {
            effect.Compensation = MovementPayCompensation.NothingToUndo;
            effect.CompensatedAt = calendar.UtcNow;
            await SaveChangesOnceAsync(ct);
        }

        return new MovementPayEffectResult(evidence, false);
    }

    private async Task<MovementPayEffectResult> RecordNoChangeAsync(MovementPayEffect effect, MovementPayPlan plan, string reason, CancellationToken ct)
    {
        var now = calendar.UtcNow;
        Before(effect, plan);
        effect.Outcome = MovementPayEffectOutcome.NoChange;
        effect.NoChangeReason = reason;
        effect.AppliedAt = now;
        await events.PublishAppliedAsync(Event(effect, plan.CurrentGradeCode, plan.CurrentGradeCode, now), ct);
        await SaveChangesOnceAsync(ct);
        return new MovementPayEffectResult(TransferNoChangeEvidence, false);
    }

    private static void Before(MovementPayEffect effect, MovementPayPlan plan)
    {
        effect.ProfileBeforeId = plan.ProfileId;
        effect.PayGradeBeforeId = plan.CurrentGradeId;
        // The base the employee was paid (a profile storing 0 is paid its grade's scale value): what a compensation restores, explicitly.
        effect.BaseSalaryBefore = plan.ProfileId is null ? null : plan.CurrentBase;
        effect.OrgUnitBeforeId = plan.CurrentOrgUnitId;
        effect.RegimeCodeBefore = plan.CurrentRegimeCode;
    }

    private static MovementPayEffect NothingApplied(MovementPayEffectKind kind, Guid requestId, Guid employeeId, DateTime executedAt) => new()
    {
        MovementType = kind,
        MovementRequestId = requestId,
        EmployeeId = employeeId,
        EffectiveDate = DateOnly.FromDateTime(executedAt),
        ExecutedAt = executedAt,
        Outcome = MovementPayEffectOutcome.NoChange,
        NoChangeReason = MovementPayMessages.CompensatedBeforeApplied,
        Compensation = MovementPayCompensation.NothingToUndo,
        CompensatedAt = executedAt,
    };

    private static MovementPayEffectResult Replay(MovementPayEffect existing) =>
        existing.Outcome == MovementPayEffectOutcome.Applied && existing.ChangeRequestId is Guid id
            ? new MovementPayEffectResult(
                existing.MovementType == MovementPayEffectKind.Promotion ? PromotionEvidence(id) : TransferEvidence(id), true, id)
            : new MovementPayEffectResult(
                existing.MovementType == MovementPayEffectKind.Promotion ? PromotionCompensateNoneEvidence : TransferNoChangeEvidence, true);

    /// <summary>A refusal no retry changes faults the party with its text; a concurrent save is thrown as the transient failure it is.</summary>
    private static void ThrowIfRefused(PayProfileChangeResult result)
    {
        if (result.Success)
            return;
        if (result.Failure == PayProfileChangeFailure.Conflict)
            throw new DbUpdateConcurrencyException(result.Error ?? PayProfileChangeMessages.DecidedConcurrently);
        throw new MovementPayEffectRefusedException(result.Error ?? PayProfileChangeMessages.ApplyFailed);
    }

    /// <summary>The one save (a <c>SaveChanges</c>, as the outbox guard reads it): the effect row's outcome, the applier's version and request,
    /// and the events. A concurrent change of the same employee (the one-active index) is thrown as a concurrency failure, which the bus
    /// retries.</summary>
    private async Task SaveChangesOnceAsync(CancellationToken ct)
    {
        try
        {
            await repository.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && HRManagement.ServiceDefaults.ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            throw new DbUpdateConcurrencyException(PayProfileChangeMessages.DecidedConcurrently, ex);
        }
    }

    private async Task<(string? Before, string? After)> GradeCodesAsync(Guid? before, Guid? after, CancellationToken ct)
    {
        var ids = new[] { before, after }.OfType<Guid>().Distinct().ToList();
        var codes = await repository.PayGrades.AsNoTracking().Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.GradeCode, ct);
        return (before is Guid b ? codes.GetValueOrDefault(b) : null, after is Guid a ? codes.GetValueOrDefault(a) : null);
    }

    private static MovementPayEffectAppliedEvent Event(
        MovementPayEffect effect, string? gradeBefore, string? gradeAfter, DateTime now, string? outcome = null) => new(
        effect.MovementType.ToString(),
        effect.MovementRequestId,
        effect.EmployeeId,
        outcome ?? effect.Outcome.ToString(),
        effect.NoChangeReason,
        outcome == "Compensated" ? effect.CompensationChangeRequestId : effect.ChangeRequestId,
        effect.EffectiveDate,
        effect.AppliedFrom,
        gradeBefore,
        gradeAfter,
        effect.BaseSalaryBefore,
        effect.BaseSalaryAfter,
        effect.OrgUnitBeforeId,
        effect.OrgUnitAfterId,
        effect.RegimeCodeBefore,
        effect.RegimeCodeAfter,
        effect.PendingRetroAmount,
        effect.PendingFrom,
        effect.PendingTo,
        now);
}
