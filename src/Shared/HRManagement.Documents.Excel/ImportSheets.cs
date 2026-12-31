using System.Globalization;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;

namespace HRManagement.Documents.Excel;

/// <summary>PLAN-82 (P-5): between a sheet as it was read and the rows of a batch.</summary>
public static class ImportSheets
{
    /// <summary>What a batch keeps of a row until it ends: all of it, or the columns one part of the row is about.</summary>
    public static ImportRowContent ToContent(this SheetRow row, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(row);
        bool Kept(string key) => columns.Length == 0 || columns.Contains(key);
        return new ImportRowContent(
            row.Values.Where(v => Kept(v.Key)).ToDictionary(v => v.Key, v => v.Value),
            [.. row.Faults.Where(f => Kept(f.Key)).Select(f => new ImportRowNote(f.Heading, f.Reason))]);
    }
}

/// <summary>PLAN-82 (P-5): «تنزيل المرفوض» — a line for each reason, with the report's own columns.</summary>
public static class ImportRefusedSheet
{
    public static readonly IReadOnlyList<string> Headings = ["الورقة", "السطر", "الرمز أو آخر الرقم", "العمود", "السبب"];

    public static byte[] Build(IEnumerable<ImportRow> refused) => ExcelTemplateBuilder.BuildTable("المرفوض", Headings,
        refused.SelectMany(row => row.GetNotes().Where(n => !n.Warning).Select(note => (IReadOnlyList<string?>)
            [EnumDisplayExtensions.GetDisplayName(row.Part), row.Number.ToString(CultureInfo.InvariantCulture), row.KeyShown, note.Column, note.Text])));
}
