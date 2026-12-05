using System.Globalization;
using System.Text;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64 (§2): the golden cases of the one end-of-service calculation — a (law50, the last days), b (law53, the tiered gratuity), c (the
/// debt → a receivable), d (paid past the date → a recovery), and a death (the estate). The expected amounts are computed here from the
/// rule's published values and the case's inputs, never from a legal number written in the test; the table these cases render is the one
/// committed for the legal and payroll signatures (<c>docs/fun-separation/sep064-golden-cases.md</c>).
/// </summary>
public sealed class Sep064CalculatorGoldenTests
{
    private static decimal Round(PayrollConfiguration v, decimal x) => v.RoundMoney(x);

    private static int Wd(PayrollConfiguration v, EndOfServiceInputs i, DateOnly from, DateOnly to) =>
        PayrollPeriodRules.CountWorkingDays(from, to, v, i.Holidays.ToHashSet());

    public sealed record GoldenCase(string Id, string Title, PayrollConfiguration Version, EosRule Rule, EndOfServiceInputs Inputs);

    public static IReadOnlyList<GoldenCase> Cases()
    {
        var law50 = Sep064Fixtures.Law50();
        var law53 = Sep064Fixtures.Law53();
        return
        [
            new("a", "law50 — استقالة نافذة 2026-05-20، خدمة من 2006، سلفة 6 أقساط سُدد منها 3",
                law50, Sep064Fixtures.Rule(law50, "law50", "Resignation"),
                Sep064Fixtures.Inputs(law50, "law50", "Resignation", new DateOnly(2006, 3, 1), new DateOnly(2026, 5, 20), 750_000m,
                    unpaidFrom: new DateOnly(2026, 5, 1), leaveDays: 7.51m,
                    allowances: [new EosAllowanceInput(new Guid("64000000-0000-4000-8002-000000000001"), "بدل سكن", 100_000m)],
                    installments: [Sep064Fixtures.Installment(4, 60_000m, "2026-06-05"), Sep064Fixtures.Installment(5, 60_000m, "2026-07-05"),
                        Sep064Fixtures.Installment(6, 60_000m, "2026-08-05")],
                    lastPaid: new DateOnly(2026, 4, 30), openItems: 1)),
            new("b", "law53 — استقالة نافذة 2026-05-20، خدمة من 2019 (أربعة عقود متتالية)",
                law53, Sep064Fixtures.Rule(law53, "law53", "Resignation"),
                Sep064Fixtures.Inputs(law53, "law53", "Resignation", new DateOnly(2019, 2, 1), new DateOnly(2026, 5, 20), 600_000m,
                    unpaidFrom: new DateOnly(2026, 5, 1), leaveDays: 12m, lastPaid: new DateOnly(2026, 4, 30), clearance: "Closed")),
            new("c", "law50 — دين أكبر من الاستحقاق: سلفة 1,200,000 لم يُسدد منها شيء",
                law50, Sep064Fixtures.Rule(law50, "law50", "Resignation"),
                Sep064Fixtures.Inputs(law50, "law50", "Resignation", new DateOnly(2024, 1, 1), new DateOnly(2026, 5, 20), 400_000m,
                    unpaidFrom: new DateOnly(2026, 5, 17), leaveDays: 0m,
                    installments: Enumerable.Range(1, 6).Select(n => Sep064Fixtures.Installment(n, 200_000m, $"2026-{n + 5:D2}-05")).ToList(),
                    lastPaid: new DateOnly(2026, 5, 16), clearance: "Closed")),
            new("d", "law50 — رواتب أيار مُرحّلة كاملة، النفاذ 2026-05-20",
                law50, Sep064Fixtures.Rule(law50, "law50", "Resignation"),
                Sep064Fixtures.Inputs(law50, "law50", "Resignation", new DateOnly(2015, 1, 1), new DateOnly(2026, 5, 20), 500_000m,
                    unpaidFrom: new DateOnly(2026, 6, 1), leaveDays: 3m,
                    posted: [new EosPostedLineInput(new Guid("64000000-0000-4000-8003-000000000001"), new Guid("64000000-0000-4000-8003-000000000002"),
                        new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 560_000m)],
                    lastPaid: new DateOnly(2026, 5, 31), clearance: "Closed")),
            new("death", "law53 — وفاة نافذة 2026-05-20، تُصرف للتركة بعد حصر الإرث",
                law53, Sep064Fixtures.Rule(law53, "law53", "Death"),
                Sep064Fixtures.Inputs(law53, "law53", "Death", new DateOnly(2010, 7, 1), new DateOnly(2026, 5, 20), 900_000m,
                    unpaidFrom: new DateOnly(2026, 5, 1), leaveDays: 20m, lastPaid: new DateOnly(2026, 4, 30), clearance: "Closed")),
        ];
    }

    private static GoldenCase Case(string id) => Cases().Single(c => c.Id == id);

    private static EndOfServiceCalculationResult Calc(GoldenCase c) => EndOfServiceCalculator.Calculate(c.Inputs, c.Rule, c.Version);

    private static decimal Amount(EndOfServiceCalculationResult r, EosLineKind kind) => r.Lines.Where(l => l.Kind == kind).Sum(l => l.Amount);

    [Fact]
    public void Case_a_law50_last_days_leave_once_recovered_advances_no_gratuity()
    {
        var c = Case("a");
        var i = c.Inputs;
        var r = Calc(c);

        // The years from 2006 by the calendar, not from the profile's date.
        Assert.Equal(Round(c.Version, ServiceYearsCalculator.Years(i.ServiceStartDate, i.EffectiveDate)), r.ServiceYears);
        Assert.Equal(20.22m, r.ServiceYears);

        // The last days: base and the fixed allowance by the version's working days, 1..20 May.
        var monthly = i.BaseSalary + i.FixedAllowances.Sum(a => a.Amount);
        var expectedFinal = Round(c.Version, monthly * Wd(c.Version, i, new DateOnly(2026, 5, 1), i.EffectiveDate)
                                                     / Wd(c.Version, i, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31)));
        Assert.Equal(expectedFinal, Amount(r, EosLineKind.FinalPay));

        // The leave payout by the balance and the rule's divisor, no cap (the badge).
        Assert.Null(c.Rule.LeavePayoutMaxDays);
        Assert.Equal(Round(c.Version, i.LeaveDaysBalance * i.BaseSalary / c.Rule.LeaveDailyDivisor), Amount(r, EosLineKind.LeavePayout));
        Assert.Contains(r.Lines, l => l.Kind == EosLineKind.LeavePayout && l.Basis.Contains("بانتظار التصديق", StringComparison.Ordinal));

        // No gratuity (a pension regime): one zero line that says why.
        Assert.Equal(EosGratuityMode.None, c.Rule.GratuityMode);
        var gratuity = Assert.Single(r.Lines, l => l.Kind == EosLineKind.Gratuity);
        Assert.Equal(0m, gratuity.Amount);

        // The three unapplied installments, once, in one line; the information line names the open clearance item.
        var advance = Assert.Single(r.Lines, l => l.Kind == EosLineKind.AdvanceRecovery);
        Assert.Equal(-i.AdvanceInstallments.Sum(d => d.Amount), advance.Amount);
        Assert.Equal(3m, advance.Quantity);
        Assert.Equal(0m, Assert.Single(r.Lines, l => l.Kind == EosLineKind.AssetLiabilityInfo).Amount);

        // Every line carries its legal source; the net is the lines' sum; exempt: no tax line.
        Assert.All(r.Lines, l => Assert.Equal(c.Rule.LegalSourceId, l.LegalSourceId));
        Assert.DoesNotContain(r.Lines, l => l.Kind == EosLineKind.Tax);
        Assert.Equal(r.Lines.Sum(l => l.Amount), r.Net);
        Assert.Equal(r.Net, r.NetPayable);
        Assert.Equal(0m, r.Receivable);
        Assert.Equal(EosPayeeKind.Employee, r.PayeeKind);
    }

    [Fact]
    public void Case_b_law53_tiered_gratuity_from_the_rule_s_tiers()
    {
        var c = Case("b");
        var r = Calc(c);
        var years = Round(c.Version, ServiceYearsCalculator.Years(c.Inputs.ServiceStartDate, c.Inputs.EffectiveDate));
        Assert.Equal(years, r.ServiceYears);

        var expected = 0m;
        decimal previous = 0;
        foreach (var tier in c.Rule.Tiers)
        {
            var inTier = Math.Max(0m, Math.Min(years, tier.UpToYears ?? decimal.MaxValue) - previous);
            expected += Round(c.Version, inTier * tier.Rate * c.Inputs.BaseSalary);
            previous = tier.UpToYears ?? previous;
        }

        Assert.Equal(EosGratuityMode.Tiered, c.Rule.GratuityMode);
        Assert.Equal(2, r.Lines.Count(l => l.Kind == EosLineKind.Gratuity));
        Assert.Equal(expected, Amount(r, EosLineKind.Gratuity));
        Assert.True(expected > 0);
    }

    [Fact]
    public void Case_c_a_debt_beyond_the_entitlement_is_a_receivable_never_a_net_cut_to_zero()
    {
        var r = Calc(Case("c"));
        Assert.True(r.Net < 0);
        Assert.Equal(0m, r.NetPayable);
        Assert.Equal(-r.Net, r.Receivable);
        Assert.Equal(r.Entitlements + r.Recoveries, r.Net);
    }

    [Fact]
    public void Case_d_paid_past_the_date_is_recovered_and_the_last_days_are_zero()
    {
        var c = Case("d");
        var r = Calc(c);
        var line = c.Inputs.PostedLinesPastEffective.Single();
        var after = Wd(c.Version, c.Inputs, c.Inputs.EffectiveDate.AddDays(1), line.PeriodEnd);
        var period = Wd(c.Version, c.Inputs, line.PeriodStart, line.PeriodEnd);

        Assert.Equal(-Round(c.Version, line.GrossPay * after / period), Amount(r, EosLineKind.OverpaymentRecovery));
        var final = Assert.Single(r.Lines, l => l.Kind == EosLineKind.FinalPay);
        Assert.Equal(0m, final.Amount);
        Assert.Contains("2026-05-31", final.ExplanationAr, StringComparison.Ordinal);
    }

    [Fact]
    public void Death_is_calculated_and_paid_to_the_estate()
    {
        var c = Case("death");
        var r = Calc(c);
        Assert.Equal(EosPayeeKind.Estate, c.Rule.PayeeKind);
        Assert.Equal(EosPayeeKind.Estate, r.PayeeKind);
        Assert.True(Amount(r, EosLineKind.Gratuity) > 0);
    }

    [Fact]
    public void The_same_inputs_give_the_same_hash_and_lines_and_another_input_another_hash()
    {
        foreach (var c in Cases())
        {
            var again = Case(c.Id);
            Assert.Equal(c.Inputs.Hash(c.Rule, c.Version), again.Inputs.Hash(again.Rule, again.Version));
            Assert.Equal(Calc(c).Lines, Calc(again).Lines);
            var changed = c.Inputs with { LeaveDaysBalance = c.Inputs.LeaveDaysBalance + 1 };
            Assert.NotEqual(c.Inputs.Hash(c.Rule, c.Version), changed.Hash(c.Rule, c.Version));
        }
    }

    [Fact]
    public void The_inputs_survive_their_json_and_hash_the_same()
    {
        var c = Case("a");
        var back = EndOfServiceInputs.FromJson(c.Inputs.ToJson())!;
        Assert.Equal(c.Inputs.Hash(c.Rule, c.Version), back.Hash(c.Rule, c.Version));
        Assert.Equal(Calc(c).Lines, EndOfServiceCalculator.Calculate(back, c.Rule, c.Version).Lines);
    }

    [Fact]
    public void No_rule_is_an_error_that_names_the_regime_and_type()
    {
        var c = Case("a");
        var ex = Assert.Throws<EndOfServiceCalculationException>(() => EndOfServiceCalculator.Calculate(c.Inputs, null, c.Version));
        Assert.Equal("لا قاعدة نهاية خدمة منشورة للنظام law50/النوع Resignation", ex.Message);
    }

    [Fact]
    public void A_malformed_tiered_rule_is_an_error()
    {
        var c = Case("b");
        var bad = PayrollConfigurationVersioning.CopyEosRule(c.Rule, c.Version.Id, c.Version.TenantId);
        bad.GratuityTiersJson = "[]";
        Assert.Throws<EndOfServiceCalculationException>(() => EndOfServiceCalculator.Calculate(c.Inputs, bad, c.Version));
    }

    [Fact]
    public void A_cap_limits_the_paid_leave_days_and_a_negative_balance_pays_nothing()
    {
        var c = Case("b");
        var capped = PayrollConfigurationVersioning.CopyEosRule(c.Rule, c.Version.Id, c.Version.TenantId);
        capped.LeavePayoutMaxDays = 5;
        var r = EndOfServiceCalculator.Calculate(c.Inputs, capped, c.Version);
        var leave = Assert.Single(r.Lines, l => l.Kind == EosLineKind.LeavePayout);
        Assert.Equal(5m, leave.Quantity);

        var negative = EndOfServiceCalculator.Calculate(c.Inputs with { LeaveDaysBalance = -3m }, c.Rule, c.Version);
        Assert.Equal(0m, Assert.Single(negative.Lines, l => l.Kind == EosLineKind.LeavePayout).Amount);
    }

    [Fact]
    public void A_taxable_rule_takes_the_version_s_brackets_through_the_engine()
    {
        var c = Case("b");
        var taxable = PayrollConfigurationVersioning.CopyEosRule(c.Rule, c.Version.Id, c.Version.TenantId);
        taxable.TaxTreatment = EosTaxTreatment.Taxable;
        var r = EndOfServiceCalculator.Calculate(c.Inputs, taxable, c.Version);
        var brackets = c.Version.TaxBrackets.OrderBy(b => b.SortOrder)
            .Select(b => new PayrollEngine.TaxBracketEntry(b.UpperLimit, b.RatePercent / 100m)).ToList();
        Assert.Equal(-PayrollEngine.CalculateTax(r.Entitlements, brackets, c.Version), Amount(r, EosLineKind.Tax));
    }

    public const string DocumentPath = "docs/fun-separation/sep064-golden-cases.md";
    private const string WriteVariable = "SEP064_WRITE_GOLDEN";

    /// <summary>
    /// The signature document holds every case exactly as the calculator renders it, so a signed table is the calculation the product runs.
    /// <c>SEP064_WRITE_GOLDEN=1</c> writes the document again (its introduction and its signature table included).
    /// </summary>
    [Fact]
    public void The_signature_document_holds_every_case_as_the_calculator_gives_it()
    {
        var path = Path.Combine(RepoPaths.Root, DocumentPath);
        var cases = Cases().Select(c => Render(c).Replace("\r\n", "\n", StringComparison.Ordinal)).ToList();
        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
            System.IO.File.WriteAllText(path, Document(cases), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var document = System.IO.File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.All(cases, c => Assert.Contains(c, document, StringComparison.Ordinal));
        Assert.Contains("| Case | Legal (name, date, signature) | Payroll (name, date, signature) |", document, StringComparison.Ordinal);
    }

    private static string Document(IReadOnlyList<string> cases)
    {
        var text = new StringBuilder();
        text.Append("""
            # PLAN-64 — the golden cases of the final settlement (for the legal and payroll signatures)

            > **الحالة:** القواعد كلها مؤقتة (`Interim`) باستثناءات STR-002 (`EX-STR2-LAW50-UNCERTIFIED`، `EX-STR2-LAW53-UNCERTIFIED`) حتى
            > 2027-01-31 — هذا الجدول هو ما يُعرض على الشؤون القانونية والرواتب للتوقيع قبل اعتماد القواعد.
            >
            > **Status:** every rule here is interim (`Interim`) under STR-002's exceptions until 2027-01-31. This table is what the legal and
            > payroll owners sign before the rules are ratified.

            Each case is a unit test of `Sep064CalculatorGoldenTests` (`src/Tests/HRManagement.UnitTests/`): its inputs, the end-of-service rule of
            its framework version (the packs' interim rules: `docs/syr/payroll-framework-packs/law50-interim.json`, `law53-interim.json`), and
            the lines the one calculator (`EndOfServiceCalculator`) gives. The test `The_signature_document_holds_every_case_as_the_calculator_gives_it`
            keeps this document equal to the calculation (`SEP064_WRITE_GOLDEN=1` writes it again). The acceptance class AC-SEP-64 computes each
            scenario's table the same way on the production-like stack; its tables are in the PR run's evidence (folder `AC-SEP-64`).

            Read a table as: the last days (one line per unpaid month, by the version's proration basis), the leave payout (the balance, capped
            by the rule, × the base ÷ the rule's divisor), the gratuity (none for a regime with a pension — D-SEP-2; by the law53 tiers —
            D-PAY-7), what a posted run paid past the effective date (recovered), the unapplied advance installments (once), then the net: a
            positive net is payable, a negative one is a receivable on the employee (never cut to zero).


            """.Replace("\r\n", "\n", StringComparison.Ordinal));
        foreach (var c in cases)
            text.Append(c).Append('\n');
        text.Append("""
            ## Signatures

            | Case | Legal (name, date, signature) | Payroll (name, date, signature) |
            |---|---|---|

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
        foreach (var c in Cases())
            text.Append(CultureInfo.InvariantCulture, $"| {c.Id} — {c.Title} |  |  |\n");
        return text.ToString();
    }

    /// <summary>The table of a case as the signature document shows it: its inputs, its rule, its lines and its net.</summary>
    public static string Render(GoldenCase c)
    {
        var r = Calc(c);
        var i = c.Inputs;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"### {c.Id} — {c.Title}");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"Inputs: service regime `{i.ServiceRegimeCode}`, type `{i.SeparationType}`, service start {i.ServiceStartDate:yyyy-MM-dd}, effective {i.EffectiveDate:yyyy-MM-dd}, base {i.BaseSalary:N2}, fixed allowances {i.FixedAllowances.Sum(a => a.Amount):N2}, first unpaid day {i.UnpaidFrom:yyyy-MM-dd}, leave balance {i.LeaveDaysBalance:0.##} days, clearance {i.ClearanceStatus}.");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"Rule: `{c.Rule.RegimeCode}/{c.Rule.SeparationTypeCode}` of `{c.Version.Code}` v{c.Version.VersionNumber} — gratuity {c.Rule.GratuityMode} {c.Rule.GratuityTiersJson}, leave payout {c.Rule.LeavePayout} (cap {(c.Rule.LeavePayoutMaxDays?.ToString(CultureInfo.InvariantCulture) ?? "none — pending ratification")}, divisor {c.Rule.LeaveDailyDivisor}), last days {c.Rule.FinalPay}, tax {c.Rule.TaxTreatment}, payee {c.Rule.PayeeKind}, {c.Rule.LegalStatus} `{c.Rule.InterimExceptionId}`.");
        text.AppendLine();
        text.AppendLine("| # | Component | Basis | Quantity | Rate | Amount |");
        text.AppendLine("|---|---|---|---:|---:|---:|");
        foreach (var l in r.Lines)
            text.AppendLine(CultureInfo.InvariantCulture, $"| {l.SortOrder + 1} | {l.Kind} | {l.Basis} | {l.Quantity:0.##} | {l.Rate:N2} | {l.Amount:N2} |");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"Service years {r.ServiceYears:0.00}; entitlements {r.Entitlements:N2}; recoveries {r.Recoveries:N2}; **net {r.Net:N2}**; payable {r.NetPayable:N2}; receivable {r.Receivable:N2}; payee {r.PayeeKind}.");
        return text.ToString();
    }
}
