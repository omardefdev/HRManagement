using System.Diagnostics;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HR.Health.Web.Models;

namespace HR.Health.Web.Controllers;

[OrgScopeNotApplicable("PLAN-79 (P-5): the module's root redirects, the privacy and error pages show no record")]
public class HomeController(IAuthorizationService authorization) : Controller
{
    /// <summary>
    /// PLAN-78 (P-6): the module's root. A clinician lands on the recommendations, where he landed before; a user of the module who does
    /// not pass the clinical policy (the director, the non-clinical role) is sent to the module's dashboard.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var clinical = await authorization.AuthorizeAsync(User, HttpContext, HrManagementPolicies.HrHealthClinical);
        return clinical.Succeeded
            ? RedirectToAction("Index", "MedicalRecommendations")
            : RedirectToAction("Index", "Dashboard");
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
