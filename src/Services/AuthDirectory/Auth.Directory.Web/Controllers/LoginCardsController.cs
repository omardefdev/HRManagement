using Auth.Directory.Infrastructure.Services;
using Auth.Directory.Web.Models;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Directory.Web.Controllers;

/// <summary>
/// PLAN-82 (P-9): «بطاقات الدخول». The passwords are in the answer to <see cref="Issue"/> and nowhere else: the page is not stored, nothing of
/// it goes to a log, a cookie, <c>TempData</c> or an address, and reloading it issues new ones.
/// </summary>
[Authorize(Policy = HrManagementPolicies.AuthDirectoryApprove)]
[OrgScopeCentralOnly("identity lifecycle: the agency's logins and their Keycloak users")]
public class LoginCardsController(LoginDirectory logins, LoginCards cards, IConfiguration configuration) : Controller
{
    public const string NobodyMessage = "اختر في «المستخدمون» الحسابات التي تُطبع بطاقاتها.";

    /// <summary>For whom, and what it does, before any password is set.</summary>
    public async Task<IActionResult> Create(Guid[] loginIds, CancellationToken ct) => await ConfirmAsync(loginIds, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryApprove)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Issue(Guid[] loginIds, CancellationToken ct)
    {
        if (loginIds.Length == 0)
            return await RefuseAsync(NobodyMessage);
        var (issued, refusal) = await cards.IssueAsync(loginIds, User.Identity?.Name ?? User.FindFirst("sub")?.Value ?? "—", ct);
        if (issued is null)
            return await RefuseAsync(refusal!);
        return View("Cards", new LoginCardsPage(issued, configuration["HrGateway:PublicBaseUrl"]?.Trim() is { Length: > 0 } address ? address : null));

        Task<IActionResult> RefuseAsync(string why)
        {
            ModelState.AddModelError(string.Empty, why);
            return ConfirmAsync(loginIds, ct);
        }
    }

    private async Task<IActionResult> ConfirmAsync(Guid[] loginIds, CancellationToken ct)
    {
        var chosen = await logins.ChosenAsync(new LoginChoice { LoginIds = loginIds }, ct);
        return View("Create", new LoginCardsConfirmPage(await logins.DescribeAsync(
            await chosen.OrderBy(u => u.Username).Take(LoginCards.MaxAtOnce).ToListAsync(ct), ct)));
    }
}
