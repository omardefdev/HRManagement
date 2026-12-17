using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Sagas;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-74 (P-7): a promotion's execution attempts. One runs at a time: an attempt blocks a new execution and a cancellation from the moment
/// its start is staged until its saga is cancelled. A completed saga blocks too (review H1): Payroll has applied, and the request becomes
/// executed when its final event is consumed — never cancelled in between. A start whose saga row never appeared within
/// <see cref="StartGrace"/> is lost (review M3): it blocks no longer, and the saga refuses such a start if it arrives later (it is no longer
/// the request's current attempt, or the request is no longer approved). The first attempt's id is the request's own; a later one is new,
/// so Payroll's one row per attempt holds.
/// </summary>
public static class PromotionExecution
{
    public const string AlreadyRunning = "تنفيذ هذا الترفيع جارٍ؛ يُتابَع أو يُلغى من التدخل";
    public const string Applied = "طبّق نظام الرواتب أثر هذا الترفيع؛ يصبح «منفَّذاً» عند استقبال حدثه، ولا يُلغى";
    public const string NoEstimate = "لا تقدير معتمد للأثر المالي لهذا الترفيع؛ يلزم اعتماد جديد";
    public const string Started = "بدأ تنفيذ الترفيع؛ يصبح «منفَّذاً» عندما يطبّق نظام الرواتب أثره";

    /// <summary>How long a staged start may wait for its saga row before the attempt counts as lost (the outbox delivers in seconds).</summary>
    public static readonly TimeSpan StartGrace = TimeSpan.FromMinutes(15);

    /// <summary>The attempt's saga state, if its start was consumed.</summary>
    public static Task<PromotionSagaState?> SagaAsync(MovementsDbContext db, PromotionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(request);
        return request.ExecutionId is Guid execution
            ? db.PromotionSagaStates.AsNoTracking().FirstOrDefaultAsync(s => s.CorrelationId == execution, ct)
            : Task.FromResult<PromotionSagaState?>(null);
    }

    /// <summary>
    /// Why the request's last attempt blocks a new execution or a cancellation, or null: <see cref="AlreadyRunning"/> while it is staged
    /// (within <see cref="StartGrace"/>) or its saga runs, <see cref="Applied"/> once its saga completed; nothing once it was cancelled or
    /// its start was lost.
    /// </summary>
    public static string? Blocking(PromotionRequest request, PromotionSagaState? saga, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ExecutionId is null)
            return null;
        if (saga is null)
            return request.ExecutionRequestedAt is DateTime staged && now - staged > StartGrace ? null : AlreadyRunning;
        if (string.Equals(saga.CurrentState, "Cancelled", StringComparison.Ordinal))
            return null;
        return string.Equals(saga.CurrentState, "Completed", StringComparison.Ordinal) ? Applied : AlreadyRunning;
    }

    public static async Task<string?> BlockingAsync(MovementsDbContext db, PromotionRequest request, CancellationToken ct) =>
        Blocking(request, await SagaAsync(db, request, ct), DateTime.UtcNow);

    /// <summary>Whether an attempt blocks (see <see cref="Blocking"/>).</summary>
    public static async Task<bool> RunningAsync(MovementsDbContext db, PromotionRequest request, CancellationToken ct) =>
        await BlockingAsync(db, request, ct) is not null;

    public static void NextAttempt(PromotionRequest request, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.ExecutionAttempt++;
        request.ExecutionId = request.ExecutionAttempt == 1 ? request.Id : Guid.NewGuid();
        request.ExecutionRequestedAt = now;
    }

    public static object StartMessage(PromotionRequest r, DateTime executedAt)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new
        {
            PromotionRequestId = r.Id,
            ExecutionId = r.ExecutionId!.Value,
            r.EmployeeId,
            ExecutedAt = executedAt,
            r.EffectiveDate,
            FromGradeCode = r.FromGradeCode!,
            ToGradeCode = r.ToGradeCode!,
            GradeStep = r.ToStep > 0 ? r.ToStep : (int?)null,
            r.SourceLegalRegimeId,
            r.TransitionDecisionRef,
            r.HeldPositionId,
            r.HeldPositionCode,
            ApprovedPayGradeCode = r.PayEstimateNewGradeCode,
            ApprovedBaseSalary = r.PayEstimateNewBase,
            ApprovedPayStartsFrom = r.PayEstimateStartsFrom,
            CorrelationId = CorrelationIdFlow.Get(),
            TenantId = TenantIdFlow.Get() ?? (r.TenantId == Guid.Empty ? (Guid?)null : r.TenantId),
        };
    }
}
