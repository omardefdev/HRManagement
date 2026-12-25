using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Web.Controllers;

/// <summary>
/// PLAN-80 (P-8): the register's pages for the module's users — the list of certificates and one certificate with its code and its public
/// address (root-relative) — and the revocation, the approver's act with a required reason. A revoked certificate stays revoked.
/// </summary>
[OrgScopeCentralOnly("the certificates' register and their revocation are the central training unit's (D-TBH-10); HR.Training has no branch scope yet (IAM-H)")]
public class TrainingCertificatesController(TrainingDbContext db) : Controller
{
    public const string RevocationReasonRequired = "سبب إلغاء الشهادة مطلوب";
    public const string AlreadyRevoked = "الشهادة ملغاة من قبل";

    /// <summary>The public page's root-relative address for a code (P-9).</summary>
    public static string PublicPath(string code) => $"/verify/training/{CertificateCode.Format(code)}";

    public async Task<IActionResult> Index() =>
        View(await db.TrainingCertificates.AsNoTracking()
            .OrderByDescending(c => c.IssuedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var certificate = await db.TrainingCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        return certificate is null ? NotFound() : View(certificate);
    }

    [Authorize(Policy = HrManagementPolicies.HrTrainingApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid id, string? reason)
    {
        var certificate = await db.TrainingCertificates.FirstOrDefaultAsync(c => c.Id == id);
        if (certificate is null) return NotFound();
        if (certificate.Status == CertificateStatus.Revoked)
        {
            TempData["Error"] = AlreadyRevoked;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = RevocationReasonRequired;
            return RedirectToAction(nameof(Details), new { id });
        }
        var actor = TrainingActor.Id(User);
        if (actor is null) return Forbid();

        var trimmed = reason.Trim();
        certificate.Status = CertificateStatus.Revoked;
        certificate.RevokedBy = actor;
        certificate.RevokedAt = DateTime.UtcNow;
        certificate.RevocationReason = trimmed.Length > 1000 ? trimmed[..1000] : trimmed;
        await db.SaveChangesAsync();
        TempData["Success"] = "أُلغيت الشهادة";
        return RedirectToAction(nameof(Details), new { id });
    }
}
