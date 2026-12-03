using System.Text.Json;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Services;

namespace Payroll.Application.Features.DisciplinaryDeactivations;

/// <summary>
/// PLAN-61 (§3, P-8, G-ER-02): before this plan an approved dismissal closed the employee's pay profile at once (its marker adjustment
/// «إجراء تأديبي: Dismissal … DisciplinaryAction-{id}»); the separation that followed found no active profile and settled nothing. A
/// disciplinary action no longer touches a profile. What it closed before is listed here, and a payroll approver restores a profile case
/// by case, with a reason — never automatically.
/// </summary>
public static class DisciplinaryDeactivationRules
{
    public const string MarkerPrefix = "إجراء تأديبي: Dismissal";
    public const string MarkerKey = "DisciplinaryAction-";

    /// <summary>A profile closed «with the marker»: its end within this many minutes of the marker's adjustment (one save wrote both).</summary>
    public static readonly TimeSpan MarkerWindow = TimeSpan.FromMinutes(5);

    public const int MinimumReasonLength = 20;

    /// <summary>
    /// The marker of the separation's Payroll handler (<c>HandleSeparationCompletedHandler</c>): it is written on every completed
    /// separation, with or without an active profile. A profile a dismissal closed meets no settlement there, only this marker.
    /// </summary>
    public const string SeparationMarkerKey = "SeparationCompleted-";

    public static Guid? ActionIdOf(string? adjustmentReason)
    {
        if (string.IsNullOrEmpty(adjustmentReason))
            return null;
        var at = adjustmentReason.LastIndexOf(MarkerKey, StringComparison.Ordinal);
        if (at < 0)
            return null;
        var tail = adjustmentReason[(at + MarkerKey.Length)..].Trim();
        return Guid.TryParse(tail.Length >= 36 ? tail[..36] : tail, out var id) ? id : null;
    }
}

/// <summary>One profile a dismissal closed before PLAN-61: the employee, the action, the marker's time, the profile's end.</summary>
public sealed record DisciplinaryDeactivationItem(
    Guid ProfileId, Guid EmployeeId, Guid? ActionId, DateTime MarkedAt, DateTime? EffectiveTo, decimal BaseSalary);

public sealed record ListDisciplinaryDeactivationsQuery : IRequest<IReadOnlyList<DisciplinaryDeactivationItem>>;

