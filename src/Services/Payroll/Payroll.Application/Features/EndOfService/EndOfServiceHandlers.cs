using HRManagement.ServiceDefaults.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Services;
using Payroll.Application.Services.EndOfService;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services.EndOfService;

namespace Payroll.Application.Features.EndOfService;

/// <summary>PLAN-64 (§3, §4): the Arabic messages of a settlement's acts.</summary>
public static class EosSettlementMessages
{
    public const string NotFound = "التسوية غير موجودة.";
    public const string ApproveDraftOnly = "لا تُعتمد إلا تسوية مسودة (محجوزة أو لا).";
    public const string CancelledSeparation = "تسوية فصل ملغى — لا تُعتمد ولا تُصرف.";
    public const string ApproverIsMaker = "لا يعتمد التسوية من أنشأها أو حسبها أو أعاد حسابها.";
    public const string RecalculateDraftOnly = "لا يُعاد حساب تسوية إلا وهي مسودة (محجوزة أو لا)، قبل اعتمادها.";
    public const string ReasonTooShort = "سبب إعادة الحساب إلزامي ولا يقل عن 20 حرفاً.";
    public const string NoSnapshot = "لا لقطة مدخلات لهذه التسوية (فصل سابق لـ PLAN-64) — لا يُعاد حسابها.";
    public const string RequestApprovedOnly = "لا يُطلب صرف إلا تسوية معتمدة.";
    public const string RequesterIsApprover = "طالب الصرف لا يكون معتمد التسوية.";
    public const string RequesterIsMaker = "لا يطلب صرف التسوية من أنشأها أو حسبها أو أعاد حسابها.";
    public const string EstateNoPayment = "تسوية تركة — بانتظار حصر الإرث: لا طلب صرف لها (بيانات الورثة في الموجة الثانية).";
    public const string NothingPayable = "لا صافٍ مستحق للصرف: دين التسوية ذمة على الموظف.";
    public const string NoVerifiedAccount = "لا حساب مصرفي متحقق ساري للموظف: يُسجَّل حسابه ويتحقق منه شخص آخر أولاً.";
    public const string ChangedMeanwhile = "تغيّرت التسوية أثناء الطلب (اعتُمدت أو أعيد حسابها من طلب آخر)؛ لم يُنفَّذ شيء. حدّث الصفحة.";
    public const string NoProfile = "لا ملف أجر للموظف";
}

/// <summary>
/// PLAN-64 (§3): the approval of a settlement, by <c>PayrollApprove</c>. The approver is the claim's user, never the request's; never the
/// settlement's creator, calculator or recalculator when they are people. A draft, or a held draft (the approval acts on the stage the
/// hold keeps: a held draft becomes a held approved settlement, paid only once the hold ends). A legacy settlement, or one of a
/// cancelled separation, is refused. Two concurrent approvals: one wins (<c>xmin</c>).
/// </summary>
public record ApproveEosSettlementCommand(Guid SettlementId, Guid ApproverId) : IRequest<(bool Success, string? Error)>;

public class ApproveEosSettlementHandler(IPayrollRepository repository)
    : IRequestHandler<ApproveEosSettlementCommand, (bool Success, string? Error)>
{
    public async Task<(bool Success, string? Error)> Handle(ApproveEosSettlementCommand request, CancellationToken cancellationToken)
    {
        var settlement = await repository.EndOfServiceSettlements.FirstOrDefaultAsync(s => s.Id == request.SettlementId, cancellationToken);
        if (settlement is null)
            return (false, EosSettlementMessages.NotFound);
        if (settlement.IsLegacy)
            return (false, EosSettlementRules.LegacyRefusal);
        if (settlement.Status == EosStatus.Cancelled)
            return (false, EosSettlementMessages.CancelledSeparation);
        if (settlement.Stage != EosStatus.Draft)
            return (false, EosSettlementMessages.ApproveDraftOnly);
        if (EosSettlementRules.Makers(settlement).Contains(request.ApproverId))
            return (false, EosSettlementMessages.ApproverIsMaker);

        var now = DateTime.UtcNow;
        EosSettlementRules.MoveStage(settlement, EosStatus.Approved);
        settlement.ApprovedBy = request.ApproverId;
        settlement.ApprovedAt = now;
        settlement.UpdatedAt = now;
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            repository.ClearChangeTracker();
            return (false, EosSettlementMessages.ChangedMeanwhile);
        }

        return (true, null);
    }
}

