using HR.Movements.Domain.Entities;
using HRManagement.SharedKernel.Legal;

namespace HR.Movements.Domain.Services;

/// <summary>
/// PLAN-74 (P-5): one check's outcome — the rule's name, whether it passed, the measure found and the measure required, the source (the
/// regime's entry in the legal pack), the refusal's text when it failed, and a notice the approver must see (D-74-1's fallback).
/// </summary>
public sealed record PromotionCheckOutcome(
    string Rule, bool Passed, string Found, string Required, string Source, string? Refusal = null, string? Notice = null)
{
    public static PromotionCheckOutcome Pass(string rule, string found, string required, string source, string? notice = null) =>
        new(rule, true, found, required, source, null, notice);

    public static PromotionCheckOutcome Fail(string rule, string found, string required, string source, string refusal, string? notice = null) =>
        new(rule, false, found, required, source, refusal, notice);
}

/// <summary>PLAN-74 (P-5): the day the employee entered his grade (Payroll) and whether a decision applied it.</summary>
public sealed record PromotionGradeFact(DateOnly EnteredOn, bool Reliable);

/// <summary>PLAN-74 (P-5, P-6): HR.Core's answer — a free funded position in the target grade (or the one held for this request).</summary>
public sealed record PromotionVacancyFact(bool Available, string? PositionCode);

/// <summary>PLAN-76 (P-9): a disciplinary sanction in force on the promotion's date, as HR.Core holds it (its name, day and block's last day).</summary>
public sealed record PromotionSanctionFact(string SanctionName, DateOnly EffectFrom, DateOnly? PromotionBlockedUntil);

/// <summary>
/// PLAN-74 (P-5): the facts a check may ask, each of its owner (Payroll, HR.Core), asked only when a check needs it. Null: the owner
/// could not be read — a failed check with its own text, never a pass.
/// </summary>
public interface IPromotionFacts
{
    Task<PromotionGradeFact?> GradeAsync(CancellationToken ct);

    Task<DateOnly?> ServiceStartAsync(CancellationToken ct);

    Task<PromotionVacancyFact?> VacancyAsync(CancellationToken ct);

    /// <summary>PLAN-76 (P-9): the sanctions in force on the promotion's date; null when HR.Core could not be read.</summary>
    Task<IReadOnlyList<PromotionSanctionFact>?> SanctionsAsync(CancellationToken ct);
}

/// <summary>PLAN-74 (P-5): what a check is given — the request, its regime's rule from the pack (null: none), and the facts.</summary>
public sealed record PromotionEligibilityContext(PromotionRequest Request, ServiceRegimePromotionRules.PromotionRule? Rule, IPromotionFacts Facts);

/// <summary>
/// PLAN-74 (P-5): one eligibility check of a promotion, with one named outcome. The service runs every registered check; PLAN-76 registers
/// its check of sanctions here and nothing else changes for it.
/// </summary>
public interface IPromotionEligibilityCheck
{
    Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct);
}

/// <summary>PLAN-74 (P-5): every outcome, and the failed ones' texts (all of them, never the first alone).</summary>
public sealed record PromotionEligibilityResult(IReadOnlyList<PromotionCheckOutcome> Outcomes)
{
    public IReadOnlyList<PromotionCheckOutcome> Failed => Outcomes.Where(o => !o.Passed).ToList();

    public bool Passed => Outcomes.All(o => o.Passed);

    public IReadOnlyList<string> Reasons => Failed.Select(o => o.Refusal ?? o.Rule).ToList();

    public IReadOnlyList<string> Notices => Outcomes.Where(o => o.Notice is not null).Select(o => $"{o.Rule}: {o.Notice}").ToList();
}

/// <summary>PLAN-74 (D-74-3): the promotion's switches (<c>Promotion</c>).</summary>
public sealed class PromotionOptions
{
    public const string SectionName = "Promotion";

    /// <summary>The yearly evaluation as a condition: off until the evaluation cycle exists (TBH-F). On, it fails by name.</summary>
    public bool RequireEvaluation { get; set; }
}

/// <summary>
/// PLAN-74 (P-5): runs every registered check and returns all their outcomes. A regime without promotion rules refuses on its own (no
/// rule can be measured against nothing).
/// </summary>
public sealed class PromotionEligibilityService(IEnumerable<IPromotionEligibilityCheck> checks)
{
    private readonly IReadOnlyList<IPromotionEligibilityCheck> _checks = checks.ToList();

    public async Task<PromotionEligibilityResult> EvaluateAsync(PromotionEligibilityContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Rule is null)
        {
            return new PromotionEligibilityResult(
            [
                PromotionCheckOutcome.Fail(PromotionEligibilityRules.RegimeRule, context.Request.SourceLegalRegimeId ?? "—",
                    PromotionEligibilityRules.RegimeRuleRequired, PromotionEligibilityRules.Pack, ServiceRegimePromotionRules.RegimeRulesNotFoundMessage),
            ]);
        }

