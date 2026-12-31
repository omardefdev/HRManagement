using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using HRManagement.Documents.Excel;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-4): what the reader takes from a cell, and what it refuses before it reads one.</summary>
public class Ops082ReaderTests
{
    private static readonly SheetDefinition Sheet = new("تجربة", "صفحة التجربة",
    [
        new("id", "الرقم", Mandatory: true),
        new("code", "الرمز", HasList: true),
        new("day", "اليوم", SheetColumnKind.Date),
        new("amount", "المبلغ", SheetColumnKind.Number),
    ]);

    private static byte[] Workbook(Action<IXLWorksheet> fill, string sheetName = "تجربة", bool headings = true)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        if (headings)
        {
            for (var i = 0; i < Sheet.Columns.Count; i++)
                sheet.Cell(1, i + 1).Value = Sheet.Columns[i].TemplateHeading;
        }

        fill(sheet);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static ReadSheet ReadOne(Action<IXLWorksheet> fill)
    {
        var result = ExcelSheetReader.Read(Workbook(fill), [Sheet]);
        Assert.Null(result.Refusal);
        return Assert.Single(result.Sheets);
    }

    [Fact]
    public void A_formula_is_refused_and_its_result_is_not_read()
    {
        var row = Assert.Single(ReadOne(s =>
        {
            s.Cell(2, 1).Value = "1";
            s.Cell(2, 4).FormulaA1 = "1+1";
        }).Rows);

        var fault = Assert.Single(row.Faults);
        Assert.Equal(("amount", "المبلغ", ExcelSheetReader.FormulaReason), (fault.Key, fault.Heading, fault.Reason));
        Assert.Null(row["amount"]);
    }

    [Fact]
    public void Arabic_digits_become_latin_and_spaces_become_one()
    {
        var row = Assert.Single(ReadOne(s =>
        {
            s.Cell(2, 1).Value = "  ٠١٢٣  ۴۵ ";
            s.Cell(2, 3).Value = "٢٠٠١-١٢-٣١";
            s.Cell(2, 4).Value = "١٢٥٠٫٥";
        }).Rows);

        Assert.Empty(row.Faults);
        Assert.Equal("0123 45", row["id"]);
        Assert.Equal("2001-12-31", row["day"]);
        Assert.Equal("1250.5", row["amount"]);
    }

    [Fact]
    public void A_date_is_read_from_a_date_cell_and_from_two_forms_of_text_and_no_other()
    {
        var rows = ReadOne(s =>
        {
            for (var line = 2; line <= 7; line++)
                s.Cell(line, 1).Value = "x";
            s.Cell(2, 3).Value = new DateTime(1990, 5, 3);
            s.Cell(3, 3).Value = "1990-05-03";
            s.Cell(4, 3).Value = "03/05/1990";
            s.Cell(5, 3).Value = "3/5/1990";
            s.Cell(6, 3).Value = "05.03.1990";
            s.Cell(7, 3).Value = 32996;
        }).Rows;

        Assert.All(rows.Take(3), r => Assert.Equal("1990-05-03", r["day"]));
        Assert.All(rows.Skip(3), r =>
        {
            Assert.Null(r["day"]);
            Assert.Equal(ExcelSheetReader.DateReason, Assert.Single(r.Faults).Reason);
        });
    }

    [Fact]
    public void A_number_in_a_text_column_is_read_as_its_digits()
    {
        var rows = ReadOne(s =>
        {
            s.Cell(2, 1).Value = 10100000001d;
            s.Cell(3, 1).Value = 1010000001d;
            s.Cell(4, 1).Value = 1234567890123456789d;
        }).Rows;

        Assert.Equal("10100000001", rows[0]["id"]);
        // Excel dropped the leading zero: ten digits reach the row's own check, which says so.
        Assert.Equal("1010000001", rows[1]["id"]);
        Assert.Equal(ExcelSheetReader.LongNumberReason, Assert.Single(rows[2].Faults).Reason);
    }

    [Fact]
    public void A_list_value_keeps_its_code_and_an_empty_row_is_passed_over()
    {
        var sheet = ReadOne(s =>
        {
            s.Cell(2, 1).Value = "1";
            s.Cell(2, 2).Value = "G-07 — الدرجة السابعة — أولى";
            s.Cell(3, 1).Value = "   ";
            s.Cell(9, 1).Value = "2";
        });

        Assert.Equal([2, 9], sheet.Rows.Select(r => r.Number));
        Assert.Equal("G-07", sheet.Rows[0]["code"]);
    }

    [Fact]
    public void A_mandatory_cell_without_a_value_is_a_fault_of_its_row()
    {
        var row = Assert.Single(ReadOne(s => s.Cell(2, 2).Value = "A").Rows);

        Assert.Equal(("id", ExcelSheetReader.MissingReason), (Assert.Single(row.Faults).Key, row.Faults[0].Reason));
    }

    [Fact]
    public void An_amount_that_is_not_a_number_is_refused_and_not_guessed()
    {
        var rows = ReadOne(s =>
        {
            s.Cell(2, 1).Value = "1";
            s.Cell(2, 4).Value = "1,500";
            s.Cell(3, 1).Value = "2";
            s.Cell(3, 4).Value = "ألف";
        }).Rows;

        Assert.All(rows, r => Assert.Equal(ExcelSheetReader.NumberReason, Assert.Single(r.Faults).Reason));
    }

