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
public class DashboardController(HealthDbContext db, IAuthorizationService authorization) : Controller
{
    public async Task<IActionResult> Index()
    {
        var clinical = (await authorization.AuthorizeAsync(User, HttpContext, HrManagementPolicies.HrHealthClinical)).Succeeded;
        ViewBag.Clinical = clinical;
        if (clinical)
        {
            ViewBag.MedicalRecords = await db.MedicalRecords.CountAsync(r => !r.IsCancelled);
            ViewBag.PeriodicMedicalChecks = await db.PeriodicMedicalChecks.CountAsync();
        }

        ViewBag.InsuranceCards = await db.InsuranceCards.CountAsync();
        ViewBag.WorkplaceAccidents = await db.WorkplaceAccidents.CountAsync();
        return View();
    }
}
