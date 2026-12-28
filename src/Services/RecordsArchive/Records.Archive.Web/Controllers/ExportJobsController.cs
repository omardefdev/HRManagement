using System.Text.Json;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Exports;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.ExportJobs;
using Records.Archive.Infrastructure.Services;
using Records.Archive.Web.Models;

namespace Records.Archive.Web.Controllers;

/// <summary>PLAN-81 (P-14): «تصدير الجرد» — the user's own exports: their state, a cancel, and the file while it lasts.</summary>
[Authorize(Policy = HrManagementPolicies.ModuleRecordsArchive)]
[Route("export-jobs")]
[OrgScopeNotApplicable("self-service by ownership: the requester's own export job, which records his scope")]
public sealed class ExportJobsController(ArchiveDbContext db, IArchiveExportJobService exportJobs) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int page, CancellationToken ct)
    {
        var jobs = await exportJobs.JobsOf(User).OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id)
            .ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct);
        ViewBag.Classes = await db.DocumentClassifications.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.NameAr, ct);
        return View(new ArchiveExportListPage(jobs, jobs.Items.ToDictionary(j => j.Id, j => JsonSerializer.Deserialize<ArchiveItemFilter>(j.FilterJson) ?? new())));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Status(Guid id, CancellationToken ct) =>
        await exportJobs.JobsOf(User).FirstOrDefaultAsync(j => j.Id == id, ct) is not { } job
            ? NotFound()
            : Ok(new ExportJobStatusDto
            {
                Id = job.Id,
                ExportType = job.ExportType,
                Status = job.Status,
                TotalCount = job.TotalCount,
                ProcessedCount = job.ProcessedCount,
                Error = job.Error,
                ExpiresAt = job.ExpiresAt,
                HasResult = job.Status == ExportJobStatus.Completed && job.ResultFileId.HasValue,
                TemplateCode = job.TemplateCode,
                TemplateVersion = job.TemplateVersion
            });

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost("{id:guid}/cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, bool fromPage, CancellationToken ct)
    {
        const string Ended = "انتهى الطلب قبل إلغائه.";
        if (!await exportJobs.JobsOf(User).AnyAsync(j => j.Id == id, ct))
            return NotFound();
        var cancelled = await exportJobs.CancelAsync(id, User, ct);
        if (!fromPage)
            return cancelled ? Ok(new { cancelled }) : Conflict(Ended);
        TempData[cancelled ? "Success" : "Error"] = cancelled ? "أُلغي الطلب." : Ended;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>The file, for its owner alone; 410 once it has expired or is gone.</summary>
    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        if (await exportJobs.OpenDownloadAsync(id, User, ct) is not { } file)
            return NotFound();
        return file.Content is { } content
            ? File(content, file.ContentType ?? "application/octet-stream", file.FileName ?? "archive-inventory.csv")
            : StatusCode(file.IsReady ? StatusCodes.Status410Gone : StatusCodes.Status409Conflict, file.Refusal);
    }
}
