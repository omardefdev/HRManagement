using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.PayrollConfigurations;
using Payroll.Domain.Constants;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;

namespace Payroll.Application.Services.EndOfService;

/// <summary>What the separation tells Payroll: the record's facts and HR.Contracts' service snapshot (the messages' v4).</summary>
public sealed record EosSeparationFacts(
    Guid EmployeeId,
    Guid SeparationRecordId,
    string SeparationType,
    DateOnly EffectiveDate,
    string? ServiceRegimeCode,
    string? PayrollRegimeCode,
    DateOnly? ServiceStartDate,
    int ServiceInterruptionDays,
    string? ServiceRecordSummary,
    decimal? LeaveDaysBalance,
    string? LeaveBalanceBasis);

/// <summary>A calculated settlement before it is stored: its inputs and their hash, the rule and version, the result, and the free
/// deductions it takes (tracked, to be marked with the settlement in its own transaction).</summary>
public sealed record EosCalculated(
    EndOfServiceInputs Inputs,
    string InputsHash,
    EosRule Rule,
    PayrollConfiguration Version,
    EndOfServiceCalculationResult Result,
    IReadOnlyList<DeductionRecord> Taken);

/// <summary>
/// PLAN-64 (§1, §2): gathers a settlement's inputs and calculates it — for the separation's party and for a recalculation alike.
/// <list type="bullet">
/// <item>The version is the one that governs the <b>effective date</b> for the record's payroll regime (a special regime, which maps to
/// none, is read under <c>LAW_50_2004</c>, named in the inputs); its rule is the service regime's and type's, else the regime's
/// <c>*</c>. No version or no rule faults «لا قاعدة نهاية خدمة منشورة للنظام X/النوع Y» — nothing falls back.</item>
/// <item>The interim gate as a run's: an exception the version or the rule cites that is no longer active faults with the gate's
/// message.</item>
/// <item>The ledger: every unapplied approved <c>AdvanceRecovery</c> installment (whatever its due date) and every free correction
/// recovery not taken by another settlement.</item>
/// </list>
/// </summary>
public sealed class EndOfServiceSettlementBuilder(IPayrollRepository repository, IPayrollCalendar calendar, IPayrollLegalControlGuard? guard = null)
{
    public const string NoSnapshotMessage = "رسالة فصل بلا لقطة خدمة — فصل سابق لـ PLAN-64";
    public const string NoServiceStartMessage = "لا تاريخ بدء خدمة للموظف";
    public const string NoProfileMessage = "لا ملف أجر للموظف";
    public const string AdvanceRecoveryType = "AdvanceRecovery";
    public const string SpecialRegimeNote = "نظام خدمة خاص بلا نظام رواتب: تُقرأ قاعدته في النسخة الحاكمة لـ LAW_50_2004 (نظام الرواتب الافتراضي)";

    private static readonly string[] SpecialRegimes = ["special_banking", "special_judiciary"];

    public async Task<EosCalculated> CalculateAsync(
        EosSeparationFacts facts, EmployeePayProfile profile, string profileReason, Guid? settlementId, CancellationToken ct)
    {
        if (facts.ServiceStartDate is null && facts.LeaveDaysBalance is null)
            throw new EndOfServiceCalculationException(NoSnapshotMessage);
        if (facts.ServiceStartDate is not DateOnly serviceStart)
            throw new EndOfServiceCalculationException(NoServiceStartMessage);
        var serviceRegime = facts.ServiceRegimeCode?.Trim();
        if (string.IsNullOrEmpty(serviceRegime))
            throw new EndOfServiceCalculationException(EndOfServiceCalculator.NoRuleMessage("—", facts.SeparationType));

        var (payrollRegime, regimeNote) = PayrollRegimeOf(serviceRegime, facts.PayrollRegimeCode);
        if (payrollRegime is null)
            throw new EndOfServiceCalculationException(EndOfServiceCalculator.NoRuleMessage(serviceRegime, facts.SeparationType));

        var version = await repository.GetGoverningConfigurationAsync(facts.EffectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), payrollRegime, ct)
            ?? throw new EndOfServiceCalculationException(EndOfServiceCalculator.NoRuleMessage(serviceRegime, facts.SeparationType));
        var rule = EosRuleResolver.Resolve(version.EosRules, serviceRegime, facts.SeparationType)
            ?? throw new EndOfServiceCalculationException(EndOfServiceCalculator.NoRuleMessage(serviceRegime, facts.SeparationType));

        if (PayrollInterimGate.RefusalForRun(version, guard, calendar) is string refusal)
            throw new EndOfServiceCalculationException(refusal);
        if (rule.LegalStatus == PayrollLegalValueStatus.Interim)
        {
            if (string.IsNullOrWhiteSpace(rule.InterimExceptionId))
                throw new EndOfServiceCalculationException($"قاعدة نهاية الخدمة {rule.RegimeCode}/{rule.SeparationTypeCode} مؤقتة بلا استثناء");
            if (!PayrollInterimGate.Today(guard, calendar)(rule.InterimExceptionId))
                throw new EndOfServiceCalculationException(guard is null
                    ? PayrollInterimGate.GuardMissing
                    : PayrollFrameworkGovernance.ExceptionExpired(rule.InterimExceptionId));
        }