        var outcomes = new List<PromotionCheckOutcome>(_checks.Count);
        foreach (var check in _checks)
            outcomes.Add(await check.CheckAsync(context, ct));
        return new PromotionEligibilityResult(outcomes);
    }
}

/// <summary>PLAN-74 (P-5): the measures and the texts of the checks.</summary>
public static class PromotionEligibilityRules
{
    public const string Pack = "docs/syr/service-regimes.json";
    public const string RegimeRule = "قواعد الترفيع لنظام الخدمة";
    public const string RegimeRuleRequired = "قواعد ترفيع مهيأة لنظام الخدمة";

    public const string TenureRule = "مدة الإشغال في الدرجة";
    public const string TenureUnreadable = "تعذّر حساب مدة الإشغال في الدرجة من نظام الرواتب أو الملاك؛ لا يُقرَّر الترفيع";
    public const string FromHireDate = "محسوب من تاريخ التعيين";

    public const string VacancyRule = "منصب ممول شاغر في الدرجة المستهدفة";
    public const string NoVacancy = "لا منصب ممولاً شاغراً في الدرجة المستهدفة ضمن وحدة الموظف أو ما فوقها";
    public const string VacancyUnreadable = "تعذّر التحقق من المناصب الشاغرة في الملاك؛ لا يُقرَّر الترفيع";

    public const string SanctionRule = "العقوبات التأديبية النافذة";
    public const string SanctionRequired = "لا عقوبة نافذة تحجب الترفيع في تاريخه";
    public const string SanctionUnreadable = "تعذّر التحقق من العقوبات التأديبية النافذة لدى الموارد البشرية؛ لا يُقرَّر الترفيع";
    public const string SanctionSource = "سلّم العقوبات المنشور — PLAN-76";

    public static string SanctionRefusal(string name, DateOnly issued, DateOnly until) =>
        $"محجوب عن الترفيع بعقوبة «{name}» الصادرة في {issued:yyyy-MM-dd} حتى {until:yyyy-MM-dd}";

    public const string EvaluationRule = "التقييم السنوي";
    public const string EvaluationNotLinked = "شرط التقييم مفعَّل ولا مصدر تقييم مربوط بعد";

    public static string Source(string regime, string field) => $"نظام الخدمة {regime} — {Pack}: promotion_rules.{field}";

    /// <summary>
    /// Whole months from <paramref name="from"/> to <paramref name="to"/>: a month counts when the same day of the next month is reached
    /// (a month-end day reaches a shorter month's last day: 29 February counts on 28 February of a later year). Exactly the required
    /// months to the day count them all; a day less counts one fewer.
    /// </summary>
    public static int WholeMonths(DateOnly from, DateOnly to)
    {
        if (to < from)
            return 0;
        var months = ((to.Year - from.Year) * 12) + to.Month - from.Month;
        if (from.AddMonths(months) > to)
            months--;
        return Math.Max(0, months);
    }
}

/// <summary>
/// PLAN-74 (P-5, D-MOV-3, D-74-1): the time in the grade — whole months from the day the employee entered his grade to the promotion's
/// effective date, against the regime's <c>min_tenure_months</c>. A day not applied by a decision (seeded, imported) is replaced by the
/// service's start date from HR.Core, and the outcome says so for the approver.
/// </summary>
public sealed class TenureInGradeCheck : IPromotionEligibilityCheck
{
    public async Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rule = context.Rule!;
        var source = PromotionEligibilityRules.Source(rule.Regime, "min_tenure_months");
        var required = $"{rule.MinTenureMonths} شهراً";
        var grade = await context.Facts.GradeAsync(ct);
        if (grade is null)
            return PromotionCheckOutcome.Fail(PromotionEligibilityRules.TenureRule, "—", required, source, PromotionEligibilityRules.TenureUnreadable);

        var from = grade.EnteredOn;
        string? notice = null;
        if (!grade.Reliable)
        {
            if (await context.Facts.ServiceStartAsync(ct) is not DateOnly start)
                return PromotionCheckOutcome.Fail(PromotionEligibilityRules.TenureRule, "—", required, source, PromotionEligibilityRules.TenureUnreadable);
            from = start;
            notice = PromotionEligibilityRules.FromHireDate;
        }

        var months = PromotionEligibilityRules.WholeMonths(from, context.Request.EffectiveDate);
        var found = $"{months} شهراً منذ {from:yyyy-MM-dd} حتى {context.Request.EffectiveDate:yyyy-MM-dd}";
        return months >= rule.MinTenureMonths
            ? PromotionCheckOutcome.Pass(PromotionEligibilityRules.TenureRule, found, required, source, notice)
            : PromotionCheckOutcome.Fail(PromotionEligibilityRules.TenureRule, found, required, source,
                $"مدة الإشغال في الدرجة {months} شهراً، وأقل من {rule.MinTenureMonths} شهراً التي يطلبها نظام الخدمة {rule.Regime}", notice);
    }
}

