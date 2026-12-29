using System.Text.Json;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Archive;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>PLAN-81 (P-5, D-81-1): every kind the archive keeps has its row in the service's settings, and its class is the records matrix's.</summary>
public class Arc081ClassificationMapTests
{
    [Fact]
    public void Every_source_type_has_its_row_and_no_row_is_left_over()
    {
        var rows = ArchiveTestServices.Classes().SourceClasses;
        Assert.Equal(ArchiveSourceTypes.All.Select(t => t.Code).Order(StringComparer.Ordinal), rows.Keys.Order(StringComparer.Ordinal));
        Assert.All(rows, row => Assert.NotNull(ArchiveRecordClasses.Find(row.Value)));
    }

    [Theory]
    [InlineData("hire", "employee-file")]
    [InlineData("separation", "employee-file")]
    [InlineData("medical-decision", "employee-file")]
    [InlineData("medical-recommendation", "employee-file")]
    [InlineData("leave-approval", "administrative-decision")]
    [InlineData("advance-approval", "administrative-decision")]
    [InlineData("disciplinary-decision", "investigation-case")]
    [InlineData("complaint", "complaint-grievance")]
    public void A_source_type_is_of_the_class_the_owner_decided(string sourceType, string recordClass) =>
        Assert.Equal(recordClass, ArchiveTestServices.Classes().SourceClasses[sourceType]);

    [Fact]
    public void The_four_classes_equal_the_records_matrix()
    {
        using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(RepoPaths.Resolve("docs", "syr", "records-retention-matrix.json")));
        var matrix = doc.RootElement.GetProperty("recordClasses").EnumerateArray().ToDictionary(
            c => c.GetProperty("code").GetString()!,
            c => (c.GetProperty("nameAr").GetString(), c.GetProperty("nameEn").GetString(), c.GetProperty("retentionYears").GetInt32()));
        Assert.Equal(4, ArchiveRecordClasses.All.Count);
        Assert.All(ArchiveRecordClasses.All, c => Assert.Equal(matrix[c.Code], (c.NameAr, c.NameEn, c.RetentionYears)));
    }

    [Fact]
    public void A_source_type_fits_its_column_and_has_its_own_code_prefix_and_place()
    {
        Assert.All(ArchiveSourceTypes.All, t => Assert.InRange(t.Code.Length, 1, 64));
        Assert.Equal(ArchiveSourceTypes.All.Count, ArchiveSourceTypes.All.Select(t => t.Code).Distinct().Count());
        Assert.Equal(ArchiveSourceTypes.All.Count, ArchiveSourceTypes.All.Select(t => t.ReferencePrefix).Distinct().Count());
        Assert.Equal(ArchiveSourceTypes.All.Count, ArchiveSourceTypes.All.Select(t => t.StorageLocation).Distinct().Count());
    }
}
