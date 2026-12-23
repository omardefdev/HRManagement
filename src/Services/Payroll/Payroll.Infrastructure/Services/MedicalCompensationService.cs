using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payroll.Application.Features.ManualInputs;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;

namespace Payroll.Infrastructure.Services;

/// <summary>
/// PLAN-78 (P-9, D-78-2): a medical compensation in Payroll. A committee's approved decision of compensation opens one request (unique per
/// agency and decision) with its explicit amount and legal reference, its inbox receipt staged with the row; a message with no amount above
/// zero or no reference writes nothing. Payroll's approver approves it — the request and its one approved adjustment of system origin in
/// one save, guarded by the request's concurrency token — or rejects it with a note. The first regular run that covers the employee takes
/// the adjustment, as it takes any approved adjustment.
/// </summary>
public sealed class MedicalCompensationService(PayrollDbContext db, TimeProvider clock, ILogger<MedicalCompensationService> logger)
{
    public const string ChangedMessage = "تغيّر الطلب أثناء القرار: أعد فتحه ثم حاول مجدداً";

    public enum OpenOutcome
    {
        Opened = 0,
        Duplicate = 1,
        NotCompensation = 2,
        Invalid = 3
    }

    /// <summary>The consumer's step: one request per decision, or nothing. <paramref name="stageReceipt"/> stages the inbox receipt in the save.</summary>
    public async Task<OpenOutcome> OpenAsync(IMedicalDecisionIssued m, Action? stageReceipt, CancellationToken ct)
    {
        if (!string.Equals(m.MedicalRef, MedicalCompensationRequestRules.CompensationCode, StringComparison.Ordinal))
            return OpenOutcome.NotCompensation;
        if (m.DecisionId is not Guid decisionId || !MedicalCompensationRequestRules.IsValidDecision(m.CompensationAmount, m.LegalReference))
        {
            logger.LogError("A medical compensation decision arrived with no decision id, no amount above zero or no legal reference: nothing written.");
            return OpenOutcome.Invalid;
        }

        if (await db.MedicalCompensationRequests.AnyAsync(r => r.DecisionId == decisionId, ct))
            return OpenOutcome.Duplicate;

        db.MedicalCompensationRequests.Add(new MedicalCompensationRequest
        {
            EmployeeId = m.EmployeeId,
            DecisionId = decisionId,
            Amount = decimal.Round(m.CompensationAmount!.Value, 2),
            LegalReference = MedicalCompensationRequestRules.Truncate(m.LegalReference!.Trim(), MedicalCompensationRequest.LegalReferenceMaxLength),
            DecisionDay = DateOnly.FromDateTime(m.EffectiveDate),
            Status = MedicalCompensationStatus.Pending
        });
        stageReceipt?.Invoke();
        await db.SaveChangesAsync(ct);
        logger.LogInformation("A medical compensation request was opened for decision {DecisionId}.", decisionId);
        return OpenOutcome.Opened;
    }

