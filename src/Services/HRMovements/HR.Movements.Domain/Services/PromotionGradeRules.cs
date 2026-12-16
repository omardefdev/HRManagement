using HR.Movements.Domain.Entities;

namespace HR.Movements.Domain.Services;

/// <summary>
/// PLAN-74 (P-4): a promotion's grade comes from Payroll, never from what a user types. The request carries the two grades by their codes
/// in the salary scale; the current one is read by the server at the creation (a posted value is never read), and again at the approval
/// and the execution. «Higher» is Payroll's: a scale value above the employee's grade's in the scale in force. A promotion always changes
/// the grade: a raise inside the grade (a step) is a manual salary-change request approved by a second person (PAY-E builds the periodic
/// one).
/// </summary>
public static class PromotionGradeRules
{
    public const string Unavailable = "تعذّرت قراءة درجة الموظف من الرواتب؛ لا يُقرَّر الترفيع بلا درجة";
    public const string TargetRequired = "اختر الدرجة المستهدفة من الدرجات الأعلى";
    public const string SameGrade = "الترفيع ينقل إلى درجة أعلى؛ زيادة ضمن الدرجة نفسها تُطلب بطلب تغيير راتب يدوي يعتمده شخص ثانٍ";
    public const string NotHigher = "الدرجة المستهدفة ليست أعلى من درجة الموظف في سلّم الرواتب النافذ";
    public const string Changed = "تغيّرت درجة الموظف منذ تقديم الطلب";
    public const string Legacy = "طلب سابق لا يحمل درجة من الرواتب؛ يُلغى ويُسجَّل من جديد";

    /// <summary>
    /// The target grade chosen at the creation, against Payroll's answer: the employee's own grade is refused (a step is not a promotion),
    /// and a grade Payroll does not list as higher is refused. Null: the target is one of <paramref name="higherCodes"/>.
    /// </summary>
    public static string? ValidateTarget(string currentCode, IReadOnlyCollection<string> higherCodes, string? targetCode)
    {
        ArgumentNullException.ThrowIfNull(higherCodes);
        if (string.IsNullOrWhiteSpace(targetCode))
            return TargetRequired;
        var target = targetCode.Trim();
        if (string.Equals(target, currentCode, StringComparison.OrdinalIgnoreCase))
            return SameGrade;
        return higherCodes.Any(c => string.Equals(c, target, StringComparison.OrdinalIgnoreCase)) ? null : NotHigher;
    }

    /// <summary>The request's grade at a decision: a request without codes is an old row; a grade that moved since refuses.</summary>
    public static string? ValidateAtDecision(PromotionRequest request, string? currentCode)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.CarriesGrades)
            return Legacy;
        return string.Equals(request.FromGradeCode, currentCode, StringComparison.OrdinalIgnoreCase) ? null : Changed;
    }
}
