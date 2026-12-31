using System.Text;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Imports;
using HR.Core.Web.Models;
using HR.Core.Web.Services;
using HRManagement.Documents.QuestPdf;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Imports;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-11, P-12): the numbers of a reconciliation, its document, and the agency's own name and logo.</summary>
public sealed class Ops082ReconciliationTests
{
    private static readonly Guid New1 = Guid.NewGuid();
    private static readonly Guid New2 = Guid.NewGuid();
    private static readonly Guid Known = Guid.NewGuid();
    private static readonly HashSet<Guid> Added = [New1, New2];
    private static readonly HashSet<Guid> Existing = [Known];

    private static readonly IReadOnlyList<ImportPartTotals> Source =
    [
        new(ImportRowPart.Units, 2, 0, 1, 1, 0, 0, 0),
        new(ImportRowPart.Employees, 4, 0, 2, 1, 1, 0, 0)
    ];

    private static AgencyReconciliation Of(PayrollPresence? payroll, ContractsPresence? contracts) =>
        AgencyReconciliation.Of(Source, Added, Existing, 2, payroll, contracts);

    private static PayrollPresence Pay(Guid[]? withoutProfile = null, Guid[]? withoutPay = null) =>
        new(withoutProfile ?? [], withoutPay ?? withoutProfile ?? [], 1, 1, 2, []);

    private static ContractsPresence Contracts(Guid[]? withoutUnit = null, Guid[]? withoutBalance = null) =>
        new(withoutUnit ?? [], withoutBalance ?? [], 2, []);

    [Fact]
    public void Everything_received_of_the_new_employees_is_a_match()
    {
        var numbers = Of(Pay(), Contracts());
        Assert.True(numbers.Answered);
        Assert.True(numbers.Matched);
        Assert.Equal((3, 2, 0), (numbers.Employees, numbers.NewEmployees, numbers.LackingCount));
        Assert.Equal((3, 3), (numbers.Payroll!.Profiles, numbers.Payroll.Paid));
        Assert.All(numbers.Source, part => Assert.True(part.AddsUp));
    }

    [Fact]
    public void An_employee_the_agency_had_before_does_not_break_the_match_and_is_still_named()
    {
        var numbers = Of(Pay(), Contracts(withoutBalance: [Known]));
        Assert.True(numbers.Matched);
        Assert.Equal(new LackingEmployee(Known, false, AgencyLack.Balance), Assert.Single(numbers.Lacking));
    }

    [Fact]
    public void Each_lack_of_a_new_employee_breaks_the_match_and_he_is_listed_once_and_first()
    {
        Assert.False(Of(Pay(withoutPay: [New1]), Contracts()).Matched);
        Assert.False(Of(Pay(), Contracts(withoutUnit: [New1])).Matched);
        Assert.False(Of(Pay(), Contracts(withoutBalance: [New1])).Matched);

        var numbers = Of(Pay([New1], [New1, Known]), Contracts([New1], [New1]));
        Assert.Equal((2, 1), (numbers.LackingCount, numbers.NewLackingCount));
        Assert.Equal(new LackingEmployee(New1, true, AgencyLack.PayProfile | AgencyLack.Pay | AgencyLack.Unit | AgencyLack.Balance), numbers.Lacking[0]);
        // A salary comes from a file of its own: whoever lacks that alone is not on his way.
        Assert.Equal(1, numbers.ArrivingCount);
    }

    [Fact]
    public void A_silent_service_is_named_and_nothing_matches()
    {
        var numbers = Of(null, Contracts());
        Assert.False(numbers.Answered);
        Assert.False(numbers.Matched);
        Assert.Equal(["الرواتب"], numbers.Silent);
        Assert.Equal(2, Of(null, null).Silent.Count);
    }

    [Fact]
    public void The_named_end_at_a_hundred_and_the_count_does_not()
    {
        var many = Enumerable.Range(0, 130).Select(_ => Guid.NewGuid()).ToArray();
        var numbers = AgencyReconciliation.Of(Source, many.ToHashSet(), Existing, 2, Pay([.. many, Known]), Contracts());
        Assert.Equal((131, 130, AgencyReconciliation.Named), (numbers.LackingCount, numbers.NewLackingCount, numbers.Lacking.Count));
        Assert.All(numbers.Lacking, l => Assert.True(l.IsNew));
    }

