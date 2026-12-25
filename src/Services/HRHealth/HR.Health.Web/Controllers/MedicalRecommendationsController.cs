using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// A single clinician's recommendation. PLAN-78 (P-5, D-TBH-3): it needs an active consent on the employee's record, except by the
/// emergency override — an urgent fitness recommendation («لياقة للعمل») with a reason, saved in the recommendation's save and reviewed
/// by a second clinician within its hours. An issued recommendation keeps its employee and its type: its edit corrects the details only.
/// </summary>
[OrgScoped(typeof(MedicalRecommendation))]
public class MedicalRecommendationsController(
    HealthDbContext db,
    IPublishEndpoint publish,
    TimeProvider clock,
    IConfiguration configuration,
    IAuthorizationService authorization) : Controller
{
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private int ReviewHours => configuration.GetValue(EmergencyOverrideRules.ConfigurationKey, EmergencyOverrideRules.DefaultReviewHours);

    /// <summary>
    /// The module's root. PLAN-78 (P-6): it renders the list for whoever passes the clinical policy, as before (the policy is checked
    /// here, not by an attribute, so that the root answers 200 for them); a user of the module who does not pass it — the director, the
    /// non-clinical role — is sent to the module's dashboard and sees no recommendation.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var clinical = await authorization.AuthorizeAsync(User, HttpContext, HrManagementPolicies.HrHealthClinical);
        if (!clinical.Succeeded)
            return RedirectToAction("Index", "Dashboard");
        var query = await db.MedicalRecommendations.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.IssuedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public IActionResult Create() => View(new MedicalRecommendationInput());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Create(MedicalRecommendationInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);

        var medical = await db.MedicalRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.EmployeeId == employeeId && !r.IsCancelled);
        if (medical is null)
        {
            TempData["Error"] = "لا يوجد ملف طبي نشط للموظف";
            return View(input);
        }

        var now = UtcNow;
        var consented = HealthPrivacyRules.HasActiveConsent(
            medical, await db.MedicalConsents.AsNoTracking().Where(c => c.MedicalRecordId == medical.Id).ToListAsync(), now);
        if (EmergencyOverrideRules.CheckIssue(consented, input.EmergencyOverride, input.RecommendationType, input.OverrideReason) is { } refused)
        {
            TempData["Error"] = refused;
            return View(input);
        }

        var recommendation = new MedicalRecommendation
        {
            EmployeeId = employeeId,
            RecommendationType = input.RecommendationType,
            Details = input.Details,
            IssuedAt = now,
            IssuedBy = HealthActor.Name(User)
        };
        db.MedicalRecommendations.Add(recommendation);
        if (!consented)
        {
            db.EmergencyOverrides.Add(EmergencyOverrideRules.Use(
                recommendation, input.OverrideReason!, HealthActor.Id(User), HealthActor.Name(User), now, ReviewHours));
            SensitiveDataAudit.Log(HttpContext, "HR.Health", "EmergencyOverride", $"RecommendationId={recommendation.Id}");
        }

        await publish.Publish<IMedicalRecommendationIssued>(new
        {
            EmployeeId = recommendation.EmployeeId,
            RecommendationType = recommendation.RecommendationType.ToString(),
            Details = string.Empty,
            IssuedAt = now,
            ReportId = recommendation.ReportId,
            RecommendationEnum = recommendation.RecommendationType.ToString(),
            RecommendationId = recommendation.Id,
            SourceSystem = "HR.Health"
        });
        await db.SaveChangesAsync();
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalRecommendationCreated", $"RecommendationId={recommendation.Id}");

        TempData["Success"] = consented ? "تم حفظ التوصية ونشر الحدث" : "حُفظت التوصية بالتجاوز الطارئ، وتنتظر مراجعة طبيب ثانٍ";
        return RedirectToAction(nameof(Details), new { id = recommendation.Id });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Details(Guid id)
    {
        var rec = await db.MedicalRecommendations.AsNoTracking()
            .Include(r => r.Report)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (rec is null) return NotFound();
        ViewBag.Override = await db.EmergencyOverrides.AsNoTracking().FirstOrDefaultAsync(o => o.RecommendationId == id);
        ViewBag.UtcNow = UtcNow;
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "MedicalRecommendationView", $"RecommendationId={id}");
        return View(rec);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var rec = await db.MedicalRecommendations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (rec is null) return NotFound();
        ViewBag.Recommendation = rec;
        return View(new MedicalRecommendationEditInput { Details = rec.Details });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id, MedicalRecommendationEditInput input)
    {
        var rec = await db.MedicalRecommendations.FirstOrDefaultAsync(r => r.Id == id);
        if (rec is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.Recommendation = rec;
            return View(input);
        }

        rec.Details = input.Details;
        await db.SaveChangesAsync();
        TempData["Success"] = "صُحّحت تفاصيل التوصية";
        return RedirectToAction(nameof(Details), new { id });
    }
}
