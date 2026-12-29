using System.IO.Compression;
using System.Text;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.ExportJobs;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>PLAN-81 (P-14): what a line of the inventory says, what a spreadsheet makes of a cell, and the files above the limit.</summary>
public sealed class Arc081InventoryCsvTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("قرار اعتماد إجازة", "قرار اعتماد إجازة")]
    [InlineData("أول, ثانٍ", "\"أول, ثانٍ\"")]
    [InlineData("أول; ثانٍ", "\"أول; ثانٍ\"")]
    [InlineData("كتاب \"عاجل\"", "\"كتاب \"\"عاجل\"\"\"")]
    [InlineData("سطر\nسطر", "\"سطر\nسطر\"")]
    [InlineData("سطر\rسطر", "\"سطر\rسطر\"")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+963", "'+963")]
    [InlineData("-5", "'-5")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\t=1+1", "\"'\t=1+1\"")]
    [InlineData("\r=1+1", "\"'\r=1+1\"")]
    [InlineData("=HYPERLINK(\"x\",\"y\")", "\"'=HYPERLINK(\"\"x\"\",\"\"y\"\")\"")]
    public void A_cell_is_shown_and_never_run(string? value, string expected) => Assert.Equal(expected, ArchiveInventoryCsv.Cell(value));

    [Fact]
    public void A_line_speaks_arabic_and_its_day_is_the_users()
    {
        var row = new ArchiveItemRow
        {
            ReferenceNumber = "ARC-LEAVE-2027-00001",
            Title = "=قرار",
            ClassNameAr = "قرارات إدارية",
            EmployeeId = Guid.NewGuid(),
            SourceType = "leave-approval",
            Format = ArchiveFormat.Digital,
            State = ArchiveItemState.OnLoan,
            // 22:30 UTC on the first of June is the second in Damascus.
            CreatedAt = new DateTime(2027, 6, 1, 22, 30, 0, DateTimeKind.Utc),
            RetentionPeriodYears = 10
        };

        var cells = ArchiveInventoryCsv.Line(row, "سعاد", "فرع حلب").Split(',');

        Assert.Equal(ArchiveInventoryCsv.Header.Split(',').Length, cells.Length);
        Assert.Equal(["ARC-LEAVE-2027-00001", "'=قرار", "قرارات إدارية", "سعاد", "فرع حلب"], cells[..5]);
        Assert.Equal("معار", cells[7]);
        Assert.Equal(["2027-06-02", "10"], cells[8..]);
        Assert.DoesNotContain(cells, c => c.Contains(row.EmployeeId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        // An employee HR.Core does not know, and an item made by hand with neither employee nor retention.
        Assert.Equal(ArchiveInventoryCsv.UnknownEmployeeAr, ArchiveInventoryCsv.Line(row, null, null).Split(',')[3]);
        cells = ArchiveInventoryCsv.Line(row with { EmployeeId = null, SourceType = null, RetentionPeriodYears = null }, null, null).Split(',');
        Assert.Equal(("", "يدوي", ""), (cells[3], cells[5], cells[9]));
    }

    [Theory]
    [InlineData(0, new[] { 0 })]
    [InlineData(3, new[] { 3 })]
    [InlineData(7, new[] { 3, 3, 1 })]
    public async Task Above_the_limit_the_file_is_a_zip_of_consecutive_files_each_with_the_heading(int rows, int[] expected)
    {
        using var output = new MemoryStream();
        await using (var writer = await ArchiveInventoryWriter.OpenAsync(output, rowsPerFile: 3))
        {
            for (var n = 1; n <= rows; n++)
                await writer.WriteAsync($"row {n}");
        }

        output.Position = 0;
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        Assert.Equal(expected.Select((_, i) => $"archive-inventory-{i + 1:D3}.csv"), zip.Entries.Select(e => e.Name));
        var all = new List<string>();
        foreach (var (entry, count) in zip.Entries.Zip(expected))
        {
            using var copy = new MemoryStream();
            await using (var content = entry.Open())
                await content.CopyToAsync(copy);
            Assert.Equal(Encoding.UTF8.GetPreamble(), copy.ToArray()[..3]);
            var lines = Encoding.UTF8.GetString(copy.ToArray()[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(ArchiveInventoryCsv.Header, lines[0]);
            Assert.Equal(count, lines.Length - 1);
            all.AddRange(lines[1..]);
        }

        Assert.Equal(Enumerable.Range(1, rows).Select(n => $"row {n}"), all);
    }
}
