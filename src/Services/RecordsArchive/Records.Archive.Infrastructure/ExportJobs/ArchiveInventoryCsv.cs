using System.Globalization;
using System.IO.Compression;
using System.Text;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Localization;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Infrastructure.ExportJobs;

/// <summary>PLAN-81 (P-14): a line of the archive's inventory, in the words of the item list.</summary>
public static class ArchiveInventoryCsv
{
    public const string Header = "المرجع,العنوان,التصنيف,الموظف,الوحدة,المصدر,النوع,الحالة,تاريخ الأرشفة,مدة الحفظ بالسنوات";

    /// <summary>What stands for an employee HR.Core does not know; his id is not printed.</summary>
    public const string UnknownEmployeeAr = "غير معروف في الموارد البشرية";

    public static string Line(ArchiveItemRow row, string? employeeName, string? unitName)
    {
        ArgumentNullException.ThrowIfNull(row);
        return string.Join(',',
            Cell(row.ReferenceNumber),
            Cell(row.Title),
            Cell(row.ClassNameAr),
            Cell(row.EmployeeId is null ? null : employeeName ?? UnknownEmployeeAr),
            Cell(unitName),
            Cell(row.SourceType is null ? "يدوي" : ArchiveSourceTypes.NameOf(row.SourceType)),
            Cell(EnumDisplayExtensions.GetDisplayName(row.Format)),
            Cell(EnumDisplayExtensions.GetDisplayName(row.State)),
            HrLocalTime.ToLocal(row.CreatedAt, HrLocalTime.Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            row.RetentionPeriodYears?.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A cell a spreadsheet shows and does not run: a first character that starts a formula gets an apostrophe before it. Quoted when it holds a
    /// quote, a line's end, or what a spreadsheet of any locale may split a line by.
    /// </summary>
    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n')
            value = "'" + value;
        return value.AsSpan().IndexOfAny(",;\"\t\r\n") >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
    }
}

/// <summary>The inventory's file: one CSV, or — when it is given a number of rows a file may hold — one ZIP of consecutive CSVs, each with the heading.</summary>
public sealed class ArchiveInventoryWriter : IAsyncDisposable
{
    private readonly Stream _output;
    private readonly ZipArchive? _zip;
    private readonly int _rowsPerFile;
    private StreamWriter? _file;
    private int _number;
    private int _rows;

    private ArchiveInventoryWriter(Stream output, int? rowsPerFile)
    {
        _output = output;
        _rowsPerFile = rowsPerFile ?? int.MaxValue;
        _zip = rowsPerFile is null ? null : new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
    }

    public static async Task<ArchiveInventoryWriter> OpenAsync(Stream output, int? rowsPerFile)
    {
        var writer = new ArchiveInventoryWriter(output, rowsPerFile);
        await writer.NextFileAsync();
        return writer;
    }

    public async Task WriteAsync(string line)
    {
        if (_rows == _rowsPerFile)
            await NextFileAsync();
        await _file!.WriteLineAsync(line);
        _rows++;
    }

    public async ValueTask DisposeAsync()
    {
        if (_file is not null)
            await _file.DisposeAsync();
        _file = null;
        if (_zip is not null)
            await _zip.DisposeAsync();
    }

    private async Task NextFileAsync()
    {
        if (_file is not null)
            await _file.DisposeAsync();
        _rows = 0;
        _number++;
        var stream = _zip?.CreateEntry($"archive-inventory-{_number.ToString("D3", CultureInfo.InvariantCulture)}.csv", CompressionLevel.Fastest).Open() ?? _output;
        // UTF-8 with its mark, or a spreadsheet reads the Arabic as something else.
        _file = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), 64 * 1024, leaveOpen: _zip is null) { NewLine = "\r\n" };
        await _file.WriteLineAsync(ArchiveInventoryCsv.Header);
    }
}
