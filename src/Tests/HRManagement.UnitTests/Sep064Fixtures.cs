using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;

namespace HRManagement.UnitTests;

/// <summary>PLAN-64: the versions, rules and inputs the end-of-service unit tests share — the seed's legacy versions with the packs'
/// interim rules, and a settlement's inputs with every field named.</summary>
internal static class Sep064Fixtures
{
    public static PayrollConfiguration Law50() => Fixed(PayrollRegimeSeed.CreateLaw50Configuration(), 50);

    public static PayrollConfiguration Law53() => Fixed(PayrollRegimeSeed.CreateLaw53Configuration(), 53);

    /// <summary>The version and its rules with fixed ids: the same case read twice is the same version and rule (the inputs' hash names them).</summary>
    private static PayrollConfiguration Fixed(PayrollConfiguration version, int law)
    {
        version.Id = new Guid($"64000000-0000-4000-80{law:D2}-000000000000");
        var n = 0;
        foreach (var rule in version.EosRules.OrderBy(r => r.SortOrder))
        {
            rule.Id = new Guid($"64000000-0000-4000-80{law:D2}-{++n:D12}");
            rule.PayrollConfigurationId = version.Id;
        }

        return version;
    }

    public static EosRule Rule(PayrollConfiguration version, string regime, string type) =>
        EosRuleResolver.Resolve(version.EosRules, regime, type)
        ?? throw new InvalidOperationException($"no rule {regime}/{type}");

    /// <summary>The seed's recurring official holidays, expanded over the years a case counts.</summary>
    public static IReadOnlyList<DateOnly> Holidays(int fromYear, int toYear) =>
        PayrollRunCalculationSupport.BuildHolidaySet(new DateOnly(fromYear, 1, 1), new DateOnly(toYear, 12, 31), PayrollRegimeSeed.CreateDefaultHolidays())
            .OrderBy(d => d).ToList();

    public static EndOfServiceInputs Inputs(
        PayrollConfiguration version,
        string serviceRegime,
        string type,
        DateOnly serviceStart,
        DateOnly effective,
        decimal baseSalary,
        DateOnly unpaidFrom,
        decimal leaveDays = 0m,
        IReadOnlyList<EosAllowanceInput>? allowances = null,
        IReadOnlyList<EosPostedLineInput>? posted = null,
        IReadOnlyList<EosDeductionInput>? installments = null,
        IReadOnlyList<EosDeductionInput>? corrections = null,
        DateOnly? lastPaid = null,
        string clearance = "Open",
        int openItems = 0,
        int interruptionDays = 0) => new()
        {
            EmployeeId = new Guid("64000000-0000-4000-8000-000000000001"),
            SeparationRecordId = new Guid("64000000-0000-4000-8000-000000000002"),
            SeparationType = type,
            EffectiveDate = effective,
            ServiceRegimeCode = serviceRegime,
            PayrollRegimeCode = version.RegimeCode,
            ServiceStartDate = serviceStart,
            ServiceInterruptionDays = interruptionDays,
            LeaveDaysBalance = leaveDays,
            LeaveBalanceBasis = "اختبار",
            PayProfileId = new Guid("64000000-0000-4000-8000-000000000003"),
            PayProfileReason = "ملف الأجر النشط عند التنفيذ",
            BaseSalary = baseSalary,
            FixedAllowances = allowances ?? [],
            UnpaidFrom = unpaidFrom,
            LastPaidPeriodEnd = lastPaid,
            PostedLinesPastEffective = posted ?? [],
            AdvanceInstallments = installments ?? [],
            CorrectionRecoveries = corrections ?? [],
            ClearanceStatus = clearance,
            ClearanceOpenItems = openItems,
            Holidays = Holidays(Math.Min(unpaidFrom.Year, effective.Year), effective.Year + 1),
            FrameworkVersionId = version.Id,
            FrameworkCode = version.Code,
            FrameworkVersionNumber = version.VersionNumber,
            FrameworkHashSchemaVersion = version.HashSchemaVersion,
            FrameworkContentHash = version.ContentHash
        };

    public static EosDeductionInput Installment(int number, decimal amount, string due) =>
        new(new Guid($"64000000-0000-4000-8001-{number:D12}"), amount, number, DateOnly.Parse(due), "AdvanceRequestId=test");
}
