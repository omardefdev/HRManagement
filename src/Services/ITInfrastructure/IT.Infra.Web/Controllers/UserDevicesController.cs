using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using IT.Infra.Web.Models;
using Microsoft.AspNetCore.Authorization;
using IT.Infrastructure.Domain.Entities;
using IT.Infrastructure.Domain.Enums;
using IT.Infra.Infrastructure.Data;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IT.Infra.Web.Controllers;

public class UserDevicesController(ITInfraDbContext db, ICodeGenerationClient codeClient, MassTransit.IPublishEndpoint publish) : Controller
{
    public const string ReturnEvidenceRequiredMessage = "مرجع دليل الاستلام مطلوب لاستلام جهاز من موظف منفصل.";
    public const string NotPendingSeparationMessage = "هذا الجهاز غير معلّق بفصل.";
    public const string PendingSeparationEditMessage = "الجهاز معلّق بفصل: يُستلم من الموظف المنفصل بإجراء «استلام من موظف منفصل» مع مرجع الدليل.";

    public async Task<IActionResult> Index() =>
        View(await db.UserDevices.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.UserDevices.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new UserDeviceInput { Status = DeviceStatus.InUse });

    [Authorize(Policy = HrManagementPolicies.ItInfraWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserDeviceInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var (tagOk, tag, tagError) = await CodeGenerationGateway.GenerateOrErrorAsync(
            codeClient, CodeGenerationRequests.ItAssetTag());
        if (!tagOk)
        {
            ModelState.AddModelError(string.Empty, tagError!);
            return View(input);
        }

        // PLAN-62: a device's clearance mark and its return evidence are set by the separation and by ReturnFromLeaver only.
        db.UserDevices.Add(new UserDevice
        {
            AssetTag = tag!,
            AssignedTo = input.AssignedTo,
            DeviceType = input.DeviceType,
            SerialNumber = input.SerialNumber,
            Status = input.Status
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الجهاز";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.UserDevices.FindAsync(id);
        if (e is null) return NotFound();
        ViewBag.AssetTag = e.AssetTag;
        return View(new UserDeviceInput { AssignedTo = e.AssignedTo, DeviceType = e.DeviceType, SerialNumber = e.SerialNumber, Status = e.Status });
    }

    [Authorize(Policy = HrManagementPolicies.ItInfraWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, UserDeviceInput input)
    {
        var e = await db.UserDevices.FindAsync(id);
        if (e is null) return NotFound();
        // PLAN-62 (§3, rule 1): a device a separation holds leaves its leaver only through ReturnFromLeaver, with its evidence (which closes
        // its clearance item); the edit screen keeps it assigned.
        if (e.PendingSeparationRecordId is not null && e.AssignedTo != input.AssignedTo)
        {
            TempData["Error"] = PendingSeparationEditMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-85 (D-85-3): the device of a person who has left is edited, and he stays its holder until it is received from him.
        this.KeepPicked(input, i => i.AssignedTo, e.AssignedTo);
        if (!ModelState.IsValid)
        {
            ViewBag.AssetTag = e.AssetTag;
            return View(input);
        }

        // AssetTag immutable (COD-001)
        e.AssignedTo = input.AssignedTo;
        e.DeviceType = input.DeviceType;
        e.SerialNumber = input.SerialNumber;
        e.Status = input.Status;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-62 (§3, P-8): IT receives a device from a leaver — it is detached (<c>AssignedTo</c> cleared), its mark cleared, and its
    /// clearance item closed <c>Returned</c> with the evidence reference, which is required. Only a device a separation holds.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ItInfraWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnFromLeaver(Guid id, string? returnEvidenceRef)
    {
        var device = await db.UserDevices.FirstOrDefaultAsync(x => x.Id == id, HttpContext.RequestAborted);
        if (device is null) return NotFound();
        if (device.PendingSeparationRecordId is not Guid separationRecordId || device.AssignedTo is not Guid employeeId)
        {
            TempData["Error"] = NotPendingSeparationMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var evidence = returnEvidenceRef?.Trim();
        if (string.IsNullOrEmpty(evidence) || evidence.Length > 256)
        {
            TempData["Error"] = ReturnEvidenceRequiredMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        device.ReturnEvidenceRef = evidence;
        device.AssignedTo = null;
        device.PendingSeparationRecordId = null;
        var closedBy = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value, out var u)
            ? u
            : (Guid?)null;
        await IT.Infra.Infrastructure.Consumers.SeparationClearanceReporting.PublishClosedAsync(
            publish, device, separationRecordId, employeeId, HRManagement.MessageContracts.Events.SeparationClearanceResolutions.Returned, evidence, closedBy,
            device.TenantId == Guid.Empty ? null : device.TenantId, HttpContext.RequestAborted);
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        TempData["Success"] = "تم استلام الجهاز من الموظف المنفصل";
        return RedirectToAction(nameof(Details), new { id });
    }
}
