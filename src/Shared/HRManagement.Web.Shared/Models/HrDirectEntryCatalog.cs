using HRManagement.ServiceDefaults;

namespace HRManagement.Web.Shared.Models;

/// <summary>
/// PLAN-84 (P-8): a page that admits a role from outside its module's door (<c>[ModulePolicyOverride]</c>), linked directly from the
/// gateway's «الوحدات» list for that role. A link only: no route, proxy rule or policy is added; the page keeps its own policy.
/// </summary>
/// <param name="Project">The web project that serves the page (for the reach guard).</param>
/// <param name="Controller">The page's controller, without the suffix.</param>
/// <param name="PagePolicy">The page's own policy.</param>
/// <param name="ModulePolicy">The module's door.</param>
/// <param name="TitleAr">The page's title.</param>
/// <param name="CentralOnly">The page answers a branch user 403 (<c>[OrgScopeCentralOnly]</c>).</param>
/// <param name="Audience">Who the entry serves (documentation and the report).</param>
public sealed record HrDirectEntry(
    string Project,
    string Controller,
    string PagePolicy,
    string ModulePolicy,
    string TitleAr,
    string IconClass,
    string UiPath,
    bool CentralOnly,
    string Audience);

public static class HrDirectEntryCatalog
{
    public static IReadOnlyList<HrDirectEntry> Entries { get; } =
    [
        new("Payroll.Web", "PayrollAuditRecords", HrManagementPolicies.PayrollAuditReview, HrManagementPolicies.ModulePayroll,
            "مراجعة الرواتب", "fas fa-search-dollar", "/ui/payroll/PayrollAuditRecords", CentralOnly: true, "the independent payroll reviewer (auditor)"),
        new("Compliance.Web", "DisciplinaryInquiries", HrManagementPolicies.ComplianceInquiryAccess, HrManagementPolicies.ModuleCompliance,
            "التحقيقات التأديبية", "fas fa-magnifying-glass", "/ui/compliance/DisciplinaryInquiries", CentralOnly: true, "the disciplinary investigator"),
        new("Compliance.Web", "DisciplinaryAppeals", HrManagementPolicies.ComplianceAppealAccess, HrManagementPolicies.ModuleCompliance,
            "الاستئنافات التأديبية", "fas fa-scale-balanced", "/ui/compliance/DisciplinaryAppeals", CentralOnly: true, "the final disciplinary authority"),
        new("Compliance.Web", "DisciplinaryCatalog", HrManagementPolicies.ComplianceCatalogAccess, HrManagementPolicies.ModuleCompliance,
            "سلّم العقوبات", "fas fa-list-ol", "/ui/compliance/DisciplinaryCatalog", CentralOnly: true, "the final disciplinary authority"),
        new("HR.Core.Web", "WorkInbox", HrManagementPolicies.HrCoreWorkInbox, HrManagementPolicies.ModuleHrCore,
            "صندوق العمل", "fas fa-inbox", "/ui/hr-core/WorkInbox", CentralOnly: false,
            "the approvers of other modules' steps (compliance, administration and logistics, ID cards, the final disciplinary authority)"),
        new("HR.Core.Web", "ExamMarking", HrManagementPolicies.HrCoreExamMarking, HrManagementPolicies.ModuleHrCore,
            "تصحيح الامتحانات", "fas fa-pen-to-square", "/ui/hr-core/ExamMarking", CentralOnly: false, "the exam marker"),
        new("HR.Core.Web", "PolicyTemplates", HrManagementPolicies.PolicyReader, HrManagementPolicies.ModuleHrCore,
            "قوالب السياسات", "fas fa-balance-scale", "/ui/hr-core/PolicyTemplates", CentralOnly: false,
            "a policy author or approver who holds no HR.Core role"),
    ];

    /// <summary>
    /// An entry is shown to who passes the page's policy and not its module's door — whoever passes the door finds the page in the module —
    /// and, where the page is central only, is a central user.
    /// </summary>
    public static bool IsShown(HrDirectEntry entry, bool passesPage, bool passesDoor, bool isCentral) =>
        passesPage && !passesDoor && (!entry.CentralOnly || isCentral);
}