        var paid = await OverpaymentDetector.LoadAsync(repository, facts.EmployeeId, facts.EffectiveDate, settlementId, ct);
        var installments = await repository.DeductionRecords
            .Where(d => d.EmployeeId == facts.EmployeeId
                        && d.DeductionType == AdvanceRecoveryType
                        && d.AppliedInRunId == null
                        && d.ApprovalStatus == ManualInputApprovalStatus.Approved
                        && (d.SettledBySettlementId == null || d.SettledBySettlementId == settlementId))
            .OrderBy(d => d.InstallmentNumber).ThenBy(d => d.DueDate).ThenBy(d => d.Id)
            .ToListAsync(ct);

        var effective = facts.EffectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var allowances = await repository.AllowanceRecords.AsNoTracking()
            .Where(a => a.EmployeeId == facts.EmployeeId
                        && a.ApprovalStatus == ManualInputApprovalStatus.Approved
                        && a.EffectiveFrom <= effective
                        && (a.EffectiveTo == null || a.EffectiveTo >= effective))
            .Select(a => new EosAllowanceInput(a.Id, a.AllowanceType != null ? a.AllowanceType.NameAr : "بدل", a.Amount))
            .ToListAsync(ct);

        // The first unpaid day: after the last posted regular period that paid him, never before the counted service or his pay.
        var firstPayDay = await repository.EmployeePayProfiles.AsNoTracking()
            .Where(p => p.EmployeeId == facts.EmployeeId && p.EffectiveFrom >= serviceStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
            .Select(p => (DateTime?)p.EffectiveFrom)
            .MinAsync(ct);
        var payStart = DateOnly.FromDateTime(firstPayDay ?? profile.EffectiveFrom);
        if (payStart < serviceStart)
            payStart = serviceStart;
        var unpaidFrom = paid.LastPaidPeriodEnd is DateOnly lastPaid && lastPaid.AddDays(1) > payStart ? lastPaid.AddDays(1) : payStart;

        var clearance = await repository.SeparationClearanceStates.AsNoTracking()
            .Where(c => c.SeparationRecordId == facts.SeparationRecordId)
            .Select(c => new { c.Status, c.OpenItems })
            .FirstOrDefaultAsync(ct);

        var from = unpaidFrom < facts.EffectiveDate ? unpaidFrom : facts.EffectiveDate;
        var to = facts.EffectiveDate;
        foreach (var line in paid.PostedLinesPastEffective)
        {
            if (line.PeriodStart < from) from = line.PeriodStart;
            if (line.PeriodEnd > to) to = line.PeriodEnd;
        }

        var reference = await PayrollFrameworkReferenceData.LoadAsync(repository, version, ct);
        var holidays = PayrollRunCalculationSupport.BuildHolidaySet(from, to, reference.Holidays).OrderBy(d => d).ToList();

        var inputs = new EndOfServiceInputs
        {
            EmployeeId = facts.EmployeeId,
            SeparationRecordId = facts.SeparationRecordId,
            SeparationType = facts.SeparationType,
            EffectiveDate = facts.EffectiveDate,
            ServiceRegimeCode = serviceRegime,
            PayrollRegimeCode = payrollRegime,
            RegimeNote = regimeNote,
            ServiceStartDate = serviceStart,
            ServiceInterruptionDays = facts.ServiceInterruptionDays,
            ServiceRecordSummary = facts.ServiceRecordSummary,
            LeaveDaysBalance = facts.LeaveDaysBalance ?? 0m,
            LeaveBalanceBasis = facts.LeaveBalanceBasis,
            PayProfileId = profile.Id,
            PayProfileReason = profileReason,
            BaseSalary = profile.BaseSalary,
            FixedAllowances = allowances,
            UnpaidFrom = unpaidFrom,
            LastPaidPeriodEnd = paid.LastPaidPeriodEnd,
            PostedLinesPastEffective = paid.PostedLinesPastEffective,
            CorrectionRecoveries = paid.CorrectionRecoveries
                .Select(d => new EosDeductionInput(d.Id, d.Amount, d.InstallmentNumber, d.DueDate, d.SourceReference)).ToList(),
            AdvanceInstallments = installments
                .Select(d => new EosDeductionInput(d.Id, d.Amount, d.InstallmentNumber, d.DueDate, d.SourceReference)).ToList(),
            ClearanceStatus = clearance?.Status ?? SeparationClearanceState.NotStarted,
            ClearanceOpenItems = clearance?.OpenItems ?? 0,
            Holidays = holidays,
            FrameworkVersionId = version.Id,
            FrameworkCode = version.Code,
            FrameworkVersionNumber = version.VersionNumber,
            FrameworkHashSchemaVersion = version.HashSchemaVersion,
            FrameworkContentHash = version.ContentHash
        };

        var result = EndOfServiceCalculator.Calculate(inputs, rule, version);
        return new EosCalculated(inputs, inputs.Hash(rule, version), rule, version, result,
            [.. installments, .. paid.CorrectionRecoveries]);
    }

    /// <summary>The payroll regime whose version decides: the record's; for a special service regime (which maps to none), the payroll's
    /// default <c>LAW_50_2004</c>, named in the inputs; otherwise none (the party faults).</summary>
    public static (string? Code, string? Note) PayrollRegimeOf(string serviceRegime, string? recordPayrollRegime)
    {
        if (!string.IsNullOrWhiteSpace(recordPayrollRegime))
            return (recordPayrollRegime.Trim(), null);
        return SpecialRegimes.Contains(serviceRegime, StringComparer.Ordinal)
            ? (LegalRegimeCodes.Law50_2004, SpecialRegimeNote)
            : (null, null);
    }
}
