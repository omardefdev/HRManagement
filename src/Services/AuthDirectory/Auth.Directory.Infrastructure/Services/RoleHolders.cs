using System.ComponentModel.DataAnnotations;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Services;

public sealed class RoleFilter : SearchFilterBase
{
    [Display(Name = "بلا حامل")]
    public bool Unheld { get; set; }
}

/// <summary>A role and how many of the agency's people hold it. <see cref="Role"/> is none for a role of the system the directory has no row for.</summary>
public sealed record RoleLine(string Name, Role? Role, int Holders);

/// <summary><see cref="FromKeycloak"/>: the numbers are the realm's; otherwise they are the directory's own, and <see cref="Problem"/> says why when the realm did not answer.</summary>
public sealed record RoleListPage(RoleFilter Filter, PaginatedList<RoleLine> Roles, bool FromKeycloak, string? Problem);

/// <summary>
/// PLAN-82 (P-9): «الأدوار» with the number of people who hold each, so that an agency sees at its first setup which duty nobody has. The
/// roles are the directory's and the system's own list; the realm holds every agency's people, so only this agency's logins are counted.
/// </summary>
public sealed class RoleHolders(AuthDirectoryDbContext db, IKeycloakUserProvisioningService keycloak, IConfiguration configuration)
{
    public async Task<RoleListPage> ListAsync(RoleFilter filter, CancellationToken ct)
    {
        filter.NormalizePaging();
        var rows = (await db.Roles.AsNoTracking().OrderBy(r => r.CreatedAt).ToListAsync(ct))
            .GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var names = rows.Keys.Union(HrManagementRoles.All.Where(r => r != HrManagementRoles.PlatformAdmin), StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.Ordinal).ToList();

        var (held, problem) = DirectorySyncSettings.Enabled(configuration) ? await FromRealmAsync(names, ct) : (null, null);
        var fromKeycloak = held is not null;
        held ??= await db.UserRoles.AsNoTracking().Where(r => r.AuthUser.IsActive).GroupBy(r => r.Role.Name)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, StringComparer.OrdinalIgnoreCase, ct);

        var term = filter.SearchTerm?.Trim();
        var lines = names.Select(n => new RoleLine(n, rows.GetValueOrDefault(n), held.GetValueOrDefault(n)))
            .Where(l => string.IsNullOrEmpty(term) || l.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || l.Role?.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)
            .Where(l => !filter.Unheld || l.Holders == 0)
            .ToList();
        return new RoleListPage(filter,
            new PaginatedList<RoleLine>([.. lines.Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)], lines.Count, filter.Page, filter.PageSize),
            fromKeycloak, problem);
    }

    private async Task<(Dictionary<string, int>? Held, string? Problem)> FromRealmAsync(IReadOnlyList<string> names, CancellationToken ct)
    {
        var people = (await db.AuthUsers.AsNoTracking().Where(u => u.IsActive && u.KeycloakUserId != null).Select(u => u.KeycloakUserId!).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var held = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var holders = await keycloak.ListRealmRoleUserIdsAsync(name, ct);
            if (holders.Result.Outcome != KeycloakOutcome.Succeeded)
                return (null, holders.Result.Detail);
            held[name] = (holders.Value ?? []).Count(people.Contains);
        }

        return (held, null);
    }
}
