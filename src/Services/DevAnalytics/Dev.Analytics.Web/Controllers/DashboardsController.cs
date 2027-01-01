using System.Security.Claims;
using Dev.Analytics.Web.Models;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Dev.Analytics.Domain.Entities;
using Dev.Analytics.Infrastructure.Data;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dev.Analytics.Web.Controllers;

public class DashboardsController(AnalyticsDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var dashboards = await db.Dashboards.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        var kpis = await db.KPIs.AsNoTracking().OrderBy(x => x.Code).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        var jobs = await db.ETLJobs.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        // HCM-032 (PLAN-32): «التوظيف» — requisitions closed in the last 12 months, small cells suppressed.
        var since = DateTime.UtcNow.AddMonths(-12);
        var facts = await db.RecruitmentRequisitionFacts.AsNoTracking()
            .Where(f => f.ClosedAt >= since)
            .OrderByDescending(f => f.ClosedAt)
            .Take(SearchFilterBase.MaxExportRows)
            .ToListAsync();
        var recruitment = Dev.Analytics.Domain.Services.RecruitmentFactRules.BuildCard(facts);
        // The view's model names the lists as read-only ones, and a tuple of lists is not a tuple of those.
        (IReadOnlyList<Dashboard>, IReadOnlyList<KPI>, IReadOnlyList<ETLJob>, Dev.Analytics.Domain.Services.RecruitmentCard) page = (dashboards, kpis, jobs, recruitment);
        return View(page);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.Dashboards.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new DashboardInput());

    [Authorize(Policy = HrManagementPolicies.DevAnalyticsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DashboardInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        db.Dashboards.Add(new Dashboard
        {
            Id = Guid.NewGuid(),
            Name = input.Name!.Trim(),
            Widgets = input.Widgets,
            OwnerId = Guid.TryParse(userId, out var owner) ? owner : null
        });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.Dashboards.FindAsync(id);
        if (e is null) return NotFound();
        ViewBag.OwnerId = e.OwnerId;
        return View(new DashboardInput { Name = e.Name, Widgets = e.Widgets });
    }

    [Authorize(Policy = HrManagementPolicies.DevAnalyticsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DashboardInput input)
    {
        var e = await db.Dashboards.FindAsync(id);
        if (e is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.OwnerId = e.OwnerId;
            return View(input);
        }

        e.Name = input.Name!.Trim();
        e.Widgets = input.Widgets;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }
}