/// <summary>
/// PLAN-64 (§3, P-7): a recalculation, by <c>PayrollProcess</c>, with a reason of 20 characters or more, of a draft (held or not): HR.Core's
/// service record read again (no answer refuses, nothing changed), Payroll's own inputs read again, the execution's leave balance kept;
/// the next revision's lines added beside the earlier ones, the deductions it takes marked again in the same save; the recalculator
/// recorded (he may not approve it). A legacy settlement has no snapshot and is refused.
/// </summary>
public record RecalculateEndOfServiceCommand(Guid SettlementId, string Reason, Guid ActorId) : IRequest<(bool Success, string? Error)>;

public class RecalculateEndOfServiceHandler(
    IPayrollRepository repository,
    IHrCoreServiceRecordClient serviceRecords,
    IPayrollCalendar calendar,
    IPayrollLegalControlGuard? legalGuard = null)
    : IRequestHandler<RecalculateEndOfServiceCommand, (bool Success, string? Error)>
{
    public async Task<(bool Success, string? Error)> Handle(RecalculateEndOfServiceCommand request, CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length < EndOfServiceSettlement.RecalculationReasonMinLength)
            return (false, EosSettlementMessages.ReasonTooShort);

        var settlement = await repository.EndOfServiceSettlements.FirstOrDefaultAsync(s => s.Id == request.SettlementId, cancellationToken);
        if (settlement is null)
            return (false, EosSettlementMessages.NotFound);
        if (settlement.IsLegacy)
            return (false, EosSettlementRules.LegacyRefusal);
        if (settlement.Status == EosStatus.Cancelled || settlement.Stage != EosStatus.Draft)
            return (false, EosSettlementMessages.RecalculateDraftOnly);
        var previous = EndOfServiceInputs.FromJson(settlement.InputsJson);
        if (previous is null || settlement.SeparationRecordId is not Guid separationId)
            return (false, EosSettlementMessages.NoSnapshot);

        // HR.Core's service record again, as of the effective date (D-S2S-4: no answer refuses).
        var service = await serviceRecords.GetAsync(settlement.EmployeeId, previous.EffectiveDate, cancellationToken);
        if (service.Record is not { } record)
            return (false, service.Error ?? HrCoreServiceRecordClient.UnavailableMessage);

        var profile = await repository.EmployeePayProfiles.AsNoTracking()
                          .Where(p => p.EmployeeId == settlement.EmployeeId && p.DeactivatedBySeparationId == separationId)
                          .OrderByDescending(p => p.EffectiveFrom).FirstOrDefaultAsync(cancellationToken)
                      ?? await repository.EmployeePayProfiles.AsNoTracking()
                          .Where(p => p.EmployeeId == settlement.EmployeeId)
                          .OrderByDescending(p => p.EffectiveFrom).ThenByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (profile is null)
            return (false, EosSettlementMessages.NoProfile);

        // The record's own payroll regime: a special regime had none (its version was derived, named in the note), so none is passed.
        var facts = new EosSeparationFacts(
            settlement.EmployeeId,
            separationId,
            previous.SeparationType,
            previous.EffectiveDate,
            previous.ServiceRegimeCode,
            previous.RegimeNote is null ? previous.PayrollRegimeCode : null,
            record.ServiceStart,
            record.InterruptionDays,
            record.SummaryAr(),
            previous.LeaveDaysBalance,
            previous.LeaveBalanceBasis);

        EosCalculated calc;
        try
        {
            calc = await new EndOfServiceSettlementBuilder(repository, calendar, legalGuard)
                .CalculateAsync(facts, profile, previous.PayProfileReason, settlement.Id, cancellationToken);
        }
        catch (EndOfServiceCalculationException ex)
        {
            return (false, ex.Message);
        }

        var now = calendar.UtcNow;
        // What the earlier revision took and this one does not is released; then this revision's are marked (one save).
        var previouslyTaken = await repository.DeductionRecords.Where(d => d.SettledBySettlementId == settlement.Id).ToListAsync(cancellationToken);
        foreach (var deduction in previouslyTaken.Where(d => calc.Taken.All(t => t.Id != d.Id)))
            deduction.SettledBySettlementId = null;
        var openReceivables = await repository.EmployeeReceivables
            .Where(r => r.EndOfServiceSettlementId == settlement.Id && r.Status == EmployeeReceivableStatus.Open)
            .ToListAsync(cancellationToken);
        foreach (var receivable in openReceivables)
        {
            receivable.Status = EmployeeReceivableStatus.Cancelled;
            receivable.CancelledAt = now;
            var cancellation = "أعيد حساب التسوية: " + reason;
            receivable.CancellationReason = cancellation.Length <= EmployeeReceivable.ReasonMaxLength ? cancellation : cancellation[..EmployeeReceivable.ReasonMaxLength];
            receivable.UpdatedAt = now;
        }

        var (lines, newReceivable) = EndOfServiceSettlementWriter.Apply(settlement, calc, settlement.Revision + 1, now);
        foreach (var line in lines)
            await repository.AddAsync(line, cancellationToken);
        if (newReceivable is not null)
            await repository.AddAsync(newReceivable, cancellationToken);
        EndOfServiceSettlementWriter.MarkTaken(settlement, calc);
        settlement.RecalculatedBy = request.ActorId;
        settlement.RecalculatedAt = now;
        settlement.RecalculationReason = reason.Length <= EndOfServiceSettlement.ReasonMaxLength ? reason : reason[..EndOfServiceSettlement.ReasonMaxLength];
        EosSettlementRules.ApplyHolds(settlement);
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            repository.ClearChangeTracker();
            return (false, EosSettlementMessages.ChangedMeanwhile);
        }

        return (true, null);
    }
}

