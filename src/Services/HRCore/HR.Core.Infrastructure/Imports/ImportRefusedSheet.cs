using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;

namespace HR.Core.Infrastructure.Imports;

/// <summary>PLAN-82 (P-5): «تنزيل المرفوض» — a line for each reason, with the report's own columns.</summary>
public static class ImportRefusedSheet
{
    public static readonly IReadOnlyList<string> Headings = ["الورقة", "السطر", "الرمز أو آخر الرقم", "العمود", "السبب"];

    public static byte[] Build(IEnumerable<ImportRow> refused) => ExcelTemplateBuilder.BuildTable("المرفوض", Headings,
        refused.SelectMany(row => row.GetNotes().Where(n => !n.Warning).Select(note => (IReadOnlyList<string?>)
            [EnumDisplayExtensions.GetDisplayName(row.Part), row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), row.KeyShown, note.Column, note.Text])));
}
