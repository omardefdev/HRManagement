using Payroll.Domain.Constants;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.Engine;
using Payroll.Domain.Services.Engine.Rules;

namespace HRManagement.UnitTests;

public class PayrollRegimeAndRulesTests
{
    [Fact]
    public void PayrollRegimeSeed_Creates_Both_Regimes()
    {
        var law50 = PayrollRegimeSeed.CreateLaw50Configuration();
        var civil = PayrollRegimeSeed.CreateCivilServiceConfiguration();

        Assert.Equal(LegalRegimeCodes.Law50_2004, law50.RegimeCode);
        Assert.Equal(LegalRegimeCodes.CivilService2026, civil.RegimeCode);
        Assert.Equal(5, law50.TaxBrackets.Count);
        Assert.Equal(5, civil.TaxBrackets.Count);
    }

    /// <summary>PLAN-64 (§2): the gratuity follows the version's rule, never the four old fields (kept in the content, read by no
    /// calculation): the same rule gives the same gratuity whatever the old fields say.</summary>
    [Fact]
    public void EndOfServiceCalculator_Uses_the_rule_s_tiers_not_the_old_fields()
    {
        var version = Sep064Fixtures.Law53();
        var rule = Payroll.Domain.Services.PayrollConfigurationVersioning.CopyEosRule(Sep064Fixtures.Rule(version, "law53", "Resignation"), version.Id, version.TenantId);
        rule.GratuityTiersJson = EosGratuityTiers.Serialize([new EosGratuityTier(3m, 0.4m), new EosGratuityTier(null, 0.8m)]);
        var inputs = Sep064Fixtures.Inputs(version, "law53", "Resignation", new DateOnly(2021, 1, 1), new DateOnly(2024, 12, 31), 10_000m,
            unpaidFrom: new DateOnly(2025, 1, 1), lastPaid: new DateOnly(2024, 12, 31));

        decimal Gratuity(PayrollConfiguration v) => Payroll.Domain.Services.EndOfService.EndOfServiceCalculator.Calculate(inputs, rule, v)
            .Lines.Where(l => l.Kind == EosLineKind.Gratuity).Sum(l => l.Amount);

        Assert.Equal(10_000m * 0.4m * 3m + 10_000m * 0.8m * 1m, Gratuity(version));
        version.EosGratuityRateFirstPeriod = 9m;
        version.EosGratuityFirstYearsThreshold = 1;
        version.EosGratuityRateAfterThreshold = 9m;
        version.LeavePayoutDailyDivisor = 1;
        Assert.Equal(10_000m * 0.4m * 3m + 10_000m * 0.8m * 1m, Gratuity(version));
    }

    [Fact]
    public void StatutoryDeductionRule_Applies_Percentage()
    {
        var context = BuildContext(statutoryTypes:
        [
            new DeductionType { NameAr = "تأمين", IsStatutory = true, Percentage = 5m }
        ]);
        var result = new PayrollCalculationResult
        {
            Line = new SalaryLine { PayrollRunId = Guid.NewGuid(), EmployeeId = Guid.NewGuid() },
            GrossPay = 10_000m
        };

        new StatutoryDeductionEngineRule().Apply(context, result);
        Assert.Equal(500m, result.TotalDeductions);
    }

    [Fact]
    public void AllowanceRule_Sums_Allowances()
    {
        var context = BuildContext(allowances:
        [
            new AllowanceRecord { Amount = 100m, AllowanceType = new CompensationType { NameAr = "بدل" } },
            new AllowanceRecord { Amount = 200m, AllowanceType = new CompensationType { NameAr = "بدل2" } }
        ]);
        var result = new PayrollCalculationResult
        {
            Line = new SalaryLine { PayrollRunId = Guid.NewGuid(), EmployeeId = Guid.NewGuid() }
        };

        new AllowanceRule().Apply(context, result);
        Assert.Equal(300m, result.GrossPay);
    }

    [Fact]
    public void TaxRule_Applies_Exemption_From_Config()
    {
        var config = PayrollRegimeSeed.CreateLaw50Configuration();
        config.TaxExemptionAmount = 9_000m;
        config.TaxBrackets =
        [
            new TaxBracket { UpperLimit = decimal.MaxValue, RatePercent = 10m, SortOrder = 0 }
        ];
        var context = BuildContext(config: config);

        var result = new PayrollCalculationResult
        {
            Line = new SalaryLine { PayrollRunId = Guid.NewGuid(), EmployeeId = Guid.NewGuid() },
            GrossPay = 10_000m
        };

        new TaxRule().Apply(context, result);
        Assert.Equal(100m, result.TotalDeductions);
    }

    private static PayrollCalculationContext BuildContext(
        PayrollConfiguration? config = null,
        IReadOnlyList<AllowanceRecord>? allowances = null,
        IReadOnlyList<DeductionType>? statutoryTypes = null) => new()
        {
            PayrollRunId = Guid.NewGuid(),
            EmployeeId = Guid.NewGuid(),
            PeriodStart = new DateOnly(2026, 5, 1),
            PeriodEnd = new DateOnly(2026, 5, 31),
            WorkingDaysInPeriod = 22,
            EmployeeWorkingDays = 22,
            MonthlyBaseSalary = 10_000m,
            Allowances = allowances ?? [],
            Deductions = [],
            StatutoryDeductionTypes = statutoryTypes ?? [],
            Adjustments = [],
            AbsenceDeductions = [],
            Configuration = config ?? PayrollRegimeSeed.CreateLaw50Configuration(),
            ExtraHolidays = new HashSet<DateOnly>()
        };
}
