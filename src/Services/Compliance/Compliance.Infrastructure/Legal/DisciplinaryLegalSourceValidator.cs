using System.Globalization;
using Compliance.Domain.Entities;
using Compliance.Domain.Services;
using HRManagement.ServiceDefaults.LegalControl;

namespace Compliance.Infrastructure.Legal;

/// <summary>
/// PLAN-76 (P-5, D-76-1): the certification gate at publishing. Every type's source exists and is active in the legislation register and its
/// article is given. A type with an effect needs more: its source's certified text hash is a real hash (not empty, not a <c>PLACEHOLDER…</c>
/// value), or the type cites an STR-002 exception that is active and not expired today — read from the shared legal-control catalog as
/// Payroll's <c>PayrollLegalControlGuard.IsExceptionActive</c> reads it — and that is about discipline: one of its linked requirements is a
/// control of the <see cref="DisciplineDomain"/> domain. An exception signed for another matter (a payroll or civil-service control) grounds
/// no sanction. It changes no hash and adds no exception.
/// </summary>
public sealed class DisciplinaryLegalSourceValidator(ILegislationRegister register, ILegalControlCatalogProvider controls)
{
    public const string GateMessage = "لا يُنشر نوع ذو أثر قبل توثيق مرجعه القانوني أو استثناء نافذ";
    public const string UnknownSourceMessage = "المرجع القانوني غير موجود أو غير نافذ في سجل التشريعات";
    public const string ArticleMessage = "رقم المادة القانونية مطلوب";

    /// <summary>The STR-002 domain an exception's linked control must have to ground a sanction's effect.</summary>
    public const string DisciplineDomain = "discipline";

    /// <summary>Null when <paramref name="type"/> may be published today; else the refusal, naming the type.</summary>
    public string? CheckForPublish(DisciplinarySanctionType type, DateOnly today)
    {
        var source = register.Find(type.LegalSourceId);
        if (source is null || !string.Equals(source.Status, "active", StringComparison.OrdinalIgnoreCase))
            return $"{UnknownSourceMessage}: «{type.NameAr}»";
        if (string.IsNullOrWhiteSpace(type.Article))
            return $"{ArticleMessage}: «{type.NameAr}»";
        if (!SanctionCatalogRules.HasEffect(type))
            return null;
        return IsCertified(source.CertifiedTextHash) || IsExceptionActive(type.Str002ExceptionId, today)
            ? null
            : $"{GateMessage}: «{type.NameAr}»";
    }

    /// <summary>
    /// A decision takes an effect from a type only while its ground stands: a certified source, or an exception still active today (P-6).
    /// A lab type is a seeded one: its ground is its profile, judged by the caller.
    /// </summary>
    public bool EffectStands(DisciplinarySanctionType type, DateOnly today) =>
        !SanctionCatalogRules.HasEffect(type)
        || IsCertified(register.Find(type.LegalSourceId)?.CertifiedTextHash)
        || IsExceptionActive(type.Str002ExceptionId, today);

    public static bool IsCertified(string? hash) =>
        !string.IsNullOrWhiteSpace(hash) && !hash.Trim().StartsWith("PLACEHOLDER", StringComparison.OrdinalIgnoreCase);

    public bool IsExceptionActive(string? exceptionId, DateOnly asOf)
    {
        if (string.IsNullOrWhiteSpace(exceptionId))
            return false;
        var exception = controls.GetException(exceptionId.Trim());
        if (exception is null || !string.Equals(exception.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return false;
        var aboutDiscipline = exception.LinkedRequirementIds
            .Select(id => controls.GetControl(id))
            .Any(control => control is not null && string.Equals(control.Domain, DisciplineDomain, StringComparison.OrdinalIgnoreCase));
        if (!aboutDiscipline)
            return false;
        return DateOnly.TryParseExact(exception.ExpiresOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastDay)
               && asOf <= lastDay;
    }
}
