using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>PLAN-82 (P-10, D-82-3): an employee's service regime is proposed by one person here and decided by another.</summary>
[Authorize(Policy = HrManagementPolicies.HrCoreReadOnly)]
[OrgScoped(typeof(EmployeeRegimeClassificationRequest))]
public sealed class ServiceRegimeRequestsController(HRCoreDbContext db, ServiceRegimeRequests requests, ServiceRegimeValidator regimes) : Controller
{
    public const string TooManyWithRegimeMessage = "تغيير نظام قائم يُطلب لموظف واحد في كل مرة.";

    public async Task<IActionResult> Index(RegimeRequestFilter filter, CancellationToken ct)
    {
        filter.NormalizePaging();
        var reach = await EmployeesInReachAsync();
        var query = db.EmployeeRegimeClassificationRequests.AsNoTracking().Include(r => r.Employee)
            .Where(r => r.Status == filter.Status && reach.Any(e => e.Id == r.EmployeeId));
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim();
            query = query.Where(r => r.Employee!.FullName.Contains(term) || r.DecisionReference.Contains(term));
        }

        // The oldest that wait come first; of the decided, the last ones.
        query = filter.Status == RegimeRequestStatus.Pending
            ? query.OrderBy(r => r.RequestedAt).ThenBy(r => r.Id)
            : query.OrderByDescending(r => r.DecidedAt).ThenBy(r => r.Id);
        return View(new RegimeRequestListPage(filter, await query.ToPaginatedListAsync(filter.Page, filter.PageSize, ct)));
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public Task<IActionResult> Create(
        [NotOrgScopeKey("the action reads the employees in the caller's reach only; one outside it is not found")] List<Guid> employeeIds,
        CancellationToken ct) =>
        FormAsync(new RegimeProposalInput { EmployeeIds = employeeIds }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Create(RegimeProposalInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await FormAsync(input, ct);
        var reachable = (await EmployeesAsync(input.EmployeeIds, ct)).Select(e => e.Id).ToList();
        if (reachable.Count != input.EmployeeIds.Distinct().Count())
            return NotFound();
        if (await requests.ProposeAsync(reachable, input.ToProposal(), ServerAssignedIdentity.ResolveActorEmployeeId(User), ct) is { } refusal)
        {
            ModelState.AddModelError(string.Empty, refusal);
            return await FormAsync(input, ct);
        }

        TempData["Success"] = "سُجّل الاقتراح، وهو بانتظار اعتماد شخص آخر.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public Task<IActionResult> Approve(Guid id, CancellationToken ct) => DecideAsync(id, approve: true, note: null, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public Task<IActionResult> Return(Guid id, string? note, CancellationToken ct) => DecideAsync(id, approve: false, note, ct);

    private async Task<IActionResult> DecideAsync(Guid id, bool approve, string? note, CancellationToken ct)
    {
        var reach = await EmployeesInReachAsync();
        if (!await db.EmployeeRegimeClassificationRequests.AnyAsync(r => r.Id == id && reach.Any(e => e.Id == r.EmployeeId), ct))
            return NotFound();
        var refusal = note?.Length > EmployeeRegimeClassificationRequest.TextMaxLength
            ? "السبب أطول من 500 حرف."
            : await requests.DecideAsync(id, approve, note, ServerAssignedIdentity.ResolveActorEmployeeId(User), ct);
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? (approve ? "اعتُمد نظام الخدمة." : "أُعيد الطلب إلى مقترحه.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> FormAsync(RegimeProposalInput input, CancellationToken ct)
    {
        var employees = await EmployeesAsync(input.EmployeeIds, ct);
        if (employees.Count == 0)
        {
            TempData["Error"] = ServiceRegimeRequests.NoEmployeeMessage;
            return RedirectToAction(nameof(Index), "ServiceRegimeExceptions");
        }

        if (employees.Count > 1 && employees.Any(e => e.RegimeId is not null))
        {
            TempData["Error"] = TooManyWithRegimeMessage;
            return RedirectToAction(nameof(Index), "ServiceRegimeExceptions");
        }

        var assignable = await regimes.AssignableAsync(ct);
        IReadOnlyList<SelectListItem> choices = employees is [{ RegimeId: { } present }]
            ? [.. from change in ServiceRegimeTransitionRules.GetAllowedTransitions()
                  where string.Equals(change.From, present, StringComparison.OrdinalIgnoreCase)
                  join regime in assignable on change.To equals regime.Id
                  select new SelectListItem($"{regime.Name} — {ServiceRegimeTransitionRules.ConditionName(change.Condition)}", $"{change.To}|{change.Condition}")]
            : [.. assignable.Select(r => new SelectListItem(r.Name, r.Id))];
        return View(nameof(Create), new RegimeProposalPage(input, employees, choices));
    }

    private async Task<IReadOnlyList<RegimeProposalEmployee>> EmployeesAsync(List<Guid> ids, CancellationToken ct)
    {
        var chosen = ids.Distinct().Take(ServiceRegimeRequests.MaxEmployees).ToList();
        var employees = await (await EmployeesInReachAsync()).Where(e => chosen.Contains(e.Id)).OrderBy(e => e.FullName)
            .Select(e => new { e.Id, e.FullName, Unit = e.PrimaryOrgUnit!.NameAr, Records = e.EmploymentRecords.Where(r => r.EndDate == null).ToList() })
            .ToListAsync(ct);
        return [.. employees.Select(e => new RegimeProposalEmployee(e.Id, e.FullName, e.Unit, ServiceRegimeRequests.OpenRecord(e.Records)?.LegalRegimeId))];
    }

    /// <summary>The employees this person may read: those of the units and of the cadre that are theirs.</summary>
    private async Task<IQueryable<Employee>> EmployeesInReachAsync()
    {
        var employees = await db.Employees.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return HrCadreVisibility.GetRestrictedCadre(User) is { } cadre ? employees.Where(e => e.Cadre == cadre) : employees;
    }
}
