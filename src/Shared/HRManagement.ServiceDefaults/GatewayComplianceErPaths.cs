using Microsoft.AspNetCore.Http;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-75 (P-5, D-ER-5): the Compliance paths the two roles of employee relations reach through the gateway, and nothing else of the module.
/// The investigator (<see cref="HrManagementRoles.ErInvestigator"/>) reaches the inquiries' list and details
/// (<see cref="HrManagementPolicies.ComplianceInquiryAccess"/>) and their closing (<see cref="HrManagementPolicies.ComplianceInquiryClose"/>);
/// the final authority (<see cref="HrManagementRoles.ErDecisionAuthority"/>) the appeals' list and details
/// (<see cref="HrManagementPolicies.ComplianceAppealAccess"/>) and their decision (<see cref="HrManagementPolicies.ComplianceAppealDecide"/>),
/// and (PLAN-76) a catalogue version's details, certification and publication.
/// The module's own users pass every one of these policies. Every other Compliance path keeps <c>Module.Compliance</c>, which neither
/// role holds: no complaint, case, finding, referral, recommendation or data request. Matched by exact segments, as
/// <see cref="GatewayApprovalPaths"/> does; the static files carry no data and back the pages.
/// </summary>
public static class GatewayComplianceErPaths
{
    public const string Module = "compliance";
    public const string InquiriesController = "DisciplinaryInquiries";
    public const string AppealsController = "DisciplinaryAppeals";
    public const string CatalogController = "DisciplinaryCatalog";

    /// <summary>Controller → (action, verb, policy). The list takes no id; every other action takes one GUID in the path.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<(string Action, string Method, string Policy)>> Actions =
        new Dictionary<string, IReadOnlyList<(string Action, string Method, string Policy)>>(StringComparer.OrdinalIgnoreCase)
        {
            [InquiriesController] =
            [
                ("Index", HttpMethods.Get, HrManagementPolicies.ComplianceInquiryAccess),
                ("Details", HttpMethods.Get, HrManagementPolicies.ComplianceInquiryAccess),
                ("Close", HttpMethods.Get, HrManagementPolicies.ComplianceInquiryClose),
                ("Close", HttpMethods.Post, HrManagementPolicies.ComplianceInquiryClose),
            ],
            [AppealsController] =
            [
                ("Index", HttpMethods.Get, HrManagementPolicies.ComplianceAppealAccess),
                ("Details", HttpMethods.Get, HrManagementPolicies.ComplianceAppealAccess),
                ("Decide", HttpMethods.Post, HrManagementPolicies.ComplianceAppealDecide),
            ],
            // PLAN-76 (P-4): the catalogue's certifier reaches a version's details, its certification and its publication — not the list.
            [CatalogController] =
            [
                ("Details", HttpMethods.Get, HrManagementPolicies.ComplianceCatalogAccess),
                ("Certify", HttpMethods.Post, HrManagementPolicies.ComplianceCatalogCertify),
                ("Publish", HttpMethods.Post, HrManagementPolicies.ComplianceCatalogPublish),
            ],
        };

    /// <summary>The policy of a named path of the two roles, or false when the path is none of theirs (it keeps the module's policy).</summary>
    public static bool TryGetPolicy(string httpMethod, string pathValue, out string policy)
    {
        policy = string.Empty;
        if (GatewayApprovalPaths.IsModuleStaticAsset(Module, httpMethod, pathValue))
        {
            policy = HrManagementPolicies.GatewayAuthenticated;
            return true;
        }

        if (!GatewayApprovalPaths.TrySplitModulePath(pathValue, Module, out var rest) || rest.Count is 0 or > 3)
            return false;
        if (!Actions.TryGetValue(rest[0], out var actions))
            return false;

        var action = rest.Count >= 2 ? rest[1] : "Index";
        var hasId = rest.Count == 3;
        if (hasId && !Guid.TryParse(rest[2], out _))
            return false;

        foreach (var (name, method, named) in actions)
        {
            if (!string.Equals(name, action, StringComparison.OrdinalIgnoreCase) || !string.Equals(method, httpMethod, StringComparison.OrdinalIgnoreCase))
                continue;
            // The list takes no id; the others take exactly one.
            if (string.Equals(name, "Index", StringComparison.OrdinalIgnoreCase) == hasId)
                return false;
            policy = named;
            return true;
        }

        return false;
    }
}
