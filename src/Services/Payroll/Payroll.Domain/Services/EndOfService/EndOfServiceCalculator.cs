using System.Globalization;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Services.EndOfService;

/// <summary>One explained line of a settlement, before it is stored.</summary>
public sealed record EndOfServiceLineDraft(
    EosLineKind Kind,
    string Basis,
    decimal Quantity,
    decimal Rate,
    decimal Amount,
    string ExplanationAr,
    string? LegalSourceId,
    int SortOrder,
    string? SourceReference = null);

/// <summary>The calculator's answer: the lines, the service years, the entitlements and recoveries, the net, what is payable and the
/// receivable (the debt beyond the entitlement — never a net cut to zero).</summary>
public sealed record EndOfServiceCalculationResult(
    IReadOnlyList<EndOfServiceLineDraft> Lines,
    decimal ServiceYears,
    decimal Entitlements,
    decimal Recoveries,
    decimal Net,
    decimal NetPayable,
    decimal Receivable,
    EosPayeeKind PayeeKind,
    string TaxNote);

/// <summary>A settlement that cannot be calculated: no published rule, no service start, a malformed rule. The party faults with it.</summary>
public sealed class EndOfServiceCalculationException(string message) : InvalidOperationException(message);

/// <summary>
/// PLAN-64 (§2): the one calculation of an end-of-service settlement — a pure function of the inputs' snapshot, the rule and the version.
/// No value lives here: every rate, threshold, divisor and cap is the rule's or the version's; a missing rule is an error; money is
/// <c>decimal</c>, rounded by the version (<see cref="PayrollConfiguration.RoundMoney"/>). Each component is its own line with its basis,
/// quantity, rate, amount, Arabic explanation and legal source:
/// <list type="bullet">
/// <item><b>FinalPay</b>: the base and the fixed allowances in force, prorated by the version's basis month by month from the first unpaid
/// day to the effective date; zero (one line saying why) when a posted run covered it.</item>
/// <item><b>LeavePayout</b>: <c>min(balance, cap)</c> days at the base ÷ the rule's divisor; a negative balance pays nothing.</item>
/// <item><b>Gratuity</b>: none (a pension regime), or one line per tier on the service years and the rule's base.</item>
/// <item><b>OverpaymentRecovery</b> (negative): a posted period that ran past the effective date — its gross × its working days after the
/// date ÷ its working days; and each free correction recovery, its own line.</item>
/// <item><b>AdvanceRecovery</b> (negative): the unapplied installments, whatever their due date, in one line.</item>
/// <item><b>Tax</b> (negative): only when the rule says <c>Taxable</c>, by the version's brackets through the engine's tax function.</item>
/// <item><b>AssetLiabilityInfo</b>: amount 0, the clearance's open items; never deducted (D-SEP-5).</item>
/// </list>
/// </summary>
public static class EndOfServiceCalculator
{
    public static string NoRuleMessage(string regime, string type) => $"لا قاعدة نهاية خدمة منشورة للنظام {regime}/النوع {type}";

    public static EndOfServiceCalculationResult Calculate(EndOfServiceInputs inputs, EosRule? rule, PayrollConfiguration version)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(version);
        if (rule is null)
            throw new EndOfServiceCalculationException(NoRuleMessage(inputs.ServiceRegimeCode, inputs.SeparationType));
        if (rule.GratuityMode == EosGratuityMode.Tiered && EosGratuityTiers.Problem(rule.Tiers) is string tierProblem)
            throw new EndOfServiceCalculationException($"قاعدة نهاية الخدمة {rule.RegimeCode}/{rule.SeparationTypeCode} معيبة: {tierProblem}");
        if (rule.LeavePayout && rule.LeaveDailyDivisor <= 0)
            throw new EndOfServiceCalculationException($"قاعدة نهاية الخدمة {rule.RegimeCode}/{rule.SeparationTypeCode} بلا قاسم يوم لبدل الإجازات");

