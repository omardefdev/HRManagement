using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;
using IDCard.Web.Models;
using HRManagement.SharedKernel.ViewModels;

namespace IDCard.Web.Controllers;

public class HomeController(IDCardDbContext db, CardLifecycleService cards) : Controller
{
    /// <summary>
    /// PLAN-77 (D-77-4): the card office's home page — the urgent reports that wait for their revocation, the overdue ones first and marked
    /// «تجاوز المهلة» (past their hours by the clock).
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var open = await db.IssuedCards.AsNoTracking()
            .Where(c => c.UrgentReportedAt != null && (c.Status == CardStatus.Active || c.Status == CardStatus.Lost))
            .OrderBy(c => c.UrgentReportedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        ViewBag.Now = cards.Now();
        return View(open);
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