    public async Task<string?> ApproveAsync(Guid requestId, Guid? by, string? byName, CancellationToken ct = default)
    {
        var request = await db.MedicalCompensationRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null) return MedicalCompensationRequestRules.NotPendingMessage;
        var (error, adjustment) = MedicalCompensationRequestRules.Approve(request, by, byName, clock.GetUtcNow().UtcDateTime);
        if (error is not null) return error;
        db.PayrollAdjustments.Add(adjustment!);
        return await SaveAsync(ct);
    }

    public async Task<string?> RejectAsync(Guid requestId, string? note, Guid? by, string? byName, CancellationToken ct = default)
    {
        var request = await db.MedicalCompensationRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null) return MedicalCompensationRequestRules.NotPendingMessage;
        var error = MedicalCompensationRequestRules.Reject(request, note, by, byName, clock.GetUtcNow().UtcDateTime);
        return error ?? await SaveAsync(ct);
    }

    public enum RevisionOutcome
    {
        NotCompensation = 0,
        PlaceholderWritten = 1,
        RequestCancelled = 2,
        RequestAndAdjustmentCancelled = 3,
        MarkedForAPerson = 4,
        Untouched = 5
    }

    /// <summary>
    /// PLAN-78 (P-10): the committee revised a compensation decision. A pending request → cancelled; an approved one whose adjustment no run
    /// holds → the request cancelled and the adjustment rejected with the revision's note (<see cref="ManualInputApproval"/>); an adjustment a
    /// run holds → the request marked «يحتاج قراراً» and the adjustment untouched. A revision that finds no request (its original's message
    /// is still on its way) writes a cancelled one for that decision, so the late message opens nothing. A run that takes the adjustment at
    /// the same time conflicts on the adjustment's token: one wins, and a retry sees what it did.
    /// </summary>
    public async Task<RevisionOutcome> ApplyRevisionAsync(IMedicalDecisionRevised m, Action? stageReceipt, CancellationToken ct)
    {
        if (!string.Equals(m.OriginalMedicalRef, MedicalCompensationRequestRules.CompensationCode, StringComparison.Ordinal))
            return RevisionOutcome.NotCompensation;

        var now = clock.GetUtcNow().UtcDateTime;
        var note = MedicalCompensationRequestRules.RevisionNote(m.RevisionId);
        var request = await db.MedicalCompensationRequests.FirstOrDefaultAsync(r => r.DecisionId == m.OriginalDecisionId, ct);
        RevisionOutcome outcome;
        if (request is null)
        {
            db.MedicalCompensationRequests.Add(new MedicalCompensationRequest
            {
                EmployeeId = m.EmployeeId,
                DecisionId = m.OriginalDecisionId,
                Amount = 0m,
                DecisionDay = DateOnly.FromDateTime(m.RevisedAt),
                Status = MedicalCompensationStatus.Cancelled,
                CancellationReason = MedicalCompensationRequestRules.RevisionCancelReason
            });
            outcome = RevisionOutcome.PlaceholderWritten;
        }
        else if (request.Status == MedicalCompensationStatus.Pending)
        {
            request.Status = MedicalCompensationStatus.Cancelled;
            request.CancellationReason = MedicalCompensationRequestRules.RevisionCancelReason;
            outcome = RevisionOutcome.RequestCancelled;
        }
        else if (request.Status == MedicalCompensationStatus.Approved && !request.NeedsDecision)
        {
            var adjustment = request.AdjustmentId is Guid adjustmentId
                ? await db.PayrollAdjustments.FirstOrDefaultAsync(a => a.Id == adjustmentId, ct)
                : null;
            if (adjustment is not null && adjustment.PayrollRunId is null)
            {
                request.Status = MedicalCompensationStatus.Cancelled;
                request.CancellationReason = MedicalCompensationRequestRules.RevisionCancelReason;
                if (adjustment.ApprovalStatus == ManualInputApprovalStatus.Approved)
                    ManualInputApproval.RejectForRevisedMedicalDecision(adjustment, note, now);
                outcome = RevisionOutcome.RequestAndAdjustmentCancelled;
            }
            else
            {
                request.NeedsDecision = true;
                request.NeedsDecisionNote = MedicalCompensationRequestRules.Truncate(
                    $"{MedicalCompensationRequestRules.NeedsDecisionPrefix} — MedicalDecision-{m.RevisionId:D}", MedicalCompensationRequest.NoteMaxLength);
                outcome = RevisionOutcome.MarkedForAPerson;
            }
        }
        else
        {
            outcome = RevisionOutcome.Untouched;
        }

        stageReceipt?.Invoke();
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Medical decision {DecisionId} was revised: {Outcome}.", m.OriginalDecisionId, outcome);
        return outcome;
    }

    private async Task<string?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            return ChangedMessage;
        }
    }
}
