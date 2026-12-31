using HR.Core.Infrastructure.Imports;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>What the page of one batch shows. <paramref name="Summary"/>: what the second person approves, while it waits for him.</summary>
public sealed record AgencyImportPage(ImportBatchPage Batch, AgencyImportSummary? Summary, bool IsUploader);

/// <summary>
/// PLAN-82 (P-5, P-6): an agency's units and employees from Excel. A writer uploads the file and may cancel it; the check names every faulty
/// row; a second person — never the one who uploaded — applies it. The pages are for these two alone: whoever reads HR.Core without writing or
/// approving gets no import.
/// </summary>
[OrgScopeCentralOnly("PLAN-82 (P-5): a file brings the units and the employees of the whole agency")]
public class DataImportController(ImportBatches batches, AgencyImport import, AgencyImportTemplate template, IConfiguration configuration) : Controller
{
    private static readonly ImportBatchKind[] Kinds = [ImportBatchKind.UnitsAndEmployees];

    private int MaxRows => configuration.GetValue("Import:MaxRows", ExcelSheetReader.DefaultMaxRows);

    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public async Task<IActionResult> Index(ImportBatchFilter filter, CancellationToken ct)
    {
        await batches.EndForgottenAsync(ImportBatchKind.UnitsAndEmployees, ct);
        filter.NormalizePaging();
        return View(new ImportBatchListPage(filter, await batches.ListAsync(Kinds, ModelState.IsValid ? filter : new ImportBatchFilter(), ct)));
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public async Task<IActionResult> Template(CancellationToken ct)
    {
        try
        {
            return File(await template.BuildAsync(MaxRows, ct), ExcelTemplateBuilder.ContentType, "قالب الوحدات والموظفين.xlsx");
        }
        catch (PayrollNotAnsweringException)
        {
            TempData["Error"] = AgencyImportTemplate.PayrollSilent;
            return RedirectToAction(nameof(Index));
        }
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            TempData["Error"] = "اختر ملفاً فيه أسطر.";
            return RedirectToAction(nameof(Index));
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var content = buffer.ToArray();
        await batches.EndForgottenAsync(ImportBatchKind.UnitsAndEmployees, ct);
        var upload = await import.UploadAsync(
            ImportFile.Of(file.FileName, content), ExcelSheetReader.Read(content, AgencySheets.All, MaxRows),
            ServerAssignedIdentity.ResolveActorEmployeeId(User), ct);
        if (upload.Batch is not { } batch)
        {
            TempData["Error"] = upload.Refusal;
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = upload.CancelledNumber is { } cancelled
            ? $"رُفع الملف في الدفعة رقم {batch.Number}، ويُفحص الآن. أُلغيت الدفعة رقم {cancelled} التي لم تُطبَّق."
            : $"رُفع الملف في الدفعة رقم {batch.Number}، ويُفحص الآن.";
        return RedirectToAction(nameof(Details), new { id = batch.Id });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public async Task<IActionResult> Details(Guid id, ImportRowFilter filter, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not { } batch)
            return NotFound();
        filter.NormalizePaging();
        var rows = await batches.RowsAsync(id, ModelState.IsValid ? filter : new ImportRowFilter(), ct);
        var page = new ImportBatchPage(
            new ImportBatchLine(batch, await batches.TotalsAsync(id, ct)),
            new ImportRowsPage(filter, rows, [ImportRowPart.Units, ImportRowPart.Employees], "رقم السطر أو رمز الوحدة أو آخر أربع خانات"));
        return View(new AgencyImportPage(
            page,
            batch.Status == ImportBatchStatus.Ready ? await import.SummarizeAsync(id, ct) : null,
            batch.UploadedBy == ServerAssignedIdentity.ResolveActorEmployeeId(User)));
    }

    /// <summary>«تنزيل المرفوض»: the refused rows with their reasons. Nothing of what the rows held.</summary>
    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public async Task<IActionResult> Refused(Guid id, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not { } batch)
            return NotFound();
        var refused = await batches.Rows.AsNoTracking().Where(r => r.BatchId == id && r.Result == ImportRowResult.Refused)
            .OrderBy(r => r.Part).ThenBy(r => r.Number).ToListAsync(ct);
        return File(ImportRefusedSheet.Build(refused), ExcelTemplateBuilder.ContentType, $"المرفوض من الدفعة {batch.Number}.xlsx");
    }

    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Apply(Guid id, CancellationToken ct) => await ActAsync(id,
        await batches.StartApplyingAsync(id, ServerAssignedIdentity.ResolveActorEmployeeId(User), ct), "بدأ التطبيق.", ct);

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) => await ActAsync(id,
        await batches.CancelAsync(id, ServerAssignedIdentity.ResolveActorEmployeeId(User), ct), "أُلغيت الدفعة، ومُحي محتوى أسطرها. ما أُضيف قبل الإلغاء باقٍ.", ct);

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Continue(Guid id, CancellationToken ct) => await ActAsync(id,
        await batches.ContinueAsync(id, recheck: false, ct), "طُلبت الخطوة من جديد.", ct);

    private Task<ImportBatch?> FindAsync(Guid id, CancellationToken ct) =>
        batches.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.Kind == ImportBatchKind.UnitsAndEmployees, ct);

    private async Task<IActionResult> ActAsync(Guid id, string? refusal, string done, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is null)
            return NotFound();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? done;
        return RedirectToAction(nameof(Details), new { id });
    }
}