public sealed class ListDisciplinaryDeactivationsHandler(IPayrollRepository repository)
    : IRequestHandler<ListDisciplinaryDeactivationsQuery, IReadOnlyList<DisciplinaryDeactivationItem>>
{
    /// <summary>
    /// Each employee with a dismissal marker, no active pay profile, and no separation in Payroll (no end-of-service settlement and no
    /// <see cref="DisciplinaryDeactivationRules.SeparationMarkerKey"/> marker): the inactive profile whose end is nearest the marker's
    /// time, within <see cref="DisciplinaryDeactivationRules.MarkerWindow"/>.
    /// </summary>
    public async Task<IReadOnlyList<DisciplinaryDeactivationItem>> Handle(ListDisciplinaryDeactivationsQuery request, CancellationToken cancellationToken)
    {
        var markers = await repository.PayrollAdjustments.AsNoTracking()
            .Where(a => a.AdjustmentReason != null
                        && a.AdjustmentReason.StartsWith(DisciplinaryDeactivationRules.MarkerPrefix)
                        && a.AdjustmentReason.Contains(DisciplinaryDeactivationRules.MarkerKey))
            .Select(a => new { a.EmployeeId, a.AdjustmentReason, a.CreatedAt })
            .ToListAsync(cancellationToken);
        if (markers.Count == 0)
            return [];

        var employees = markers.Select(m => m.EmployeeId).Distinct().ToList();
        var active = (await repository.EmployeePayProfiles.AsNoTracking()
                .Where(p => employees.Contains(p.EmployeeId) && p.IsActive)
                .Select(p => p.EmployeeId).ToListAsync(cancellationToken))
            .ToHashSet();
        var settled = (await repository.EndOfServiceSettlements.AsNoTracking()
                .Where(s => employees.Contains(s.EmployeeId))
                .Select(s => s.EmployeeId).ToListAsync(cancellationToken))
            .ToHashSet();
        // A separation completed after the dismissal found no active profile, so it settled nothing; its marker says it ran.
        settled.UnionWith(await repository.PayrollAdjustments.AsNoTracking()
            .Where(a => employees.Contains(a.EmployeeId) && a.AdjustmentReason != null
                        && a.AdjustmentReason.Contains(DisciplinaryDeactivationRules.SeparationMarkerKey))
            .Select(a => a.EmployeeId).ToListAsync(cancellationToken));
        var closed = await repository.EmployeePayProfiles.AsNoTracking()
            .Where(p => employees.Contains(p.EmployeeId) && !p.IsActive && p.EffectiveTo != null)
            .Select(p => new { p.Id, p.EmployeeId, p.EffectiveTo, p.BaseSalary })
            .ToListAsync(cancellationToken);

        // Each closed profile with the marker nearest its end, within the window: one save wrote both, so the nearest marker is its own
        // (another dismissal of the same employee minutes apart names another action).
        var items = markers
            .Where(m => !active.Contains(m.EmployeeId) && !settled.Contains(m.EmployeeId))
            .SelectMany(m => closed
                .Where(p => p.EmployeeId == m.EmployeeId)
                .Select(p => (Marker: m, Profile: p, Distance: (p.EffectiveTo!.Value - m.CreatedAt).Duration())))
            .Where(x => x.Distance <= DisciplinaryDeactivationRules.MarkerWindow)
            .GroupBy(x => x.Profile.Id)
            .Select(g => g.OrderBy(x => x.Distance).First())
            .OrderBy(x => x.Marker.CreatedAt)
            .Select(x => new DisciplinaryDeactivationItem(
                x.Profile.Id, x.Profile.EmployeeId, DisciplinaryDeactivationRules.ActionIdOf(x.Marker.AdjustmentReason), x.Marker.CreatedAt,
                x.Profile.EffectiveTo, x.Profile.BaseSalary))
            .ToList();

        return items;
    }
}

public enum DisciplinaryRestoreOutcome
{
    Restored,
    AlreadyActive,
    NotFound,
    Refused,
    CalculationInProgress
}

public sealed record DisciplinaryRestoreResult(DisciplinaryRestoreOutcome Outcome, string? Error = null, Guid? AuditEntryId = null);

/// <summary>The approver's restore of one listed profile, with a reason of 20 characters or more.</summary>
public sealed record RestoreDisciplinaryDeactivationCommand(Guid ProfileId, string? Reason, Guid ActorId, string? ActorName)
    : IRequest<DisciplinaryRestoreResult>;