    [Fact]
    public void A_missing_mandatory_heading_refuses_the_file_and_names_it()
    {
        var content = Workbook(s => s.Cell(1, 1).Value = "الرمز", headings: false);

        var result = ExcelSheetReader.Read(content, [Sheet]);

        Assert.Contains("«الرقم»", result.Refusal);
        Assert.Empty(result.Sheets);
    }

    [Fact]
    public void An_unknown_heading_is_named_and_a_heading_twice_is_refused()
    {
        var noted = ExcelSheetReader.Read(Workbook(s =>
        {
            s.Cell(1, 5).Value = "ملاحظات";
            s.Cell(2, 1).Value = "1";
            s.Cell(2, 5).Value = "نص";
        }), [Sheet]);
        Assert.Null(noted.Refusal);
        Assert.Contains("«ملاحظات»", Assert.Single(noted.Notes));

        var twice = ExcelSheetReader.Read(Workbook(s => s.Cell(1, 5).Value = "الرقم*"), [Sheet]);
        Assert.Contains("«الرقم»", twice.Refusal);
    }

    [Fact]
    public void Another_services_sheet_is_not_read_and_the_note_says_where_it_goes()
    {
        var content = Workbook(s => s.Cell(2, 1).Value = "1", AgencySheets.Pay.Sheet.Name);

        var result = ExcelSheetReader.Read(content, [AgencySheets.Units.Sheet, AgencySheets.Employees.Sheet]);

        Assert.Contains("«الوحدات» أو «الموظفون»", result.Refusal);
        Assert.Contains("«استيراد الرواتب والحسابات»", result.Refusal);
    }

    [Fact]
    public void What_is_not_an_excel_file_is_refused_with_one_sentence()
    {
        Assert.Equal(ExcelSheetReader.NotXlsx, ExcelSheetReader.Read(Encoding.UTF8.GetBytes("a,b,c\n1,2,3"), [Sheet]).Refusal);
        Assert.Equal(ExcelSheetReader.NotXlsx, ExcelSheetReader.Read([], [Sheet]).Refusal);
        Assert.Equal(ExcelSheetReader.CannotOpen, ExcelSheetReader.Read([.. "PK"u8, 3, 4, 9, 9, 9, 9, 9], [Sheet]).Refusal);

        var good = Workbook(s => s.Cell(2, 1).Value = "1");
        Assert.Equal(ExcelSheetReader.CannotOpen, ExcelSheetReader.Read(good[..(good.Length / 2)], [Sheet]).Refusal);
        Assert.Equal(ExcelSheetReader.TooLarge, ExcelSheetReader.Read(new byte[ExcelSheetReader.MaxBytes + 1], [Sheet]).Refusal);
    }

    [Fact]
    public void A_file_with_macros_is_refused_whatever_its_name_says()
    {
        using var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            workbook.Worksheets.Add("تجربة").Cell(1, 1).Value = "الرقم*";
            workbook.SaveAs(stream);
        }

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var part = archive.CreateEntry("xl/vbaProject.bin").Open();
            part.Write([1, 2, 3]);
        }

        Assert.Equal(ExcelSheetReader.HasMacros, ExcelSheetReader.Read(stream.ToArray(), [Sheet]).Refusal);
    }

    [Fact]
    public void An_archive_that_unpacks_beyond_the_limit_or_holds_too_many_parts_is_refused_before_it_is_opened()
    {
        using var large = new MemoryStream();
        using (var archive = new ZipArchive(large, ZipArchiveMode.Create, leaveOpen: true))
        {
            var zeros = new byte[1024 * 1024];
            using var part = archive.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.SmallestSize).Open();
            for (var i = 0; i <= ExcelSheetReader.MaxUnpackedBytes / zeros.Length; i++)
                part.Write(zeros);
        }

        Assert.True(large.Length < ExcelSheetReader.MaxBytes);
        Assert.Equal(ExcelSheetReader.UnpacksTooLarge, ExcelSheetReader.Read(large.ToArray(), [Sheet]).Refusal);

        using var many = new MemoryStream();
        using (var archive = new ZipArchive(many, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var i = 0; i <= ExcelSheetReader.MaxParts; i++)
                archive.CreateEntry($"part{i}.xml");
        }

        Assert.Equal(ExcelSheetReader.UnpacksTooLarge, ExcelSheetReader.Read(many.ToArray(), [Sheet]).Refusal);
    }

    [Fact]
    public void A_sheet_with_more_rows_than_the_limit_is_refused_and_a_full_one_is_read()
    {
        static void Fill(IXLWorksheet sheet, int rows)
        {
            for (var i = 0; i < rows; i++)
                sheet.Cell(i + 2, 1).Value = "x";
        }

        Assert.Contains("أكثر من 20 صف", ExcelSheetReader.Read(Workbook(s => Fill(s, 21)), [Sheet], 20).Refusal);
        Assert.Equal(20, Assert.Single(ExcelSheetReader.Read(Workbook(s => Fill(s, 20)), [Sheet], 20).Sheets).Rows.Count);
    }
}
