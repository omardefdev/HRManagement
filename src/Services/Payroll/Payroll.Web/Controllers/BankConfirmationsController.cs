using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Infrastructure.Imports;

namespace Payroll.Web.Controllers;

/// <summary>What the page of a bank's file shows. <paramref name="NotInFile"/>: the waiting accounts the file does not name, while it can be confirmed.</summary>
public sealed record BankConfirmationPage(ImportBatchPage Batch, int NotInFile);

/// <summary>
/// PLAN-82 (P-7): «تحقق بملف المصرف». A payroll approver uploads the bank's file under its letter's reference, sees what it would verify, and
/// confirms. One person is enough: he is the second one of each account, and those he registered himself stay for somebody else.
/// </summary>
[Authorize(Policy = HrManagementPolicies.PayrollApprove)]
[OrgScopeCentralOnly("PLAN-82 (P-7): a bank's file names the accounts of the whole agency")]
public sealed class BankConfirmationsController(ImportBatches batches, BankFileImport import, IConfiguration configuration)
    : ImportPagesController(batches, configuration, ImportBatchKind.BankConfirmation)
{
    public async Task<IActionResult> Index(ImportBatchFilter filter, CancellationToken ct) => View(await ListAsync(filter, ct));

    public IActionResult Template() =>
        File(PayImportTemplate.BuildBankConfirmation(MaxRows), ExcelTemplateBuilder.ContentType, "قالب تأكيد المصرف.xlsx");

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Upload(IFormFile? file, string? reference, CancellationToken ct) =>
        UploadedAsync(file, (kept, workbook) => import.UploadAsync(kept, workbook, reference, Actor, ct), ct);

    public async Task<IActionResult> Details(Guid id, ImportRowFilter filter, CancellationToken ct)
    {
        if (await PageAsync(id, filter, [ImportRowPart.BankConfirmation], "رقم السطر أو آخر أربع خانات من رقم الحساب", ct) is not { } page)
            return NotFound();
        return View(new BankConfirmationPage(page, page.Batch.Status == ImportBatchStatus.Ready ? await import.CountNotInFileAsync(id, ct) : 0));
    }

    public Task<IActionResult> Refused(Guid id, CancellationToken ct) => RefusedFileAsync(id, ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Confirm(Guid id, CancellationToken ct) => ActAsync(id, async () =>
    {
        var refusal = await Batches.StartApplyingAsync(id, Actor, ct, uploaderMay: true);
        if (refusal is null)
            EmployeeBankAccountHttp.AuditFile(HttpContext, id);
        return refusal;
    }, "بدأ التحقق من الحسابات.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => ActAsync(id,
        () => Batches.CancelAsync(id, Me, ct), "أُلغيت الدفعة، ومُحي محتوى أسطرها. ما جرى التحقق منه قبل الإلغاء باقٍ.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Continue(Guid id, CancellationToken ct) => ActAsync(id,
        () => Batches.ContinueAsync(id, recheck: false, ct), "طُلبت الخطوة من جديد.", ct);
}
