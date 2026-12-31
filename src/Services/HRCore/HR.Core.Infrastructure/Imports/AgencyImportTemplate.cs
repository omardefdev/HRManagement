using HR.Core.Infrastructure.Services.Legal;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Enums;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HR.Core.Infrastructure.Imports;

/// <summary>PLAN-82 (P-4): the template of «الوحدات» and «الموظفون», with the agency's own values in the lists.</summary>
public sealed class AgencyImportTemplate(AgencyReferenceReader references, ServiceRegimeValidator regimeRules)
{
    public const string PayrollSilent = "تعذّر سؤال الرواتب عن درجات السلّم، فلم يُصدر القالب. أعد المحاولة بعد قليل.";

    private static readonly string[] Instructions =
    [
        "املأ ورقة «الوحدات» ثم ورقة «الموظفون». العمود الذي في عنوانه علامة * مطلوب.",
        "لا تغيّر أسماء الأوراق ولا عناوين الأعمدة. لا تُقرأ الأسطر الفارغة.",
        "الوحدة التي لا يُكتب لها رمز وحدة أم هي الجهة نفسها، وهي واحدة. اكتب رمز كل وحدة مرة واحدة.",
        "الوحدة الموجودة برمزها لا تُغيَّر، إلا أن الجهة تأخذ اسمها من الملف.",
        "الرقم الوطني إحدى عشرة خانة، في خلية نصية كي لا يحذف Excel الصفر من أوله.",
        "التواريخ خلايا تاريخ، أو نص بالشكل 2001-12-31 أو 31/12/2001.",
        "اختر من القوائم: يُقرأ ما قبل الشرطة الطويلة « — » وحده. يمكن كتابة رمز وحدة أضفتها في ورقة «الوحدات».",
        "«تاريخ بداية الدرجة» يوم حصل الموظف على درجته الحالية: منه تُحسب أقدميته فيها.",
        "إذا تُركت «الشريحة الوظيفية» فهي «موظف تنفيذي»، و«نوع التوظيف» «دائم». «حساب دخول»: نعم لمن يُزوَّد بحساب فوراً، والباقون لاحقاً.",
        "لا تكتب معادلات: ألصق القيم. بعد الرفع يُفحص الملف سطراً سطراً، ثم يطبّقه شخص ثانٍ.",
    ];

    public async Task<byte[]> BuildAsync(int maxRows, CancellationToken ct)
    {
        IReadOnlyList<ListValue> units = [.. (await references.UnitsAsync(ct)).Values.OrderBy(u => u.Code, StringComparer.Ordinal).Select(u => new ListValue(u.Code, u.NameAr))];
        IReadOnlyList<ListValue> jobs = [.. (await references.JobsAsync(ct)).Select(j => new ListValue(j.Key, j.Value.TitleAr))];
        IReadOnlyList<ListValue> regimes = [.. (await regimeRules.AssignableAsync(ct)).Select(r => new ListValue(r.Id, r.Name))];
        IReadOnlyList<ListValue> grades = [.. (await references.AcceptedGradesAsync(ct)).Select(g => new ListValue(g.Code, g.Name))];
        return ExcelTemplateBuilder.Build(
        [
            new TemplateSheet(UnitColumns.Sheet, new Dictionary<string, IReadOnlyList<ListValue>> { [UnitColumns.ParentCode] = units }),
            new TemplateSheet(EmployeeColumns.Sheet, new Dictionary<string, IReadOnlyList<ListValue>>
            {
                [EmployeeColumns.Gender] = Names<Gender>(),
                [EmployeeColumns.MaritalStatus] = Names<MaritalStatus>(),
                [EmployeeColumns.UnitCode] = units,
                [EmployeeColumns.JobCode] = jobs,
                [EmployeeColumns.Cadre] = Names<EmployeeCadre>(),
                [EmployeeColumns.EmploymentType] = Names<EmploymentType>(),
                [EmployeeColumns.Regime] = regimes,
                [EmployeeColumns.GradeCode] = grades,
                [EmployeeColumns.LoginAccount] = [new ListValue(null, AgencySheets.Yes), new ListValue(null, AgencySheets.No)],
            })
        ], Instructions, maxRows);
    }

    private static IReadOnlyList<ListValue> Names<T>() where T : struct, Enum => [.. EnumNames<T>.ByName.Keys.Select(n => new ListValue(null, n))];
}