        var holidays = inputs.Holidays.ToHashSet();
        var lines = new List<EndOfServiceLineDraft>();
        var order = 0;
        var source = rule.LegalSourceId;
        var allowances = inputs.FixedAllowances.Sum(a => a.Amount);
        var monthly = inputs.BaseSalary + allowances;
        var years = version.RoundMoney(ServiceYearsCalculator.Years(inputs.ServiceStartDate, inputs.EffectiveDate, inputs.ServiceInterruptionDays));

        // 1. The last days.
        if (rule.FinalPay)
            order = FinalPay(inputs, version, holidays, monthly, allowances, source, lines, order);

        // 2. The leave payout.
        if (rule.LeavePayout)
        {
            var balance = inputs.LeaveDaysBalance;
            var days = Math.Max(0m, rule.LeavePayoutMaxDays is int cap ? Math.Min(balance, cap) : balance);
            var amount = version.RoundMoney(days * inputs.BaseSalary / rule.LeaveDailyDivisor);
            var capText = rule.LeavePayoutMaxDays is int max
                ? Invariant($"السقف {max} يوماً")
                : "بلا سقف — بانتظار التصديق";
            var negative = balance < 0 ? Invariant($"؛ الرصيد سالب ({balance:0.##}) فلا بدل") : "";
            lines.Add(new EndOfServiceLineDraft(EosLineKind.LeavePayout,
                Invariant($"رصيد الإجازات {balance:0.##} يوماً ({capText})"),
                days,
                version.RoundMoney(inputs.BaseSalary / rule.LeaveDailyDivisor),
                amount,
                Invariant($"بدل الإجازات: {days:0.##} يوماً × الراتب الأساسي {inputs.BaseSalary:0.00} ÷ {rule.LeaveDailyDivisor}{negative}. أساس الرصيد: {inputs.LeaveBalanceBasis ?? "-"}"),
                source,
                order++));
        }

        // 3. The gratuity.
        order = Gratuity(inputs, rule, version, years, monthly, source, lines, order);

        // 4. What was paid past the effective date, and the free correction recoveries.
        foreach (var line in inputs.PostedLinesPastEffective.OrderBy(l => l.PeriodStart).ThenBy(l => l.LineId))
        {
            var after = Max(inputs.EffectiveDate.AddDays(1), line.PeriodStart);
            var daysAfter = PayrollPeriodRules.CountWorkingDays(after, line.PeriodEnd, version, holidays);
            var periodDays = PayrollPeriodRules.CountWorkingDays(line.PeriodStart, line.PeriodEnd, version, holidays);
            if (daysAfter <= 0 || periodDays <= 0)
                continue;
            var amount = version.RoundMoney(line.GrossPay * daysAfter / periodDays);
            lines.Add(new EndOfServiceLineDraft(EosLineKind.OverpaymentRecovery,
                Invariant($"فترة مرحّلة {line.PeriodStart:yyyy-MM-dd}..{line.PeriodEnd:yyyy-MM-dd}"),
                daysAfter,
                version.RoundMoney(line.GrossPay / periodDays),
                -amount,
                Invariant($"استرداد ما دُفع بعد النفاذ: الإجمالي {line.GrossPay:0.00} × {daysAfter} يوم عمل بعد {inputs.EffectiveDate:yyyy-MM-dd} ÷ {periodDays} يوم عمل للفترة"),
                source,
                order++,
                Invariant($"salary-line:{line.LineId:D}")));
        }

        foreach (var recovery in inputs.CorrectionRecoveries.OrderBy(d => d.DueDate).ThenBy(d => d.Id))
        {
            lines.Add(new EndOfServiceLineDraft(EosLineKind.OverpaymentRecovery,
                $"استرداد تصحيح {recovery.Reference}",
                1,
                recovery.Amount,
                -recovery.Amount,
                Invariant($"استرداد تصحيح حرّ لم يأخذه تشغيل: {recovery.Amount:0.00}"),
                source,
                order++,
                Invariant($"deduction:{recovery.Id:D}")));
        }

