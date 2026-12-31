using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using ClosedXML.Excel;

namespace HRManagement.Documents.Excel;

/// <summary>What is wrong with one cell of a row: the column's heading and one Arabic sentence. The cell's own value is never repeated.</summary>
public sealed record CellFault(string Key, string Heading, string Reason);

/// <summary>
/// A row as it was read. <see cref="Number"/> is the one Excel shows. <see cref="Values"/> holds every column that has a readable value, by the
/// column's key: a text with Latin digits and single spaces, a date as <c>yyyy-MM-dd</c>, an amount with a point.
/// </summary>
public sealed record SheetRow(int Number, IReadOnlyDictionary<string, string> Values, IReadOnlyList<CellFault> Faults)
{
    public string? this[string key] => Values.TryGetValue(key, out var value) ? value : null;
}

public sealed record ReadSheet(SheetDefinition Definition, IReadOnlyList<SheetRow> Rows);

/// <summary><see cref="Refusal"/>: the whole file is refused, with one sentence. <see cref="Notes"/>: what was seen and not read.</summary>
public sealed record ExcelReadResult(string? Refusal, IReadOnlyList<ReadSheet> Sheets, IReadOnlyList<string> Notes)
{
    public ReadSheet? Sheet(SheetDefinition definition) => Sheets.FirstOrDefault(s => s.Definition.Name == definition.Name);

    internal static ExcelReadResult Refused(string reason) => new(reason, [], []);
}

/// <summary>
/// PLAN-82 (P-4): reads the sheets a service knows from an <c>.xlsx</c>. The limits are looked at before a cell is read: the archive's
/// directory gives the parts and the unpacked size, and the rows are counted from the sheets' own text.
/// </summary>
public static class ExcelSheetReader
{
    public const int DefaultMaxRows = 5000;
    public const long MaxBytes = 5 * 1024 * 1024;
    internal const int MaxParts = 200;
    internal const long MaxUnpackedBytes = 150L * 1024 * 1024;
    internal const int MaxCellsPerSheet = 500_000;

    public const string CannotOpen = "تعذّر فتح الملف. احفظه من جديد بصيغة Excel (‎.xlsx) ثم ارفعه.";
    public const string NotXlsx = "الملف ليس بصيغة Excel (‎.xlsx). نزّل القالب واملأه ثم ارفعه.";
    public const string HasMacros = "الملف يحوي وحدات ماكرو (‎.xlsm). احفظه بصيغة ‎.xlsx ثم ارفعه.";
    public const string TooLarge = "حجم الملف أكبر من 5 ميغابايت.";
    public const string UnpacksTooLarge = "محتوى الملف أكبر من الحد المسموح بعد فكّ ضغطه.";

    public const string FormulaReason = "الخلية معادلة: ألصق قيمتها.";
    public const string MissingReason = "القيمة مطلوبة.";
    public const string DateReason = "التاريخ غير مقروء: اكتبه بالشكل 2001-12-31 أو 31/12/2001.";
    public const string NumberReason = "القيمة ليست رقماً.";
    public const string ErrorReason = "في الخلية خطأ من Excel.";
    public const string LongNumberReason = "الرقم أطول مما يحفظه Excel في خلية رقمية: اجعل الخلية نصاً ثم اكتبه من جديد.";

    private const string XlsxMainPart = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private static readonly string[] DateForms = ["yyyy-MM-dd", "dd/MM/yyyy"];

    /// <summary>Whether the content is a zip archive, which tells an Excel file from a text one, whatever its name says.</summary>
    public static bool LooksLikeArchive(ReadOnlySpan<byte> content) =>
        content.Length > 4 && content[0] == 'P' && content[1] == 'K' && content[2] == 3 && content[3] == 4;

