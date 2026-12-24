using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-79 (P-9, D-TBH-4): the clinical fields' protection, without a database. A host context (its options carry the protection) has the
/// converter on every clinical field of ClinicalDataCatalog and a text column; a context outside the host has the same columns and no
/// converter, though EF builds both in one process (the models are told apart by the options, and no protector is captured). The
/// converter stores a protected value, reads the text back, reads a value not yet protected as it is, and refuses a write without the
/// host's protector.
/// </summary>
public sealed class Tbh079ClinicalProtectionTests
{
    private static HealthDbContext Context(bool host)
    {
        var options = new DbContextOptionsBuilder<HealthDbContext>().UseInMemoryDatabase($"tbh079p-{Guid.NewGuid():N}");
        if (host)
            options.UseClinicalFieldProtection();
        return new HealthDbContext(options.Options);
    }

    [Fact]
    public void A_host_context_converts_every_clinical_field_and_a_context_outside_the_host_none_in_one_process()
    {
        using var outside = Context(host: false);
        using var inside = Context(host: true);
        using var outsideAgain = Context(host: false);
        foreach (var entity in ClinicalDataCatalog.Entities)
            foreach (var field in entity.ClinicalFields)
            {
                var hosted = inside.Model.FindEntityType(entity.EntityType)!.FindProperty(field)!;
                Assert.Same(ClinicalFieldProtection.Converter, hosted.GetValueConverter());
                Assert.Equal("text", hosted["Relational:ColumnType"]);
                Assert.Null(hosted.GetMaxLength());
                foreach (var context in new[] { outside, outsideAgain })
                {
                    var plain = context.Model.FindEntityType(entity.EntityType)!.FindProperty(field)!;
                    Assert.Null(plain.GetValueConverter());
                    Assert.Equal("text", plain["Relational:ColumnType"]);
                }
            }
    }

    [Fact]
    public void The_converter_stores_a_protected_value_reads_the_text_and_reads_a_value_not_yet_protected_as_it_is()
    {
        ClinicalFieldProtection.Configure(new EphemeralDataProtectionProvider());
        const string text = "نص سريري مختلق للاختبار";
        var stored = ClinicalFieldProtection.ToStore(text)!;
        Assert.StartsWith(ClinicalFieldProtection.ProtectedPrefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(text, stored, StringComparison.Ordinal);
        Assert.Equal(text, ClinicalFieldProtection.FromStore(stored));
        Assert.Equal("نص قديم لم يُحمَ بعد", ClinicalFieldProtection.FromStore("نص قديم لم يُحمَ بعد"));
        Assert.Equal(string.Empty, ClinicalFieldProtection.ToStore(string.Empty));
        Assert.True(ClinicalFieldProtection.IsConfigured);
    }

    [Fact]
    public async Task The_start_check_passes_once_the_host_has_set_the_protector()
    {
        var check = new ClinicalFieldProtectionStartupCheck();
        ClinicalFieldProtection.Configure(new EphemeralDataProtectionProvider());
        await check.RunAsync(CancellationToken.None);
        Assert.Equal("clinical-field-protector", check.Name);
    }

    [Fact]
    public void Nothing_names_a_clinical_column_that_the_catalog_does_not_hold()
    {
        var columns = ClinicalColumns.All.Select(c => $"{c.Table}.{c.Column}").ToList();
        Assert.Equal(ClinicalDataCatalog.Entities.Sum(e => e.ClinicalFields.Count), columns.Count);
        Assert.Contains("MedicalRecords.MedicalHistory", columns);
        Assert.Contains("WorkplaceAccidents.MedicalDescription", columns);
        Assert.Contains("EmergencyOverrides.ReviewNote", columns);
    }
}