        // 5. The advances, once: every unapplied installment, whatever its due date, in one line.
        if (inputs.AdvanceInstallments.Count > 0)
        {
            var total = inputs.AdvanceInstallments.Sum(d => d.Amount);
            var numbers = string.Join("، ", inputs.AdvanceInstallments
                .OrderBy(d => d.InstallmentNumber).ThenBy(d => d.Id)
                .Select(d => d.InstallmentNumber?.ToString(CultureInfo.InvariantCulture) ?? "-"));
            lines.Add(new EndOfServiceLineDraft(EosLineKind.AdvanceRecovery,
                Invariant($"{inputs.AdvanceInstallments.Count} قسط سلفة غير مطبق"),
                inputs.AdvanceInstallments.Count,
                inputs.AdvanceInstallments.Count == 0 ? 0 : version.RoundMoney(total / inputs.AdvanceInstallments.Count),
                -total,
                Invariant($"استرداد أقساط السلف غير المطبقة مرة واحدة (الأقساط: {numbers})؛ تُعلَّم بالتسوية فلا يأخذها تشغيل لاحق"),
                source,
                order++,
                "advance-installments"));
        }

        // 6. The tax, only when the rule says so.
        var entitlements = lines.Where(l => l.Amount > 0).Sum(l => l.Amount);
        string taxNote;
        if (rule.TaxTreatment == EosTaxTreatment.Taxable)
        {
            var brackets = version.TaxBrackets
                .OrderBy(b => b.SortOrder).ThenBy(b => b.UpperLimit)
                .Select(b => new PayrollEngine.TaxBracketEntry(b.UpperLimit, b.RatePercent / 100m))
                .ToList();
            var tax = PayrollEngine.CalculateTax(entitlements, brackets, version);
            taxNote = Invariant($"خاضعة للضريبة: {tax:0.00} على {entitlements:0.00} بشرائح النسخة");
            if (tax > 0)
                lines.Add(new EndOfServiceLineDraft(EosLineKind.Tax, Invariant($"مستحقات خاضعة {entitlements:0.00}"), 1, tax, -tax,
                    taxNote, source, order++));
        }
        else
        {
            taxNote = "معفاة من الضريبة بقاعدة النظام (مؤقت)";
        }

        // 7. The clearance's open items: information only.
        if (inputs.ClearanceOpenItems > 0)
        {
            lines.Add(new EndOfServiceLineDraft(EosLineKind.AssetLiabilityInfo,
                Invariant($"براءة الذمة {inputs.ClearanceStatus}"),
                inputs.ClearanceOpenItems,
                0,
                0,
                Invariant($"بنود براءة ذمة مفتوحة: {inputs.ClearanceOpenItems} — لا خصم تلقائي لقيمة الفقد حتى قرار تحميل بسند (D-SEP-5)"),
                source,
                order++,
                "clearance"));
        }

