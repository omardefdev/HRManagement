using HRManagement.ServiceDefaults;
using HRManagement.Web.Shared.Models;

namespace HRManagement.UnitTests;

/// <summary>PLAN-84 (P-8, P-12): who sees a direct entry of the gateway's list — who passes the page's policy and not its module's door.</summary>
public sealed class Ux084DirectEntryTests
{
    private static HrDirectEntry Entry(string controller) => HrDirectEntryCatalog.Entries.Single(e => e.Controller == controller);

    [Fact]
    public void Who_passes_the_pages_policy_and_not_the_door_sees_the_entry()
    {
        Assert.True(HrDirectEntryCatalog.IsShown(Entry("PayrollAuditRecords"), passesPage: true, passesDoor: false, isCentral: true));
        Assert.True(HrDirectEntryCatalog.IsShown(Entry("WorkInbox"), passesPage: true, passesDoor: false, isCentral: false));
    }

    [Fact]
    public void Who_passes_both_finds_the_page_in_the_module_and_sees_no_entry()
    {
        Assert.False(HrDirectEntryCatalog.IsShown(Entry("PayrollAuditRecords"), passesPage: true, passesDoor: true, isCentral: true));
    }

    [Fact]
    public void Who_passes_neither_sees_no_entry()
    {
        Assert.False(HrDirectEntryCatalog.IsShown(Entry("DisciplinaryAppeals"), passesPage: false, passesDoor: false, isCentral: true));
    }

    [Fact]
    public void A_central_only_pages_entry_is_not_shown_to_a_branch_user()
    {
        Assert.False(HrDirectEntryCatalog.IsShown(Entry("DisciplinaryInquiries"), passesPage: true, passesDoor: false, isCentral: false));
    }

    [Fact]
    public void The_three_known_entries_serve_their_roles_with_their_pages_titles()
    {
        Assert.Equal(
            [
                ("مراجعة الرواتب", HrManagementPolicies.PayrollAuditReview),
                ("التحقيقات التأديبية", HrManagementPolicies.ComplianceInquiryAccess),
                ("الاستئنافات التأديبية", HrManagementPolicies.ComplianceAppealAccess),
            ],
            HrDirectEntryCatalog.Entries.Take(3).Select(e => (e.TitleAr, e.PagePolicy)).ToArray());
        // The catalogue's list keeps Module.Compliance: its authority is not offered a page he cannot open (the owner's word, 2026-12-28).
        Assert.DoesNotContain(HrDirectEntryCatalog.Entries, e => e.Controller == "DisciplinaryCatalog");
        Assert.All(HrDirectEntryCatalog.Entries, e => Assert.NotEqual(e.PagePolicy, e.ModulePolicy));
    }
}
