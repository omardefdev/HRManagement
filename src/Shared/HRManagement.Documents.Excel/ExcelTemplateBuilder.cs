using ClosedXML.Excel;

namespace HRManagement.Documents.Excel;

/// <summary>A sheet of a template and the values its lists offer, by the column's key. A list without a value is left open.</summary>
public sealed record TemplateSheet(SheetDefinition Definition, IReadOnlyDictionary<string, IReadOnlyList<ListValue>> Lists);

/// <summary>
/// PLAN-82 (P-4): builds a template (right to left, a mandatory column marked and coloured, codes and numbers as text, drop-down lists from
/// the sheet «القوائم», a sheet «تعليمات», no example row) and a plain table for a report.
/// </summary>
public static class ExcelTemplateBuilder
{
    public const string ListsSheetName = "القوائم";
    public const string InstructionsSheetName = "تعليمات";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly XLColor MandatoryFill = XLColor.FromHtml("#F6D9A8");
    private static readonly XLColor OptionalFill = XLColor.FromHtml("#DCE6F1");

    public static byte[] Build(IReadOnlyList<TemplateSheet> sheets, IReadOnlyList<string> instructions, int maxRows)
    {
        using var workbook = new XLWorkbook { RightToLeft = true };
        var dataSheets = sheets.Select(s => workbook.Worksheets.Add(s.Definition.Name)).ToList();
        var help = workbook.Worksheets.Add(InstructionsSheetName);
        var lists = workbook.Worksheets.Add(ListsSheetName);

        var listColumn = 0;
        for (var i = 0; i < sheets.Count; i++)
        {
            var sheet = sheets[i];
            var target = dataSheets[i];
            target.RightToLeft = true;
            for (var c = 0; c < sheet.Definition.Columns.Count; c++)
            {
                var column = sheet.Definition.Columns[c];
                var excelColumn = target.Column(c + 1);
                excelColumn.Width = column.Width;
                excelColumn.Style.NumberFormat.Format = column.Kind switch
                {
                    SheetColumnKind.Date => "yyyy-mm-dd",
                    SheetColumnKind.Number => "0.00",
                    _ => "@",
                };

                var heading = target.Cell(1, c + 1);
                heading.Style.NumberFormat.Format = "@";
                heading.Value = column.TemplateHeading;
                heading.Style.Font.Bold = true;
                heading.Style.Fill.BackgroundColor = column.Mandatory ? MandatoryFill : OptionalFill;

                if (!column.HasList || !sheet.Lists.TryGetValue(column.Key, out var values) || values.Count == 0)
                    continue;

                listColumn++;
                var range = WriteList(lists, listColumn, $"{sheet.Definition.Name}: {column.Heading}", values);
                var validation = target.Range(2, c + 1, maxRows + 1, c + 1).CreateDataValidation();
                validation.List(range, true);
                validation.IgnoreBlanks = true;
                validation.ShowErrorMessage = !column.OpenList;
                validation.ErrorTitle = column.Heading;
                validation.ErrorMessage = "اختر قيمة من القائمة.";
            }

            target.SheetView.FreezeRows(1);
        }

        help.Column(1).Width = 120;
        for (var i = 0; i < instructions.Count; i++)
        {
            help.Cell(i + 1, 1).Value = instructions[i];
            help.Cell(i + 1, 1).Style.Alignment.WrapText = true;
        }

        return Save(workbook);
    }

    /// <summary>A report as one sheet: headings and rows of text, right to left. Every value is written as text, never as a formula.</summary>
    public static byte[] BuildTable(string sheetName, IReadOnlyList<string> headings, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var workbook = new XLWorkbook { RightToLeft = true };
        var sheet = workbook.Worksheets.Add(sheetName);
        sheet.RightToLeft = true;
        for (var c = 0; c < headings.Count; c++)
        {
            sheet.Column(c + 1).Width = 28;
            sheet.Column(c + 1).Style.NumberFormat.Format = "@";
            sheet.Cell(1, c + 1).Value = headings[c];
            sheet.Cell(1, c + 1).Style.Font.Bold = true;
            sheet.Cell(1, c + 1).Style.Fill.BackgroundColor = OptionalFill;
        }

        var line = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
                sheet.Cell(line, c + 1).Value = row[c] ?? string.Empty;
            line++;
        }

        sheet.SheetView.FreezeRows(1);
        return Save(workbook);
    }

    private static IXLRange WriteList(IXLWorksheet lists, int column, string heading, IReadOnlyList<ListValue> values)
    {
        lists.Column(column).Width = 36;
        lists.Column(column).Style.NumberFormat.Format = "@";
        lists.Cell(1, column).Value = heading;
        lists.Cell(1, column).Style.Font.Bold = true;
        for (var i = 0; i < values.Count; i++)
            lists.Cell(i + 2, column).Value = values[i].Text;
        return lists.Range(2, column, values.Count + 1, column);
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
