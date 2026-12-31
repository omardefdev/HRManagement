using System.Security.Claims;
using HRManagement.SharedKernel.Imports;

namespace HRManagement.ServiceDefaults;

/// <summary>Identity fields the server assigns from the authenticated session (SEC-001).</summary>
public static class ServerAssignedIdentity
{
    /// <summary>Actor label for server-side inbound/event handlers with no interactive user.</summary>
    public const string InboundSystemActor = "system:inbound";

    public static string ResolveActorName(ClaimsPrincipal user) =>
        user.Identity?.Name
        ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? user.FindFirstValue("sub")
        ?? "unknown";

    public static Guid? ResolveActorEmployeeId(ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(value, out var id) ? id : null;
    }

    /// <summary>PLAN-82 (P-11): the user and the name his session gives him; none for a session without an id.</summary>
    public static ImportActor? ResolveImportActor(ClaimsPrincipal user)
    {
        if (ResolveActorEmployeeId(user) is not { } id)
            return null;
        var name = (user.FindFirstValue("name") ?? user.FindFirstValue("preferred_username") ?? user.Identity?.Name)?.Trim();
        return new ImportActor(id, name is { Length: > ImportActor.NameMaxLength } ? name[..ImportActor.NameMaxLength] : name);
    }
}
