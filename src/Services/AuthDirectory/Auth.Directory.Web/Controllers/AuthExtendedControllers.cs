using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using Auth.Directory.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace Auth.Directory.Web.Controllers;

public class RolesController(AuthDirectoryDbContext db) : Controller
{
    /// <summary>PLAN-82 (P-9): with how many of the agency's people hold each role, and the ones nobody holds.</summary>
    public async Task<IActionResult> Index(RoleFilter filter, [FromServices] RoleHolders holders, CancellationToken ct) =>
        View(await holders.ListAsync(ModelState.IsValid ? filter : new RoleFilter(), ct));

    public IActionResult Create() => View(new Role());

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Role model)
    {
        if (!ModelState.IsValid) return View(model);
        db.Roles.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة الدور";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var role = await db.Roles.FindAsync(id);
        if (role is null) return NotFound();
        return View(role);
    }

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Role model)
    {
        var role = await db.Roles.FindAsync(id);
        if (role is null) return NotFound();

        role.Name = model.Name;
        role.Description = model.Description;
        role.Permissions = model.Permissions;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الدور";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var role = await db.Roles.FindAsync(id);
        if (role is null) return NotFound();

        db.Roles.Remove(role);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم حذف الدور";
        return RedirectToAction(nameof(Index));
    }
}

public class DirectoryEntriesController(AuthDirectoryDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.DirectoryEntries.AsNoTracking().OrderBy(x => x.DisplayName).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new DirectoryEntryInput());

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DirectoryEntryInput input)
    {
        if (!ModelState.IsValid) return View(input);
        db.DirectoryEntries.Add(new DirectoryEntry
        {
            EmployeeId = input.EmployeeId!.Value,
            DisplayName = input.DisplayName!.Trim(),
            PrimaryEmail = input.PrimaryEmail,
            PrimaryPhone = input.PrimaryPhone,
            PrimaryOrgUnitId = input.PrimaryOrgUnitId,
            Status = "Active",
            LastSyncedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة مدخل الدليل";
        return RedirectToAction(nameof(Index));
    }
}

public class DirectorySyncRecordsController(AuthDirectoryDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.DirectorySyncRecords.AsNoTracking().OrderByDescending(x => x.StartedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());
}

public class PermissionPoliciesController(AuthDirectoryDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.PermissionPolicies.AsNoTracking().OrderBy(x => x.Name).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new PermissionPolicy());

    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PermissionPolicy model)
    {
        if (!ModelState.IsValid) return View(model);
        db.PermissionPolicies.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة السياسة";
        return RedirectToAction(nameof(Index));
    }
}
