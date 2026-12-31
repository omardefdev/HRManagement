using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Payroll.Web.Controllers;

/// <summary>PLAN-82 (P-7): what the two pages of Payroll's files share — the reading of an upload, a batch of their own kind, and the answer to an act.</summary>
public abstract class ImportPagesController(ImportBatches batches, IConfiguration configuration, ImportBatchKind kind) : Controller
{
    protected ImportBatches Batches { get; } = batches;

    protected int MaxRows => configuration.GetValue("Import:MaxRows", ExcelSheetReader.DefaultMaxRows);

    protected Guid? Me => ServerAssignedIdentity.ResolveActorEmployeeId(User);

    protected ImportActor? Actor => ServerAssignedIdentity.ResolveImportActor(User);

    protected async Task<ImportBatchListPage> ListAsync(ImportBatchFilter filter, CancellationToken ct)
    {
        await Batches.EndForgottenAsync(kind, ct);
        filter.NormalizePaging();
        return new ImportBatchListPage(filter, await Batches.ListAsync([kind], ModelState.IsValid ? filter : new ImportBatchFilter(), ct));
    }

    protected async Task<IActionResult> UploadedAsync(
        IFormFile? file, Func<ImportFile, ExcelReadResult, Task<ImportUpload>> upload, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            TempData["Error"] = "اختر ملفاً فيه أسطر.";
            return RedirectToAction("Index");
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var content = buffer.ToArray();
        await Batches.EndForgottenAsync(kind, ct);
        var uploaded = await upload(ImportFile.Of(file.FileName, content), ExcelSheetReader.Read(content, AgencySheets.All, MaxRows));
        if (uploaded.Batch is not { } batch)
        {
            TempData["Error"] = uploaded.Refusal;
            return RedirectToAction("Index");
        }

        TempData["Success"] = uploaded.CancelledNumber is { } cancelled
            ? $"رُفع الملف في الدفعة رقم {batch.Number}، ويُفحص الآن. أُلغيت الدفعة رقم {cancelled} التي لم تُطبَّق."
            : $"رُفع الملف في الدفعة رقم {batch.Number}، ويُفحص الآن.";
        return RedirectToAction("Details", new { id = batch.Id });
    }

    protected async Task<ImportBatchPage?> PageAsync(
        Guid id, ImportRowFilter filter, IReadOnlyList<ImportRowPart> parts, string searchHint, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not { } batch)
            return null;
        filter.NormalizePaging();
        var rows = await Batches.RowsAsync(id, ModelState.IsValid ? filter : new ImportRowFilter(), ct);
        return new ImportBatchPage(
            new ImportBatchLine(batch, await Batches.TotalsAsync(id, ct)), new ImportRowsPage(filter, rows, parts, searchHint));
    }

    /// <summary>«تنزيل المرفوض»: the refused rows with their reasons. Nothing of what the rows held.</summary>
    protected async Task<IActionResult> RefusedFileAsync(Guid id, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not { } batch)
            return NotFound();
        var refused = await Batches.Rows.AsNoTracking().Where(r => r.BatchId == id && r.Result == ImportRowResult.Refused)
            .OrderBy(r => r.Number).ThenBy(r => r.Part).ToListAsync(ct);
        return File(ImportRefusedSheet.Build(refused), ExcelTemplateBuilder.ContentType, $"المرفوض من الدفعة {batch.Number}.xlsx");
    }

    /// <summary>An act on a batch of this page's kind, and the page of the batch again.</summary>
    protected async Task<IActionResult> ActAsync(Guid id, Func<Task<string?>> act, string done, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is null)
            return NotFound();
        var refusal = await act();
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? done;
        return RedirectToAction("Details", new { id });
    }

    protected Task<ImportBatch?> FindAsync(Guid id, CancellationToken ct) =>
        Batches.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.Kind == kind, ct);
}
