using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>PLAN-82 (P-9): what «المستخدمون», a batch's page and the interface of the batches filter the logins by.</summary>
public class LoginFilter : SearchFilterBase
{
    [Display(Name = "الوحدة وما تحتها")]
    public Guid? UnitId { get; set; }

    [Display(Name = "حالة التزويد")]
    public LoginProvisioningState? State { get; set; }

    [Display(Name = "الدور")]
    public Guid? RoleId { get; set; }

    [Display(Name = "نشط")]
    public bool? Active { get; set; }
}

/// <summary>The logins an act is asked for: the ones named, or, with <see cref="All"/>, whatever the filter finds.</summary>
public sealed class LoginChoice : LoginFilter
{
    public Guid[] LoginIds { get; set; } = [];

    public bool All { get; set; }
}

/// <summary>A login as the lists show it: its person's name and unit are the directory's.</summary>
public sealed record LoginLine(AuthUser Login, string? PersonName, string? UnitName)
{
    public bool CanProvision => LoginDirectory.CanProvision(Login);
}

public sealed class LoginDirectory(AuthDirectoryDbContext db)
{
    /// <summary>What a batch takes: a login of an employee, deferred or failed, active and not cut off.</summary>
    public static readonly Expression<Func<AuthUser, bool>> Provisionable = u =>
        (u.IdpProvisioningStatus == IdpProvisioningStatuses.Deferred || u.IdpProvisioningStatus == IdpProvisioningStatuses.Failed)
        && u.EmployeeId != null && u.IsActive && u.IdpDisabledAt == null && u.IdpDisabledBySeparationId == null;

    private static readonly Func<AuthUser, bool> IsProvisionable = Provisionable.Compile();

    public static bool CanProvision(AuthUser login) => IsProvisionable(login);

    /// <summary>The logins <paramref name="filter"/> finds. A person's unit is his directory entry's; the login's own, before he has one.</summary>
    public async Task<IQueryable<AuthUser>> FindAsync(LoginFilter filter, CancellationToken ct)
    {
        var logins = db.AuthUsers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim();
            var name = term.ToLowerInvariant();
            logins = logins.Where(u => u.Username.ToLower().Contains(name)
                || db.DirectoryEntries.Any(e => e.EmployeeId == u.EmployeeId && e.DisplayName.Contains(term)));
        }

        if (filter.UnitId is Guid unit)
        {
            var units = (await OrgScopeResolver.GetAllowedForRootAsync(unit, db.OrgUnitSnapshots, ct)).AllowedOrgUnitIds.ToArray();
            logins = logins.Where(u =>
                db.DirectoryEntries.Any(e => e.EmployeeId == u.EmployeeId && e.PrimaryOrgUnitId != null && units.Contains(e.PrimaryOrgUnitId.Value))
                || (u.ScopeOrgUnitId != null && units.Contains(u.ScopeOrgUnitId.Value) && !db.DirectoryEntries.Any(e => e.EmployeeId == u.EmployeeId)));
        }

        if (filter.State is { } state)
        {
            var status = state == LoginProvisioningState.None ? null : state.ToString();
            logins = logins.Where(u => u.IdpProvisioningStatus == status);
        }

        if (filter.RoleId is Guid role)
            logins = logins.Where(u => u.UserRoles.Any(r => r.RoleId == role));
        if (filter.Active is bool active)
            logins = logins.Where(u => u.IsActive == active);
        return logins;
    }

    public async Task<IQueryable<AuthUser>> ChosenAsync(LoginChoice choice, CancellationToken ct)
    {
        if (choice.All)
            return await FindAsync(choice, ct);
        var ids = choice.LoginIds;
        return db.AuthUsers.AsNoTracking().Where(u => ids.Contains(u.Id));
    }

    public async Task<PaginatedList<LoginLine>> PageAsync(IQueryable<AuthUser> logins, SearchFilterBase filter, CancellationToken ct)
    {
        var page = await logins.OrderBy(u => u.Username).ThenBy(u => u.Id).ToPaginatedListAsync(filter, ct);
        return new PaginatedList<LoginLine>(await DescribeAsync(page.Items, ct), page.TotalCount, page.PageIndex, page.PageSize);
    }

    public async Task<string?> UnitNameAsync(Guid? unit, CancellationToken ct) =>
        unit is null ? null : await db.OrgUnitSnapshots.AsNoTracking().Where(u => u.Id == unit).Select(u => u.NameAr).FirstOrDefaultAsync(ct);

    /// <summary>The logins with their people's names and units, read in two queries.</summary>
    public async Task<IReadOnlyList<LoginLine>> DescribeAsync(IReadOnlyList<AuthUser> logins, CancellationToken ct)
    {
        var employees = logins.Where(u => u.EmployeeId != null).Select(u => u.EmployeeId!.Value).Distinct().ToArray();
        var entries = (await db.DirectoryEntries.AsNoTracking().Where(e => employees.Contains(e.EmployeeId))
                .OrderBy(e => e.CreatedAt).Select(e => new { e.EmployeeId, e.DisplayName, e.PrimaryOrgUnitId }).ToListAsync(ct))
            .GroupBy(e => e.EmployeeId).ToDictionary(g => g.Key, g => g.First());
        var rows = logins.Select(login =>
        {
            var entry = login.EmployeeId is Guid employee ? entries.GetValueOrDefault(employee) : null;
            return (Login: login, Name: entry?.DisplayName, Unit: entry is null ? login.ScopeOrgUnitId : entry.PrimaryOrgUnitId);
        }).ToList();
        var ids = rows.Where(r => r.Unit != null).Select(r => r.Unit!.Value).Distinct().ToArray();
        var units = await db.OrgUnitSnapshots.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.NameAr, ct);
        return [.. rows.Select(r => new LoginLine(r.Login, r.Name, r.Unit is Guid unit ? units.GetValueOrDefault(unit) : null))];
    }
}
