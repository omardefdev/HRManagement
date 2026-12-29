using System.Diagnostics;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;
using Records.Archive.Web.Models;

namespace Records.Archive.Web.Controllers;

[OrgScopeNotApplicable("PLAN-81 (P-11): the module's root, the privacy and error pages show no record")]
public class HomeController : Controller
{
    public IActionResult Index()
    {
        return View();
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