    [Fact]
    public void Signed_numbers_read_back_as_they_were_and_another_number_has_another_mark()
    {
        var numbers = Of(Pay([New1]), Contracts());
        var back = AgencyReconciliation.FromJson(numbers.ToJson());
        Assert.Equal(numbers.ToJson(), back.ToJson());
        Assert.Equal(numbers.Mark(), back.Mark());
        Assert.Equal((numbers.Matched, numbers.LackingCount, numbers.Source.Count), (back.Matched, back.LackingCount, back.Source.Count));
        Assert.NotEqual(numbers.Mark(), Of(Pay([New2]), Contracts()).Mark());
    }

    [Fact]
    public void Missing_people_are_on_their_way_for_an_hour_and_then_they_have_not_arrived()
    {
        var numbers = Of(Pay([New1]), Contracts());
        Assert.True(Page(numbers, endedAgo: TimeSpan.FromMinutes(5)).Arriving);
        Assert.False(Page(numbers, endedAgo: TimeSpan.FromHours(2)).Arriving);
        Assert.False(Page(Of(Pay(withoutPay: [New1]), Contracts()), endedAgo: TimeSpan.FromMinutes(5)).Arriving);
    }

    [Fact]
    public void The_document_is_made_with_an_empty_signature_box_and_with_a_signed_one()
    {
        var numbers = Of(Pay([New1]), Contracts());
        foreach (var signature in new[] { null, new AgencyImportSignature { SignerName = "الاسم", SignerRole = "مدير الموارد البشرية", SignedAt = DateTime.UtcNow, Note = "ملاحظة" } })
        {
            var pdf = AgencyReconciliationDocument.Generate(Page(numbers, TimeSpan.FromMinutes(5)) with { Signature = signature }, HrLocalTime.DefaultZone);
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
            // Whose document it is, in its own properties (UTF-16 in hexadecimal digits, as a PDF writes a text that is not Latin).
            Assert.Contains(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(HrOfficialDocumentDefaults.OrganizationName)),
                Encoding.Latin1.GetString(pdf), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static AgencyReconciliationPage Page(AgencyReconciliation numbers, TimeSpan endedAgo) => new(
        new ImportBatch
        {
            Number = 7,
            FileName = "agency.xlsx",
            FileSha256 = new string('a', 64),
            Status = ImportBatchStatus.Applied,
            UploadedByName = "رافع",
            AppliedByName = "مطبّق",
            ApplyStartedAt = DateTime.UtcNow - endedAgo,
            EndedAt = DateTime.UtcNow - endedAgo
        },
        numbers, null, new Dictionary<Guid, string> { [New1] = "سامر الأحمد" }, false);

    [Theory]
    [InlineData("/branding/logo.png", "/branding/logo.png")]
    [InlineData(" /branding/agency-1.webp ", "/branding/agency-1.webp")]
    [InlineData("https://example.org/logo.png", null)]
    [InlineData("//example.org/branding/logo.png", null)]
    [InlineData("/branding/../logo.png", null)]
    [InlineData("/branding/logo.svg", null)]
    [InlineData("/branding/logo.png\" onerror=\"x", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_logo_is_a_picture_of_the_site_itself(string? address, string? shown) =>
        Assert.Equal(shown, OrganizationBrandingSanitizer.LogoPath(address));

    [Fact]
    public void Official_documents_carry_the_deployments_name_and_the_constant_without_one()
    {
        var before = HrOfficialDocumentDefaults.OrganizationName;
        try
        {
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddHrQuestPdfDocuments("  ");
            Assert.Equal(before, HrOfficialDocumentDefaults.OrganizationName);
            services.AddHrQuestPdfDocuments(" جهة الاختبار ");
            Assert.Equal("جهة الاختبار", HrOfficialDocumentDefaults.OrganizationName);
        }
        finally
        {
            HrOfficialDocumentDefaults.OrganizationName = before;
        }
    }
}
