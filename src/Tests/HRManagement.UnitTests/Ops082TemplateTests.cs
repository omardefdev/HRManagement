using ClosedXML.Excel;
using HRManagement.Documents.Excel;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-4): a template prints the headings the reader looks for, marks what is mandatory and offers the agency's values.</summary>
public class Ops082TemplateTests
{
    public static TheoryData<string> SheetNames => [.. AgencySheets.All.Select(s => s.Name)];

    private static SheetDefinition Definition(string name) => AgencySheets.All.Single(s => s.Name == name);

    private static byte[] Build(SheetDefinition definition) => ExcelTemplateBuilder.Build(
        [new TemplateSheet(definition, definition.Columns.Where(c => c.HasList)
            .ToDictionary(c => c.Key, _ => (IReadOnlyList<ListValue>)[new ListValue("A-1", "الأولى"), new ListValue(null, "بلا رمز")]))],
        ["السطر الأول.", "السطر الثاني."],
        ExcelSheetReader.DefaultMaxRows);

    [Theory]
    [MemberData(nameof(SheetNames))]
    public void Every_sheet_has_its_headings_its_marks_and_its_lists(string name)
    {
        var definition = Definition(name);
        using var workbook = new XLWorkbook(new MemoryStream(Build(definition)));

        var sheet = workbook.Worksheet(name);
        Assert.True(sheet.RightToLeft);
        var mandatoryFill = sheet.Cell(1, definition.Columns.Select((c, i) => (c, i)).First(x => x.c.Mandatory).i + 1).Style.Fill.BackgroundColor;
        for (var i = 0; i < definition.Columns.Count; i++)
        {
            var column = definition.Columns[i];
            var cell = sheet.Cell(1, i + 1);
            Assert.Equal(column.Mandatory ? column.Heading + "*" : column.Heading, cell.GetText());
            Assert.Equal(column.Mandatory, cell.Style.Fill.BackgroundColor.Equals(mandatoryFill));
            Assert.Equal(
                column.Kind switch { SheetColumnKind.Date => "yyyy-mm-dd", SheetColumnKind.Number => "0.00", _ => "@" },
                sheet.Column(i + 1).Style.NumberFormat.Format);

            var validation = sheet.DataValidations.SingleOrDefault(v => v.Ranges.Any(r => r.Contains(sheet.Cell(2, i + 1).AsRange())));
            Assert.Equal(column.HasList, validation is not null);
            if (validation is null)
                continue;
            Assert.Equal(!column.OpenList, validation.ShowErrorMessage);
            Assert.Contains(ExcelTemplateBuilder.ListsSheetName, validation.Value);
            Assert.True(validation.Ranges.Single().Contains(sheet.Cell(ExcelSheetReader.DefaultMaxRows + 1, i + 1).AsRange()));
        }

        Assert.Null(sheet.Row(2).FirstCellUsed(XLCellsUsedOptions.Contents));
        Assert.Equal("A-1 — الأولى", workbook.Worksheet(ExcelTemplateBuilder.ListsSheetName).Cell(2, 1).GetText());
        Assert.Equal("السطر الثاني.", workbook.Worksheet(ExcelTemplateBuilder.InstructionsSheetName).Cell(2, 1).GetText());
    }

    [Theory]
    [MemberData(nameof(SheetNames))]
    public void An_issued_template_read_back_has_no_row_and_no_fault(string name)
    {
        var definition = Definition(name);

        var result = ExcelSheetReader.Read(Build(definition), [definition]);

        Assert.Null(result.Refusal);
        Assert.Empty(result.Notes);
        Assert.Empty(Assert.Single(result.Sheets).Rows);
    }

    [Fact]
    public void The_sheets_are_named_once_and_no_column_stands_twice()
    {
        Assert.Equal(5, AgencySheets.All.Select(s => s.Name).Distinct().Count());
        Assert.All(AgencySheets.All, s =>
        {
            Assert.Equal(s.Columns.Count, s.Columns.Select(c => c.Key).Distinct().Count());
            Assert.Equal(s.Columns.Count, s.Columns.Select(c => c.Heading).Distinct().Count());
        });
    }

    [Fact]
    public void A_report_writes_every_value_as_text()
    {
        var content = ExcelTemplateBuilder.BuildTable("المرفوض", ["الصف", "السبب"], [["2", "=1+1"], ["3", null]]);

        using var workbook = new XLWorkbook(new MemoryStream(content));
        var sheet = workbook.Worksheet("المرفوض");
        Assert.False(sheet.Cell(2, 2).HasFormula);
        Assert.Equal("=1+1", sheet.Cell(2, 2).GetText());
        Assert.Equal("2", sheet.Cell(2, 1).GetText());
    }
}