/// <summary>
/// PLAN-74 (P-5, P-6, D-74-2): a free funded position in the target grade, in the employee's unit or above it, when the regime asks for
/// one (<c>requires_vacancy</c>). Not asked: no position is asked or held.
/// </summary>
public sealed class VacancyCheck : IPromotionEligibilityCheck
{
    public async Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rule = context.Rule!;
        var source = PromotionEligibilityRules.Source(rule.Regime, "requires_vacancy");
        if (!rule.RequiresVacancy)
            return PromotionCheckOutcome.Pass(PromotionEligibilityRules.VacancyRule, "لا يطلب النظام منصباً شاغراً", "غير مطلوب", source);

        var required = $"منصب ممول شاغر في الدرجة {context.Request.ToGradeCode} ضمن وحدة الموظف أو ما فوقها";
        var vacancy = await context.Facts.VacancyAsync(ct);
        if (vacancy is null)
            return PromotionCheckOutcome.Fail(PromotionEligibilityRules.VacancyRule, "—", required, source, PromotionEligibilityRules.VacancyUnreadable);
        return vacancy.Available
            ? PromotionCheckOutcome.Pass(PromotionEligibilityRules.VacancyRule, $"المنصب {vacancy.PositionCode}", required, source)
            : PromotionCheckOutcome.Fail(PromotionEligibilityRules.VacancyRule, "لا منصب شاغر", required, source, PromotionEligibilityRules.NoVacancy);
    }
}

/// <summary>
/// PLAN-76 (P-9, G-ER-04): a disciplinary block in force refuses the promotion. HR.Core answers the sanctions in force on the promotion's
/// effective date (not ended by an appeal, not erased); one whose promotion block covers that date refuses it, naming the sanction, its day and
/// the block's last day. HR.Core that does not answer is a failed check, as PLAN-72's check refuses — never a pass.
/// </summary>
public sealed class ActiveSanctionCheck : IPromotionEligibilityCheck
{
    public async Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sanctions = await context.Facts.SanctionsAsync(ct);
        if (sanctions is null)
            return PromotionCheckOutcome.Fail(PromotionEligibilityRules.SanctionRule, "—", PromotionEligibilityRules.SanctionRequired,
                PromotionEligibilityRules.SanctionSource, PromotionEligibilityRules.SanctionUnreadable);

        var date = context.Request.EffectiveDate;
        var blocking = sanctions
            .Where(s => s.EffectFrom <= date && s.PromotionBlockedUntil is DateOnly until && until >= date)
            .OrderByDescending(s => s.PromotionBlockedUntil)
            .FirstOrDefault();
        if (blocking is null)
            return PromotionCheckOutcome.Pass(PromotionEligibilityRules.SanctionRule,
                sanctions.Count == 0 ? "لا عقوبات نافذة" : $"{sanctions.Count} عقوبة نافذة لا تحجب الترفيع",
                PromotionEligibilityRules.SanctionRequired, PromotionEligibilityRules.SanctionSource);

        var refusal = PromotionEligibilityRules.SanctionRefusal(blocking.SanctionName, blocking.EffectFrom, blocking.PromotionBlockedUntil!.Value);
        return PromotionCheckOutcome.Fail(PromotionEligibilityRules.SanctionRule, refusal, PromotionEligibilityRules.SanctionRequired,
            PromotionEligibilityRules.SanctionSource, refusal);
    }
}

/// <summary>
/// PLAN-74 (D-74-3): the yearly evaluation. Off by default (<c>Promotion:RequireEvaluation=false</c>) until the evaluation cycle exists
/// (TBH-F); switched on, it fails by name — it never passes unseen.
/// </summary>
public sealed class EvaluationCheck(PromotionOptions options) : IPromotionEligibilityCheck
{
    public Task<PromotionCheckOutcome> CheckAsync(PromotionEligibilityContext context, CancellationToken ct)
    {
        const string source = "D-74-3 — Promotion:RequireEvaluation";
        return Task.FromResult(options.RequireEvaluation
            ? PromotionCheckOutcome.Fail(PromotionEligibilityRules.EvaluationRule, "لا مصدر تقييم", "تقييم سنوي معتمد", source,
                PromotionEligibilityRules.EvaluationNotLinked)
            : PromotionCheckOutcome.Pass(PromotionEligibilityRules.EvaluationRule, "غير مفعَّل", "غير مطلوب حتى ربط دورة التقييم", source));
    }
}
