using System.Security.Claims;
using HRManagement.ServiceDefaults;

namespace HR.Training.Web;

/// <summary>
/// PLAN-80 (P-4): the acting user as HR.Training records him — the token's subject, read here only. Who nominated, created, edited,
/// reviewed, graded, enrolled, approved, rejected, revoked or archived is this id; never a posted value and never <see cref="Guid.Empty"/>.
/// </summary>
public static class TrainingActor
{
    public static Guid? Id(ClaimsPrincipal user)
    {
        var id = ServerAssignedIdentity.ResolveActorEmployeeId(user);
        return id is { } g && g != Guid.Empty ? g : null;
    }
}