/// <summary>
/// PLAN-64 (§4, P-8): the payment request, by <c>PayrollPost</c>: an approved settlement, not held (its clearance closed, D-SEP-5), the
/// employee its payee (an estate waits for its heirs), a net payable, a verified account in force; the requester is never its approver nor
/// whoever made it. It makes the batch through PLAN-58's issuer (the one maker) and moves the settlement to «طُلب صرفها», in one save; the
/// batch then leaves only through <c>process</c> (its gate and the bank file), and the settlement is «مدفوعة» only when the batch's
/// settlement is confirmed by two people.
/// </summary>
public record RequestEosPaymentCommand(Guid SettlementId, Guid RequesterId) : IRequest<(bool Success, Guid? BatchId, string? Error)>;

public class RequestEosPaymentHandler(IPayrollRepository repository, PaymentBatchIssuer issuer)
    : IRequestHandler<RequestEosPaymentCommand, (bool Success, Guid? BatchId, string? Error)>
{
    public async Task<(bool Success, Guid? BatchId, string? Error)> Handle(RequestEosPaymentCommand request, CancellationToken cancellationToken)
    {
        var settlement = await repository.EndOfServiceSettlements.FirstOrDefaultAsync(s => s.Id == request.SettlementId, cancellationToken);
        if (settlement is null)
            return (false, null, EosSettlementMessages.NotFound);
        if (settlement.IsLegacy)
            return (false, null, EosSettlementRules.LegacyRefusal);
        if (settlement.Status == EosStatus.Cancelled)
            return (false, null, EosSettlementMessages.CancelledSeparation);
        if (settlement.Stage != EosStatus.Approved)
            return (false, null, EosSettlementMessages.RequestApprovedOnly);
        if (settlement.ApprovedBy == request.RequesterId)
            return (false, null, EosSettlementMessages.RequesterIsApprover);
        if (EosSettlementRules.Makers(settlement).Contains(request.RequesterId))
            return (false, null, EosSettlementMessages.RequesterIsMaker);
        if (settlement.PayeeKind == EosPayeeKind.Estate)
            return (false, null, EosSettlementMessages.EstateNoPayment);
        if (settlement.IsHeld)
            return (false, null, settlement.HoldReason ?? EosSettlementRules.ClearanceHold);
        if (settlement.NetPayable <= 0)
            return (false, null, EosSettlementMessages.NothingPayable);

        var account = await repository.EmployeeBankAccounts
            .Where(a => a.EmployeeId == settlement.EmployeeId && a.Status == BankAccountStatus.Active)
            .OrderByDescending(a => a.VerifiedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (account is null)
            return (false, null, EosSettlementMessages.NoVerifiedAccount);

        var batch = await issuer.IssueAsync(settlement, account, cancellationToken);
        var now = DateTime.UtcNow;
        settlement.Status = EosStatus.PaymentRequested;
        settlement.PaymentRequestedBy = request.RequesterId;
        settlement.PaymentRequestedAt = now;
        settlement.PaymentBatchId = batch.Id;
        settlement.BankAccountId = account.Id;
        settlement.PaymentReturnReason = null;
        settlement.UpdatedAt = now;
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another request for the same settlement won (its row version, or the attempt's unique reference and order key):
            // nothing of this one is saved.
            repository.ClearChangeTracker();
            return (false, null, EosSettlementMessages.ChangedMeanwhile);
        }

        return (true, batch.Id, null);
    }
}
