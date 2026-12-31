using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using Auth.Directory.Web.Models;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Directory.Web.Controllers;

/// <summary>PLAN-82 (P-9): «دفعات تزويد الحسابات» — the logins chosen in «المستخدمون», or all its filter found, get their Keycloak users.</summary>
[Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
[OrgScopeCentralOnly("identity lifecycle: the agency's logins and their Keycloak users")]
public class ProvisioningBatchesController(AuthDirectoryDbContext db, IdentityProvisioningBatches batches, LoginDirectory logins) : Controller
{
    public const string UnreadableChoiceMessage = "قيمة في التصفية غير صالحة، فلم يُطلب تزويد أحد. عد إلى «المستخدمون» وصحّحها.";

    public async Task<IActionResult> Index(ProvisioningBatchFilter filter, CancellationToken ct)
    {
        filter.NormalizePaging();
        return View(new ProvisioningBatchListPage(filter, await batches.ListAsync(ModelState.IsValid ? filter : new ProvisioningBatchFilter(), ct)));
    }

    public async Task<IActionResult> Details(Guid id, LoginFilter filter, CancellationToken ct)
    {
        if (await batches.FindAsync(id, ct) is not { } batch)
            return NotFound();
        filter.NormalizePaging();
        var found = (ModelState.IsValid ? await logins.FindAsync(filter, ct) : db.AuthUsers).Where(u => u.IdpProvisioningBatchId == id);
        return View(new ProvisioningBatchPage(batch, filter, await logins.PageAsync(found, filter, ct), await logins.UnitNameAsync(filter.UnitId, ct)));
    }

    /// <summary>How many will be provisioned, before anything starts.</summary>
    public async Task<IActionResult> Create(LoginChoice choice, CancellationToken ct) => await ConfirmAsync(choice, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    public async Task<IActionResult> Start(LoginChoice choice, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await ConfirmAsync(choice, ct);
        var started = await batches.StartAsync(await logins.ChosenAsync(choice, ct), ServerAssignedIdentity.ResolveActorEmployeeId(User), ct);
        if (started.Refusal is not null)
        {
            ModelState.AddModelError(string.Empty, started.Refusal);
            return await ConfirmAsync(choice, ct);
        }

        TempData["Success"] = $"بدأ تزويد {started.Count} حساب. تتحدّث الأرقام في هذه الصفحة كلما أُعيد فتحها.";
        return RedirectToAction(nameof(Details), new { id = started.BatchId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    public async Task<IActionResult> RetryFailed(Guid id, CancellationToken ct)
    {
        var asked = await batches.RetryFailedAsync(id, ServerAssignedIdentity.ResolveActorEmployeeId(User), ct);
        TempData[asked.Refusal is null ? "Success" : "Error"] = asked.Refusal ?? $"أُعيد طلب تزويد {asked.Count} حساب.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> ConfirmAsync(LoginChoice choice, CancellationToken ct)
    {
        // A filter that could not be read finds nobody: «everybody» must never be what is left of it.
        var readable = ModelState.Where(e => e.Key.Length > 0).All(e => e.Value!.Errors.Count == 0);
        if (!readable)
            ModelState.AddModelError(string.Empty, UnreadableChoiceMessage);
        var chosen = await logins.ChosenAsync(readable ? choice : new LoginChoice(), ct);
        return View("Create", new ProvisioningConfirmPage(choice, await chosen.CountAsync(ct),
            await IdentityProvisioningBatches.CountAsync(chosen, ct), await logins.UnitNameAsync(choice.UnitId, ct)));
    }
}
