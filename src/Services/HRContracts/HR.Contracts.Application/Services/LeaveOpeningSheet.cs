using System.Globalization;
using HR.Contracts.Domain.Enums;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;
using Columns = HRManagement.Documents.Excel.AgencySheets.OpeningBalances;

namespace HR.Contracts.Application.Services;

/// <summary>
/// PLAN-82 (P-8): the opening file as an Excel sheet with the national number. The number becomes its hash here and is kept nowhere; the
/// type is read by its Arabic name. Every rule of the file stays in <see cref="LeaveOpeningBalanceImport"/>, which checks these rows as a
/// CSV's.
/// </summary>
public static class LeaveOpeningSheet
{
    public const string NoSheet = "لا يحوي الملف ورقة «الأرصدة الافتتاحية». نزّل القالب واملأه ثم ارفعه.";

    private static readonly string[] Instructions =
    [
        "املأ ورقة «الأرصدة الافتتاحية» بسطر لكل موظف ولكل نوع إجازة. العمود الذي في عنوانه علامة * مطلوب.",
        "الملف للجهة كلها ولسنة واحدة، ويُطبَّق مرة واحدة لكل سنة: ما يظهر خطؤه بعد التطبيق يُصحَّح بتعديل رصيد.",
        "ارفعه بعد إضافة الموظفين في الموارد البشرية: من ليس في الخدمة يُذكر سطره خطأً، والملف الذي فيه خطأ لا يُطبَّق.",
        "الرقم الوطني إحدى عشرة خانة، في خلية نصية كي لا يحذف Excel الصفر من أوله. لا يحفظه النظام.",
        "الاستحقاق والمستخدم بالأيام الكاملة: الاستحقاق من 0 إلى 366، والمستخدم من 0 إلى الاستحقاق.",
        "لا تكتب معادلات: ألصق القيم. بعد التشغيل التجريبي يطبّقه موظف آخر بالملف نفسه.",
    ];

    /// <summary>Whether the content is a workbook (also an old or a wrong one, whose refusal says so) and not a CSV.</summary>
    public static bool Is(byte[] content) => ExcelSheetReader.LooksLikeArchive(content) || content is [0xD0, 0xCF, 0x11, 0xE0, ..];

    public static (IReadOnlyList<LeaveOpeningRow> Rows, string? Error) Read(byte[] content, int maxRows)
    {
        var workbook = ExcelSheetReader.Read(content, AgencySheets.All, maxRows);
        if (workbook.Refusal is { } refusal)
            return ([], refusal);
        if (workbook.Sheet(Columns.Sheet) is not { } sheet)
            return ([], NoSheet);
        return sheet.Rows.Count == 0 ? ([], LeaveOpeningBalanceImport.Empty) : ([.. sheet.Rows.Select(Row)], null);
    }

    public static byte[] BuildTemplate(IEnumerable<LeaveType> types, int currentYear, int maxRows) => ExcelTemplateBuilder.Build(
    [
        new TemplateSheet(Columns.Sheet, new Dictionary<string, IReadOnlyList<ListValue>>
        {
            [Columns.LeaveType] = [.. types.Select(t => new ListValue(null, EnumDisplayExtensions.GetDisplayName(t)))],
            [Columns.Year] = [.. new[] { currentYear, currentYear - 1 }.Select(y => new ListValue(null, y.ToString(CultureInfo.InvariantCulture)))],
        })
    ], Instructions, maxRows);

    private static LeaveOpeningRow Row(SheetRow row)
    {
        var faults = row.Faults.Select(f => $"{f.Heading}: {f.Reason}").ToList();
        var number = row[Columns.NationalId];
        if (number is not null && ImportNationalId.Refusal(number) is { } refusal)
            faults.Add(refusal);
        var type = row[Columns.LeaveType];
        return new LeaveOpeningRow(
            row.Number, null, number is null ? null : ImportNationalId.Hash(number),
            Enum.GetValues<LeaveType>().Where(t => ArabicTextNormalizer.AreEquivalent(EnumDisplayExtensions.GetDisplayName(t), type)).Select(t => t.ToString()).FirstOrDefault(),
            row[Columns.Year], row[Columns.Entitlement], row[Columns.Used],
            faults.Count == 0 ? null : string.Join(" ", faults));
    }
}
