using MediatR;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Features.InboundEvents;

/// <summary>A refusal of Payroll's compensation (not retried): the party faults, and the saga opens an intervention.</summary>
public sealed class SeparationCompensationException(string message) : InvalidOperationException(message);

/// <summary>PLAN-63 (§2, P-7): the markers and messages of Payroll's separation compensation.</summary>
public static class SeparationCompensation
{
    public const string ApprovedSettlementMessage = "تسوية معتمدة — يلزم عكس مالي";
    public const string NewerProfileMessage = "يوجد ملف أجر أحدث — يلزم تدخل";
    public const string CompensationNote = "تعويض فصل ملغى";

    /// <summary>The separation's deduction's <c>SourceReference</c> (the stable key of its upstream fact).</summary>
    public static string DeductionSourceReference(Guid separationRecordId) => $"SeparationRecordId={separationRecordId:D}";
}

public record CompensateSeparationCommand(Guid EmployeeId, Guid SeparationRecordId) : IRequest<string>;

/// <summary>
/// PLAN-63 (§2, P-7): Payroll's compensation of one separation — limited to what its party did, and moving no money.
/// <list type="bullet">
/// <item>A settlement already approved, its payment requested or paid (PLAN-64: held or not), or a separation deduction already applied in
/// a run, is never reversed here: the compensation faults «تسوية معتمدة — يلزم عكس مالي» before it changes anything, and a person decides
/// in the intervention.</item>
/// <item>The profile the separation closed (its marker) is active again with its history snapshot — unless a newer active profile
/// exists: then nothing is reactivated and the compensation faults «يوجد ملف أجر أحدث — يلزم تدخل».</item>
/// <item>The separation's unapplied deductions are Rejected with «تعويض فصل ملغى» (a row is never deleted); its draft settlement — held or
/// not (PLAN-64) — is Cancelled, the installments and correction recoveries it took are released (their mark cleared, so they return to
/// the ledger as they were), and its receivable is cancelled with the reason. The handler's zero adjustment stays: it moves no money.</item>
/// </list>
/// Idempotent: a second run finds nothing marked and changes nothing.
/// </summary>
public class CompensateSeparationHandler(IPayrollRepository repository) : IRequestHandler<CompensateSeparationCommand, string>
{
    private static readonly EosStatus[] MoneyStages = [EosStatus.Approved, EosStatus.PaymentRequested, EosStatus.Paid];

    public async Task<string> Handle(CompensateSeparationCommand request, CancellationToken cancellationToken)
    {
        var settlements = await repository.EndOfServiceSettlements
            .Where(e => e.SeparationRecordId == request.SeparationRecordId && e.EmployeeId == request.EmployeeId)
            .ToListAsync(cancellationToken);
        var marker = SeparationCompensation.DeductionSourceReference(request.SeparationRecordId);
        var deductions = await repository.DeductionRecords
            .Where(d => d.EmployeeId == request.EmployeeId && d.SourceReference == marker)
            .ToListAsync(cancellationToken);
        if (settlements.Any(e => MoneyStages.Contains(e.Stage)) || deductions.Any(d => d.AppliedInRunId != null))
            throw new SeparationCompensationException(SeparationCompensation.ApprovedSettlementMessage);

        // The profile through the class that closed it (PLAN-53: the writers of a pay profile never grow).
        var reactivated = await HandleSeparationCompletedHandler.ReactivateClosedProfileAsync(
            repository, request.EmployeeId, request.SeparationRecordId, cancellationToken);

        var rejected = 0;
        foreach (var deduction in deductions.Where(d => d.ApprovalStatus != ManualInputApprovalStatus.Rejected))
        {
            ManualInputs.ManualInputApproval.RejectForCancelledSeparation(deduction, SeparationCompensation.CompensationNote);
            rejected++;
        }

        var cancelled = 0;
        var released = 0;
        var now = DateTime.UtcNow;
        foreach (var draft in settlements.Where(e => e.Status != EosStatus.Cancelled && e.Stage == EosStatus.Draft))
        {
            draft.Status = EosStatus.Cancelled;
            draft.StatusBeforeHold = null;
            draft.HoldReason = null;
            draft.UpdatedAt = now;
            cancelled++;

            // PLAN-64 (P-9): what the settlement took returns to the ledger as it was; its receivable is cancelled.
            var taken = await repository.DeductionRecords
                .Where(d => d.SettledBySettlementId == draft.Id)
                .ToListAsync(cancellationToken);
            foreach (var deduction in taken)
            {
                deduction.SettledBySettlementId = null;
                released++;
            }

            var receivables = await repository.EmployeeReceivables
                .Where(r => r.EndOfServiceSettlementId == draft.Id && r.Status == EmployeeReceivableStatus.Open)
                .ToListAsync(cancellationToken);
            foreach (var receivable in receivables)
            {
                receivable.Status = EmployeeReceivableStatus.Cancelled;
                receivable.CancelledAt = now;
                receivable.CancellationReason = SeparationCompensation.CompensationNote;
                receivable.UpdatedAt = now;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return reactivated + rejected + cancelled + released == 0
            ? "payroll:compensate-noop"
            : $"payroll:compensated:profile={reactivated}:deductions={rejected}:eos-cancelled={cancelled}:released={released}";
    }
}