public sealed class RestoreDisciplinaryDeactivationHandler(IPayrollRepository repository, ISender sender)
    : IRequestHandler<RestoreDisciplinaryDeactivationCommand, DisciplinaryRestoreResult>
{
    public const string AuditAction = "DisciplinaryDeactivationRestore";
    public const string ReasonRequired = "سبب الإعادة مطلوب، ولا يقل عن 20 حرفاً.";
    public const string NotListed = "هذا الملف ليس ملف أجر عطّله إجراء تأديبي قبل PLAN-61 — لا يُعاد من هنا.";
    public const string Settled = "للموظف تسوية نهاية خدمة: نُفّذ فصله في الرواتب، ولا يُعاد ملفه.";
    public const string Separated = "نُفّذ إنهاء خدمة الموظف في الرواتب: لا يُعاد ملفه.";
    public const string RestoredConcurrently = "تغيّر الملف في أثناء الإعادة (إعادة أخرى أو ملف نشط آخر): لم يُكتب شيء، أعد قراءة القائمة.";
    public const string OtherActive = "للموظف ملف أجر نشط آخر — لا يُعاد هذا الملف.";
    public const string CalculationRunning = "يوجد حساب رواتب قيد التنفيذ: تُجرى الإعادة بعد انتهائه.";

    public async Task<DisciplinaryRestoreResult> Handle(RestoreDisciplinaryDeactivationCommand request, CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length < DisciplinaryDeactivationRules.MinimumReasonLength)
            return new(DisciplinaryRestoreOutcome.Refused, ReasonRequired);

        var profile = await repository.EmployeePayProfiles.FirstOrDefaultAsync(p => p.Id == request.ProfileId, cancellationToken);
        if (profile is null)
            return new(DisciplinaryRestoreOutcome.NotFound);

        // Idempotent: a profile already active again changes nothing.
        if (profile.IsActive)
            return new(DisciplinaryRestoreOutcome.AlreadyActive);

        if (await repository.EndOfServiceSettlements.AsNoTracking().AnyAsync(s => s.EmployeeId == profile.EmployeeId, cancellationToken))
            return new(DisciplinaryRestoreOutcome.Refused, Settled);
        if (await repository.PayrollAdjustments.AsNoTracking().AnyAsync(
                a => a.EmployeeId == profile.EmployeeId && a.AdjustmentReason != null
                     && a.AdjustmentReason.Contains(DisciplinaryDeactivationRules.SeparationMarkerKey),
                cancellationToken))
            return new(DisciplinaryRestoreOutcome.Refused, Separated);
        if (await repository.EmployeePayProfiles.AsNoTracking().AnyAsync(p => p.EmployeeId == profile.EmployeeId && p.IsActive, cancellationToken))
            return new(DisciplinaryRestoreOutcome.Refused, OtherActive);

        // Only a profile the report lists: closed with a dismissal's marker.
        var listed = await sender.Send(new ListDisciplinaryDeactivationsQuery(), cancellationToken);
        var item = listed.FirstOrDefault(i => i.ProfileId == profile.Id);
        if (item is null)
            return new(DisciplinaryRestoreOutcome.Refused, NotListed);

        // A calculation of the agency in progress: a job waiting to start or running. A paused job's employees are frozen in its input
        // snapshot (taken when it started), so a profile restored while it waits does not enter it.
        var calculating = await repository.PayrollRunJobs.AsNoTracking().AnyAsync(
            j => j.Status == Domain.Enums.PayrollRunJobStatus.Pending || j.Status == Domain.Enums.PayrollRunJobStatus.Running,
            cancellationToken);
        if (calculating)
            return new(DisciplinaryRestoreOutcome.CalculationInProgress, CalculationRunning);

        // The closed profile as it was, then the profile active again from where it stopped (no salary or grade changes).
        await repository.AddAsync(EmployeePayProfileRules.CreateHistorySnapshot(
            profile, $"PLAN-61: إعادة تفعيل ملف عطّله إجراء تأديبي — {reason}"), cancellationToken);
        profile.IsActive = true;
        profile.EffectiveTo = null;

        var audit = new EntityAuditLog
        {
            EntityType = nameof(Domain.Entities.EmployeePayProfile),
            EntityId = profile.Id,
            Action = AuditAction,
            UserId = request.ActorId,
            ChangedFields = JsonSerializer.Serialize(new
            {
                operatorName = request.ActorName,
                employeeId = profile.EmployeeId,
                actionId = item.ActionId,
                closedAt = item.EffectiveTo,
                reason
            }),
        };
        await repository.AddAsync(audit, cancellationToken);
        try
        {
            // One save: the snapshot, the profile and the audit entry. The profile's row version refuses a second restore that read it
            // closed at the same time, and the one-active index another active profile; either way nothing is written.
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            return new(DisciplinaryRestoreOutcome.Refused, RestoredConcurrently);
        }

        return new(DisciplinaryRestoreOutcome.Restored, null, audit.Id);
    }
}