    public static ExcelReadResult Read(byte[] content, IReadOnlyList<SheetDefinition> known, int maxRows = DefaultMaxRows)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.LongLength > MaxBytes)
            return ExcelReadResult.Refused(TooLarge);
        if (!LooksLikeArchive(content))
            return ExcelReadResult.Refused(NotXlsx);

        try
        {
            if (LimitsRefusal(content, maxRows) is { } refusal)
                return ExcelReadResult.Refused(refusal);

            using var stream = new MemoryStream(content, writable: false);
            using var workbook = new XLWorkbook(stream);
            return ReadWorkbook(workbook, known);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // What a broken file makes the parser throw is not repeated: its text can hold the file's own.
            return ExcelReadResult.Refused(CannotOpen);
        }
    }

    private static string? LimitsRefusal(byte[] content, int maxRows)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        if (archive.Entries.Count > MaxParts || archive.Entries.Sum(e => e.Length) > MaxUnpackedBytes)
            return UnpacksTooLarge;

        if (archive.Entries.Any(e => e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
            return HasMacros;
        var types = archive.GetEntry("[Content_Types].xml");
        if (types is null || types.Length > 1024 * 1024)
            return NotXlsx;
        using (var reader = new StreamReader(types.Open(), Encoding.UTF8))
        {
            var text = reader.ReadToEnd();
            if (text.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
                return HasMacros;
            if (!text.Contains(XlsxMainPart, StringComparison.OrdinalIgnoreCase))
                return NotXlsx;
        }

        foreach (var part in archive.Entries.Where(e =>
                     e.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase)
                     && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var (rows, cells) = Count(part);
            if (rows > maxRows + 1)
                return $"في الملف ورقة فيها أكثر من {maxRows.ToString(CultureInfo.InvariantCulture)} صف. قسّمها على أكثر من ملف.";
            if (cells > MaxCellsPerSheet)
                return UnpacksTooLarge;
        }

        return null;
    }

    /// <summary>The rows that hold a value, and all the cells, of one sheet's part.</summary>
    private static (int Rows, int Cells) Count(ZipArchiveEntry part)
    {
        using var stream = part.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var rows = 0;
        var cells = 0;
        var counted = true;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element)
                continue;
            switch (xml.LocalName)
            {
                case "row":
                    counted = false;
                    break;
                case "c":
                    cells++;
                    break;
                case "v" or "f" or "is" when !counted:
                    counted = true;
                    rows++;
                    break;
            }
        }

        return (rows, cells);
    }

    private static ExcelReadResult ReadWorkbook(XLWorkbook workbook, IReadOnlyList<SheetDefinition> known)
    {
        var sheets = new List<ReadSheet>();
        var notes = new List<string>();
        foreach (var worksheet in workbook.Worksheets)
        {
            var name = Clean(worksheet.Name);
            var definition = known.FirstOrDefault(d => d.Name == name);
            if (definition is null)
            {
                if (AgencySheets.All.FirstOrDefault(d => d.Name == name) is { } other)
                    notes.Add($"الورقة «{other.Name}» لا تُقرأ هنا: تُرفع من {other.UploadedAt}.");
                continue;
            }

            var (columns, refusal) = ReadHeadings(worksheet, definition, notes);
            if (refusal is not null)
                return ExcelReadResult.Refused(refusal);
            sheets.Add(new ReadSheet(definition, ReadRows(worksheet, columns)));
        }

        if (sheets.Count == 0)
        {
            var names = string.Join(" أو ", known.Select(d => $"«{d.Name}»"));
            return ExcelReadResult.Refused(string.Join(" ", notes.Prepend($"ليس في الملف ورقة باسم {names}.")));
        }

        return new ExcelReadResult(null, sheets, notes);
    }

    private static (IReadOnlyList<(int Index, SheetColumn Column)> Columns, string? Refusal) ReadHeadings(
        IXLWorksheet worksheet, SheetDefinition definition, List<string> notes)
    {
        var found = new List<(int Index, SheetColumn Column)>();
        var unknown = new List<string>();
        foreach (var cell in worksheet.Row(1).CellsUsed(XLCellsUsedOptions.Contents))
        {
            var heading = Clean(cell.HasFormula ? string.Empty : TextOf(cell.Value)).TrimEnd('*').TrimEnd();
            if (heading.Length == 0)
                continue;
            var column = definition.Columns.FirstOrDefault(c => c.Heading == heading);
            if (column is null)
                unknown.Add(heading.Length > 60 ? heading[..60] + "…" : heading);
            else if (found.Any(f => f.Column.Key == column.Key))
                return (found, $"في الورقة «{definition.Name}» عمودان بالعنوان «{column.Heading}». أبقِ واحداً.");
            else
                found.Add((cell.Address.ColumnNumber, column));
        }

        var missing = definition.Columns.Where(c => c.Mandatory && found.All(f => f.Column.Key != c.Key)).Select(c => $"«{c.Heading}»").ToList();
        if (missing.Count > 0)
            return (found, $"ينقص الورقة «{definition.Name}» العمود {string.Join(" و", missing)}. نزّل القالب ولا تغيّر عناوينه.");

        if (unknown.Count > 0)
        {
            var shown = string.Join("، ", unknown.Take(10).Select(h => $"«{h}»"));
            notes.Add($"أعمدة في الورقة «{definition.Name}» لا يعرفها النظام ولم تُقرأ: {shown}.");
        }

        return (found, null);
    }

    private static List<SheetRow> ReadRows(IXLWorksheet worksheet, IReadOnlyList<(int Index, SheetColumn Column)> columns)
    {
        var rows = new List<SheetRow>();
        foreach (var row in worksheet.RowsUsed(XLCellsUsedOptions.Contents).Where(r => r.RowNumber() > 1))
        {
            var values = new Dictionary<string, string>(columns.Count, StringComparer.Ordinal);
            var faults = new List<CellFault>();
            var empty = true;
            foreach (var (index, column) in columns)
            {
                var (value, fault) = ReadCell(row.Cell(index), column);
                if (fault is not null)
                {
                    faults.Add(new CellFault(column.Key, column.Heading, fault));
                    empty = false;
                }
                else if (value is not null)
                {
                    values[column.Key] = value;
                    empty = false;
                }
                else if (column.Mandatory)
                {
                    faults.Add(new CellFault(column.Key, column.Heading, MissingReason));
                }
            }

            if (!empty)
                rows.Add(new SheetRow(row.RowNumber(), values, faults));
        }

        return rows;
    }

    private static (string? Value, string? Fault) ReadCell(IXLCell cell, SheetColumn column)
    {
        if (cell.HasFormula)
            return (null, FormulaReason);
        var value = cell.Value;
        if (value.IsBlank)
            return (null, null);
        if (value.IsError)
            return (null, ErrorReason);

        return column.Kind switch
        {
            SheetColumnKind.Date => ReadDate(value),
            SheetColumnKind.Number => ReadNumber(value),
            _ => ReadText(value, column),
        };
    }

    private static (string? Value, string? Fault) ReadText(XLCellValue value, SheetColumn column)
    {
        if (value.IsNumber && Math.Abs(value.GetNumber()) >= 1e15)
            return (null, LongNumberReason);
        var text = Clean(TextOf(value));
        if (column.HasList && text.IndexOf(ListValue.Separator, StringComparison.Ordinal) is var at and > 0)
            text = text[..at].TrimEnd();
        return (text.Length == 0 ? null : text, null);
    }

    private static (string? Value, string? Fault) ReadDate(XLCellValue value)
    {
        if (value.IsDateTime)
            return (value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null);
        if (!value.IsText)
            return (null, DateReason);
        var text = Clean(value.GetText());
        if (text.Length == 0)
            return (null, null);
        return DateOnly.TryParseExact(text, DateForms, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? (date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null)
            : (null, DateReason);
    }

    private static (string? Value, string? Fault) ReadNumber(XLCellValue value)
    {
        if (value.IsNumber)
        {
            var number = value.GetNumber();
            return Math.Abs(number) >= 1e15 ? (null, NumberReason) : (Digits(number), null);
        }

        if (!value.IsText)
            return (null, NumberReason);
        var text = Clean(value.GetText()).Replace('٫', '.');
        if (text.Length == 0)
            return (null, null);
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
            ? (parsed.ToString("0.############", CultureInfo.InvariantCulture), null)
            : (null, NumberReason);
    }

    private static string TextOf(XLCellValue value) => value.Type switch
    {
        XLDataType.Text => value.GetText(),
        XLDataType.Number => Digits(value.GetNumber()),
        XLDataType.DateTime => value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        XLDataType.Boolean => value.GetBoolean() ? "TRUE" : "FALSE",
        _ => string.Empty,
    };

    /// <summary>A number's own digits: never an exponent.</summary>
    private static string Digits(double number) => ((decimal)number).ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>Latin digits, one space where there were several, none around, and no invisible direction marks.</summary>
    internal static string Clean(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case >= '\u0660' and <= '\u0669':
                    result.Append((char)('0' + (ch - '\u0660')));
                    break;
                case >= '\u06F0' and <= '\u06F9':
                    result.Append((char)('0' + (ch - '\u06F0')));
                    break;
                case '\u200E' or '\u200F' or '\uFEFF' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'):
                    break;
                default:
                    if (!char.IsWhiteSpace(ch))
                        result.Append(ch);
                    else if (result.Length > 0 && result[^1] != ' ')
                        result.Append(' ');
                    break;
            }
        }

        return result.ToString().TrimEnd();
    }
}