        var recoveries = lines.Where(l => l.Amount < 0).Sum(l => l.Amount);
        var net = entitlements + recoveries;
        return new EndOfServiceCalculationResult(
            lines,
            years,
            entitlements,
            recoveries,
            net,
            NetPayable: net > 0 ? net : 0m,
            Receivable: net < 0 ? -net : 0m,
            rule.PayeeKind,
            taxNote);
    }

    private static int FinalPay(
        EndOfServiceInputs inputs,
        PayrollConfiguration version,
        IReadOnlySet<DateOnly> holidays,
        decimal monthly,
        decimal allowances,
        string? source,
        List<EndOfServiceLineDraft> lines,
        int order)
    {
        if (inputs.UnpaidFrom > inputs.EffectiveDate)
        {
            var covered = inputs.LastPaidPeriodEnd is DateOnly end ? Invariant($"{end:yyyy-MM-dd}") : "-";
            lines.Add(new EndOfServiceLineDraft(EosLineKind.FinalPay,
                Invariant($"لا أيام غير مدفوعة حتى {inputs.EffectiveDate:yyyy-MM-dd}"),
                0, 0, 0,
                $"راتب الأيام الأخيرة صفر: غطّى تشغيل مرحّل الفترة حتى {covered}",
                source,
                order++));
            return order;
        }

        var month = new DateOnly(inputs.UnpaidFrom.Year, inputs.UnpaidFrom.Month, 1);
        while (month <= inputs.EffectiveDate)
        {
            var monthEnd = month.AddMonths(1).AddDays(-1);
            var from = Max(inputs.UnpaidFrom, month);
            var to = Min(inputs.EffectiveDate, monthEnd);
            decimal quantity;
            decimal denominator;
            string basis;
            if (version.ProrationDaysBasis == ProrationDaysBasis.Calendar30)
            {
                var divisor = version.DailyRateDivisor > 0
                    ? version.DailyRateDivisor
                    : throw new EndOfServiceCalculationException("نسخة الإطار بلا قاسم يوم للتناسب");
                var full = from == month && to == monthEnd;
                denominator = divisor;
                quantity = full ? divisor : Math.Min(divisor, to.DayNumber - from.DayNumber + 1);
                basis = Invariant($"أيام تقويمية ÷ {divisor}");
            }
            else
            {
                denominator = PayrollPeriodRules.CountWorkingDays(month, monthEnd, version, holidays);
                quantity = PayrollPeriodRules.CountWorkingDays(from, to, version, holidays);
                basis = "أيام العمل";
            }

            var amount = denominator <= 0 ? 0m : version.RoundMoney(monthly * quantity / denominator);
            lines.Add(new EndOfServiceLineDraft(EosLineKind.FinalPay,
                Invariant($"{from:yyyy-MM-dd}..{to:yyyy-MM-dd} ({basis})"),
                quantity,
                denominator <= 0 ? 0m : version.RoundMoney(monthly / denominator),
                amount,
                Invariant($"راتب الأيام الأخيرة: ({inputs.BaseSalary:0.00} أساسي + {allowances:0.00} بدلات ثابتة) × {quantity:0.##} ÷ {denominator:0.##} ({basis}) لشهر {month:yyyy-MM}"),
                source,
                order++));
            month = month.AddMonths(1);
        }

        return order;
    }

    private static int Gratuity(
        EndOfServiceInputs inputs,
        EosRule rule,
        PayrollConfiguration version,
        decimal years,
        decimal monthly,
        string? source,
        List<EndOfServiceLineDraft> lines,
        int order)
    {
        if (rule.GratuityMode == EosGratuityMode.None)
        {
            lines.Add(new EndOfServiceLineDraft(EosLineKind.Gratuity,
                Invariant($"{years:0.##} سنة خدمة"),
                years, 0, 0,
                $"لا مكافأة نهاية خدمة لنظام {rule.RegimeCode} بقاعدته: {rule.Article}",
                source,
                order++));
            return order;
        }

        var gratuityBase = rule.GratuityBase == EosGratuityBase.BasePlusFixedAllowances ? monthly : inputs.BaseSalary;
        decimal previous = 0;
        foreach (var tier in rule.Tiers)
        {
            var upTo = tier.UpToYears ?? decimal.MaxValue;
            var inTier = Math.Max(0m, Math.Min(years, upTo) - previous);
            var label = tier.UpToYears is decimal y ? Invariant($"حتى {y:0.##} سنة") : Invariant($"بعد {previous:0.##} سنة");
            lines.Add(new EndOfServiceLineDraft(EosLineKind.Gratuity,
                Invariant($"شريحة {label}"),
                inTier,
                version.RoundMoney(tier.Rate * gratuityBase),
                version.RoundMoney(inTier * tier.Rate * gratuityBase),
                Invariant($"مكافأة نهاية الخدمة: {inTier:0.##} سنة × {tier.Rate:0.##} × {gratuityBase:0.00} ({(rule.GratuityBase == EosGratuityBase.BasePlusFixedAllowances ? "الأساسي مع البدلات الثابتة" : "الراتب الأساسي")}) — {rule.Article}"),
                source,
                order++));
            if (tier.UpToYears is decimal threshold)
                previous = threshold;
            if (years <= previous)
                break;
        }

        return order;
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}
