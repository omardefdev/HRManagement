using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[ApiController]
[Route("api/process-interventions")]
[OrgScopeCentralOnly("saga repair: the agency's process interventions")]
public class ProcessInterventionsController(
    ContractsDbContext db,
    IPublishEndpoint publish,
    HR.Contracts.Application.Abstractions.IContractsRepository repository) : ControllerBase
{
    /// <summary>PLAN-63 (P-4): an intervention opened after the record completed (HR.Core refused the status) is a person's to fix.</summary>
    public const string PostCompletionNoResumeMessage =
        "تدخل ما بعد الاكتمال: لا يُستأنف ولا يُلغى — تُعالج الحالة في HR.Core ثم يُغلق التدخل بزر الإغلاق.";

    /// <summary>PLAN-60: the token the two POSTs validate (they now write a separation record's status, or refuse it).</summary>
    [HttpGet("antiforgery")]
    public HRManagement.ServiceDefaults.Messaging.MessagingRepairAntiforgery Antiforgery(
        [FromServices] Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
        HRManagement.ServiceDefaults.Messaging.MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<object>>> List(
        [FromQuery] string? sagaType = null,
        [FromQuery] string status = ProcessInterventionStatuses.Open,
        CancellationToken ct = default)
    {
        var q = db.ProcessInterventions.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(sagaType))
            q = q.Where(i => i.SagaType == sagaType);
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(i => i.Status == status);

        var items = await q.OrderByDescending(i => i.CreatedAt).Take(SearchFilterBase.MaxPageSize)
            .Select(i => new
            {
                i.Id,
                i.SagaType,
                i.CorrelationId,
                i.Reason,
                i.FailedParty,
                i.Status,
                i.CreatedAt,
                i.ResolvedAt
            })
            .ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<object>> Get(Guid id, CancellationToken ct)
    {
        var item = await db.ProcessInterventions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost("{id:guid}/resume")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resume(Guid id, CancellationToken ct)
    {
        var item = await db.ProcessInterventions.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound();
        if (item.Status != ProcessInterventionStatuses.Open)
            return BadRequest("التدخل ليس مفتوحاً");

        if (item.SagaType == SagaTypeNames.Separation)
        {
            var record = await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == item.CorrelationId, ct);
            if (record is { Status: HR.Contracts.Domain.Enums.SeparationStatus.Completed })
                return BadRequest(PostCompletionNoResumeMessage);

            // PLAN-60 (§5): the record waiting for the intervention goes on, by this person. PLAN-63 (P-6): in the saga's mode — a
            // compensation resumes as a compensation (Compensating), never as the separation (Executing).
            if (record is { Status: HR.Contracts.Domain.Enums.SeparationStatus.AwaitingIntervention })
            {
                var saga = await repository.GetSeparationSagaAsync(record.Id, ct);
                var compensating = saga?.IsCompensating == true;
                await HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.TransitionAsync(
                    repository, record,
                    compensating ? HR.Contracts.Domain.Enums.SeparationStatus.Compensating : HR.Contracts.Domain.Enums.SeparationStatus.Executing,
                    Actor(),
                    compensating ? "استئناف التعويض بعد تدخل بشري" : "استئناف بعد تدخل بشري",
                    ct);
            }

            await publish.Publish<IResumeSeparationSaga>(new
            {
                SeparationRecordId = item.CorrelationId,
                CorrelationId = CorrelationIdFlow.Get(),
                TenantId = TenantIdFlow.Get()
            }, ct);
        }
        else if (item.SagaType == SagaTypeNames.Hire)
        {
            await publish.Publish<IResumeHireSaga>(new
            {
                ServiceTransactionId = item.CorrelationId,
                CorrelationId = CorrelationIdFlow.Get(),
                TenantId = TenantIdFlow.Get()
            }, ct);
        }
        else
            return BadRequest("نوع الرحلة غير مدعوم في هذه الخدمة");

        item.Status = ProcessInterventionStatuses.Resolved;
        item.ResolvedAt = DateTime.UtcNow;
        item.ResolvedBy = Actor();
        await db.SaveChangesAsync(ct);
        return Ok(new { resumed = true });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost("{id:guid}/cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(
        Guid id,
        [FromBody] CancelRequest? body,
        [FromServices] IAuthorizationService authorization,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var item = await db.ProcessInterventions.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound();
        if (item.Status != ProcessInterventionStatuses.Open)
            return BadRequest("التدخل ليس مفتوحاً");

        // PLAN-63 (P-6): one cancel path — a separation stuck in its intervention is cancelled through CancelSeparationCommand, as from the
        // record's page (D-SEP-6: the approver's role and a reason of 20 characters or more): the record goes to Compensating with this
        // person, the saga compensates every party by its marker, and the record ends Cancelled with its transaction. The command closes
        // the intervention. A hire's cancellation stays as it was.
        if (item.SagaType == SagaTypeNames.Separation)
        {
            if (!(await authorization.AuthorizeAsync(User, HrManagementPolicies.HrContractsApprove)).Succeeded)
                return Forbid();
            if (string.IsNullOrWhiteSpace(body?.Reason))
                return BadRequest(HR.Contracts.Domain.Services.SeparationWorkflowRules.CancelReasonRequiredMessage);
            if (body.Reason.Trim().Length < HR.Contracts.Domain.Services.SeparationWorkflowRules.ExecutionCancelReasonMinLength)
                return BadRequest(HR.Contracts.Domain.Services.SeparationWorkflowRules.ExecutionCancelReasonTooShortMessage);
            var (cancelled, error) = await mediator.Send(
                new HR.Contracts.Application.Features.SeparationRecords.CancelSeparationCommand(item.CorrelationId, body.Reason.Trim(), Actor()), ct);
            if (!cancelled)
                return BadRequest(error ?? "سجل الفصل غير موجود.");
            if (item.Status != ProcessInterventionStatuses.Open)
                return Ok(new { cancelled = true });
        }
        else if (item.SagaType == SagaTypeNames.Hire)
        {
            await publish.Publish<ICancelHireSaga>(new
            {
                ServiceTransactionId = item.CorrelationId,
                Reason = body?.Reason ?? "إلغاء تعيين من المشغّل",
                CorrelationId = CorrelationIdFlow.Get(),
                TenantId = TenantIdFlow.Get()
            }, ct);
        }
        else
            return BadRequest("نوع الرحلة غير مدعوم للإلغاء في هذه الخدمة");

        item.Status = ProcessInterventionStatuses.Cancelled;
        item.ResolvedAt = DateTime.UtcNow;
        item.ResolvedBy = Actor();
        item.ResolutionNotes = body?.Reason;
        await db.SaveChangesAsync(ct);
        return Ok(new { cancelled = true });
    }

    /// <summary>
    /// PLAN-63 (P-4): a post-completion intervention (HR.Core refused a completed separation's status) is closed by a person once HR.Core
    /// is fixed — with a note of 20 characters or more, by the approver's policy; the record's <c>PostCompletionIssue</c> clears when no
    /// other such intervention is open. Any other intervention is resumed or cancelled, not resolved here.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost("{id:guid}/resolve")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(Guid id, [FromBody] CancelRequest? body, CancellationToken ct)
    {
        var item = await db.ProcessInterventions.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound();
        if (item.Status != ProcessInterventionStatuses.Open)
            return BadRequest("التدخل ليس مفتوحاً");
        var record = item.SagaType == SagaTypeNames.Separation
            ? await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == item.CorrelationId, ct)
            : null;
        if (record is not { Status: HR.Contracts.Domain.Enums.SeparationStatus.Completed })
            return BadRequest(ResolveOnlyAfterCompletionMessage);
        var note = body?.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(note) || note.Length < HR.Contracts.Domain.Services.SeparationWorkflowRules.ExecutionCancelReasonMinLength)
            return BadRequest(ResolveNoteTooShortMessage);

        item.Status = ProcessInterventionStatuses.Resolved;
        item.ResolvedAt = DateTime.UtcNow;
        item.ResolvedBy = Actor();
        item.ResolutionNotes = note.Length <= 500 ? note : note[..500];
        record.PostCompletionIssue = await db.ProcessInterventions.AnyAsync(
            i => i.Id != item.Id && i.SagaType == SagaTypeNames.Separation && i.CorrelationId == record.Id
                 && i.Status == ProcessInterventionStatuses.Open, ct);
        await db.SaveChangesAsync(ct);
        return Ok(new { resolved = true });
    }

    public const string ResolveOnlyAfterCompletionMessage = "يُغلق بهذا الزر تدخل ما بعد الاكتمال فقط؛ غيره يُستأنف أو يُلغى.";
    public const string ResolveNoteTooShortMessage = "ملاحظة الإغلاق لا تقل عن 20 حرفاً.";

    private Guid? Actor()
    {
        var value = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        return Guid.TryParse(value, out var actor) ? actor : null;
    }

    public sealed class CancelRequest
    {
        public string? Reason { get; set; }
    }
}
