using System.Security.Claims;
using HRManagement.ServiceDefaults;

namespace HR.Health.Web;

/// <summary>PLAN-78: the acting user as HR.Health records him — the token's subject and the name shown on the pages.</summary>
public static class HealthActor
{
    public static Guid? Id(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    public static string Name(ClaimsPrincipal user) => ServerAssignedIdentity.ResolveActorName(user);

    /// <summary>A clinician holds hr-health-clinical himself: passing the clinical policy as an administrator does not make one.</summary>
    public static bool IsClinician(ClaimsPrincipal user) => user.IsInRole(HrManagementRoles.HrHealthClinical);

    /// <summary>The occupational-health director (D-78-1).</summary>
    public static bool IsDirector(ClaimsPrincipal user) => user.IsInRole(HrManagementRoles.HrHealthDirector);
}
