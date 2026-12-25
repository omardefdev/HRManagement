using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// The module's dashboard. PLAN-79 (P-4): every user of the module sees the administrative counts (insurance cards, accidents); the
/// clinical counts (medical records, periodic checks) are read and shown only to who passes the clinical policy — a count, never a field.
/// </summary>
[OrgScoped]
public class DashboardController(HealthDbContext db, IAuthorizationService authorization) : Controller
{
    public async Task<IActionResult> Index()
    {
        var clinical = (await authorization.AuthorizeAsync(User, HttpContext, HrManagementPolicies.HrHealthClinical)).Succeeded;
        ViewBag.Clinical = clinical;
        if (clinical)
        {
            ViewBag.MedicalRecords = await (await db.MedicalRecords.Where(r => !r.IsCancelled).InOrgScopeAsync(HttpContext, db)).CountAsync();
            ViewBag.PeriodicMedicalChecks = await (await db.PeriodicMedicalChecks.InOrgScopeAsync(HttpContext, db)).CountAsync();
        }

        // PLAN-79 (P-5): a restricted user's counts are his branch's.
        ViewBag.InsuranceCards = await (await db.InsuranceCards.InOrgScopeAsync(HttpContext, db)).CountAsync();
        ViewBag.WorkplaceAccidents = await (await db.WorkplaceAccidents.InOrgScopeAsync(HttpContext, db)).CountAsync();
        return View();
    }
}
