using Payroll.Domain.Entities;
using Payroll.Domain.Services.Engine;

namespace Payroll.Application.Services;

/// <summary>PAY-003: one employee calculate package (persist atomically in one transaction).</summary>
public sealed class PayrollEmployeeCalculationPackage
{
    public required SalaryLine Line { get; init; }
    public required IReadOnlyList<SalaryLineComponent> Components { get; init; }
    public required IReadOnlyList<DeductionRecord> DeductionsToApply { get; init; }
    public required IReadOnlyList<PayrollAdjustment> AdjustmentsToApply { get; init; }
    public required IReadOnlyList<AbsenceDeduction> AbsencesToApply { get; init; }
}

public static class PayrollEmployeeCalculationUnit
{
    /// <summary>
    /// The version a run's input snapshot records (<c>PayrollRunInputSnapshot.ProfileVersion</c>, 128 characters). A version in force has
    /// no end, so its text is as before; PLAN-73's run reads a closed version for a month before a later one, and its end is written as a
    /// date (with the round-trip form the text would pass 128).
    /// </summary>
    public static string ComputeProfileVersion(EmployeePayProfile profile) =>
        FormattableString.Invariant(
            $"{profile.UpdatedAt:O}|{profile.BaseSalary:F2}|{profile.PayGradeId:D}|{profile.EffectiveFrom:O}|{profile.EffectiveTo:yyyy-MM-dd}");

    public static PayrollEmployeeCalculationPackage Build(
        IPayrollEngine engine,
        PayrollRun run,
        EmployeePayProfile profile,
        PayGrade? grade,
        PayrollConfiguration config,
        IReadOnlySet<DateOnly> extraHolidays,
        IEnumerable<AllowanceRecord> allowances,
        IList<DeductionRecord> deductions,
        IEnumerable<DeductionType> deductionTypes,
        IList<PayrollAdjustment> adjustments,
        IList<AbsenceDeduction> absences,
        Guid? bankAccountId = null)
    {
        var context = PayrollRunCalculationSupport.BuildContext(
            run, profile, grade, config, extraHolidays,
            allowances, deductions, deductionTypes, adjustments, absences);

        var result = engine.Calculate(context);

        // PLAN-55 (D-PAY-15): the line carries the account its run pinned at the snapshot. It is not an input of the amount: the engine
        // never sees it, and neither the input fingerprint nor the profile version covers it.
        result.Line.BankAccountId = bankAccountId;

        // Only what the engine actually charged is marked applied. Marking everything that was
        // loaded retired future advance instalments without ever deducting them.
        return new PayrollEmployeeCalculationPackage
        {
            Line = result.Line,
            Components = result.Components,
            DeductionsToApply = deductions.Where(d => result.ConsumedDeductionIds.Contains(d.Id)).ToList(),
            AdjustmentsToApply = adjustments.Where(a => result.ConsumedAdjustmentIds.Contains(a.Id)).ToList(),
            AbsencesToApply = absences.Where(a => result.ConsumedAbsenceIds.Contains(a.Id)).ToList()
        };
    }
}
