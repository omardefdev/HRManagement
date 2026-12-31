using HRManagement.Documents.Excel;
using Microsoft.Extensions.Options;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Features.Movements;
using Payroll.Application.Services;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Imports;

/// <summary>PLAN-82 (P-4, P-7): the templates of Payroll's two sheets, with the scale's grades and the banks of the settings in the lists.</summary>
public sealed class PayImportTemplate(MovementPayPlanner scales, IPayrollCalendar calendar, IOptions<PayrollBankOptions> banks)
{
    private static readonly string[] PayInstructions =
    [
        "املأ ورقة «الرواتب والحسابات» بسطر لكل موظف أُضيف في الموارد البشرية. العمود الذي في عنوانه علامة * مطلوب.",
        "الرقم الوطني إحدى عشرة خانة، في خلية نصية كي لا يحذف Excel الصفر من أوله. كذلك رقم الحساب المصرفي.",
        "«رمز الدرجة» هو درجة الموظف في سجله الوظيفي: منها يُعرف السطر الذي انزلق. والراتب الأساسي ضمن حدود الدرجة المكتوبة في القائمة.",
        "يبدأ الراتب من تاريخ بداية الدرجة في سجل الموظف. من له ملف أجر نافذ لا يغيّره الملف.",
        "الحساب المصرفي غير مطلوب. إن كُتب فيُسجَّل بانتظار التحقق، ولا يُصرف إليه قبل أن يتحقق منه شخص ثانٍ بكتاب المصرف.",
        "رقم الحساب IBAN، أو رقم محلي مع مصرف من القائمة. اكتب اسم المصرف مع رقم IBAN إن لم يكن في القائمة.",
        "لا تكتب معادلات: ألصق القيم. بعد الرفع يُفحص الملف سطراً سطراً، ثم يطبّقه شخص ثانٍ.",
    ];

    private static readonly string[] BankInstructions =
    [
        "املأ ورقة «تأكيد المصرف» من كتاب المصرف: سطر لكل حساب. العمود الذي في عنوانه علامة * مطلوب.",
        "رقم الحساب كاملاً، في خلية نصية. به وحده يُعرف الحساب.",
        "إذا كُتب اسم صاحب الحساب فيُقارن بالاسم المسجَّل، ولا يُتحقق من حساب اختلف اسم صاحبه.",
        "«مؤكَّد»: نعم لما أكّده المصرف، ولا لما نفاه؛ يبقى المنفيّ بانتظار التحقق حتى يُرفض في صفحته.",
        "مرجع كتاب المصرف يُكتب عند الرفع مرة واحدة، ويُحفظ مع كل حساب يُتحقق منه.",
    ];

    public async Task<byte[]> BuildPayAsync(int maxRows, CancellationToken ct) => ExcelTemplateBuilder.Build(
    [
        new TemplateSheet(AgencySheets.Pay.Sheet, new Dictionary<string, IReadOnlyList<ListValue>>
        {
            [AgencySheets.Pay.GradeCode] = [.. (await scales.GradesInForceAsync(calendar.Today, ct)).Select(g => new ListValue(g.GradeCode, NameWithBounds(g)))],
            [AgencySheets.Pay.Bank] = [.. banks.Value.Banks.Select(b => new ListValue(b.Code.Trim(), b.NameAr.Trim()))],
        })
    ], PayInstructions, maxRows);

    /// <summary>The grade as the list shows it: who fills the sheet sees the limits of the salary he may write.</summary>
    public static string NameWithBounds(PayGrade grade) => (grade.MinSalary > 0, grade.MaxSalary > 0) switch
    {
        (true, true) => FormattableString.Invariant($"{grade.GradeNameAr} (من {grade.MinSalary:0.##} إلى {grade.MaxSalary:0.##})"),
        (true, false) => FormattableString.Invariant($"{grade.GradeNameAr} (من {grade.MinSalary:0.##})"),
        (false, true) => FormattableString.Invariant($"{grade.GradeNameAr} (إلى {grade.MaxSalary:0.##})"),
        _ => grade.GradeNameAr
    };

    public static byte[] BuildBankConfirmation(int maxRows) => ExcelTemplateBuilder.Build(
    [
        new TemplateSheet(AgencySheets.BankConfirmation.Sheet, new Dictionary<string, IReadOnlyList<ListValue>>
        {
            [AgencySheets.BankConfirmation.Confirmed] = [new ListValue(null, AgencySheets.Yes), new ListValue(null, AgencySheets.No)],
        })
    ], BankInstructions, maxRows);
}
