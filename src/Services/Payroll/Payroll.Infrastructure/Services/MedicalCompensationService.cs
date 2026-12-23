using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
