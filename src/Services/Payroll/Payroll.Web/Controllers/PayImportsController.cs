using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Infrastructure.Imports;

namespace Payroll.Web.Controllers;

/// <summary>What the page of one batch shows. <paramref name="Grades"/>: what the second person approves, while it waits for him.</summary>
public sealed record PayImportPage(ImportBatchPage Batch, IReadOnlyList<PayImportGrade> Grades, bool IsUploader);

/// <summary>
/// PLAN-82 (P-7): «استيراد الرواتب والحسابات». A payroll processor uploads the file and may cancel it; an approver who is another person applies
/// it. Nobody else of the module sees these pages, and no branch user does.
/// </summary>
[Authorize(Policy = HrManagementPolicies.PayrollImport)]
[OrgScopeCentralOnly("PLAN-82 (P-7): a file brings the salaries and the accounts of the whole agency")]
public sealed class PayImportsController(ImportBatches batches, PayImport import, PayImportTemplate template, IConfiguration configuration)
    : ImportPagesController(batches, configuration, ImportBatchKind.PayAndAccounts)
{
    public const string NothingReady = "لا سطر جاهز للتطبيق: الباقي بانتظار الموظف. أعد الفحص بعد إضافة الموظفين في الموارد البشرية.";

    public async Task<IActionResult> Index(ImportBatchFilter filter, CancellationToken ct) => View(await ListAsync(filter, ct));

    public async Task<IActionResult> Template(CancellationToken ct) =>
        File(await template.BuildPayAsync(MaxRows, ct), ExcelTemplateBuilder.ContentType, "قالب الرواتب والحسابات.xlsx");

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public Task<IActionResult> Upload(IFormFile? file, CancellationToken ct) =>
        UploadedAsync(file, (kept, workbook) => import.UploadAsync(kept, workbook, Actor, ct), ct);

    public async Task<IActionResult> Details(Guid id, ImportRowFilter filter, CancellationToken ct)
    {
        if (await PageAsync(id, filter, [ImportRowPart.Pay, ImportRowPart.Account], "رقم السطر أو آخر أربع خانات من الرقم الوطني", ct) is not { } page)
            return NotFound();
        return View(new PayImportPage(
            page, page.Batch.Status == ImportBatchStatus.Ready ? await import.SummarizeAsync(id, ct) : [], page.Batch.UploadedBy == Me));
    }

    public Task<IActionResult> Refused(Guid id, CancellationToken ct) => RefusedFileAsync(id, ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Apply(Guid id, CancellationToken ct) => ActAsync(id, async () =>
        await Batches.Rows.AnyAsync(r => r.BatchId == id && r.Result == ImportRowResult.New, ct)
            ? await Batches.StartApplyingAsync(id, Actor, ct)
            : NothingReady, "بدأ التطبيق.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => ActAsync(id,
        () => Batches.CancelAsync(id, Me, ct), "أُلغيت الدفعة، ومُحي محتوى أسطرها. ما أُضيف قبل الإلغاء باقٍ.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public Task<IActionResult> Continue(Guid id, CancellationToken ct) => ActAsync(id,
        () => Batches.ContinueAsync(id, recheck: false, ct), "طُلبت الخطوة من جديد.", ct);

    /// <summary>«إعادة الفحص»: after the employees a file waited for were added.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public Task<IActionResult> Recheck(Guid id, CancellationToken ct) => ActAsync(id,
        () => Batches.ContinueAsync(id, recheck: true, ct), "يُفحص الملف من جديد.", ct);
}
