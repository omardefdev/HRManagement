using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Sagas;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-74 (P-7): a promotion's execution attempts. One runs at a time: an attempt is running from the moment its start is staged until its
/// saga is cancelled (a completed one executed the request). The first attempt's id is the request's own; a later one (after a cancelled
/// attempt) is new, so Payroll's one row per attempt holds.
/// </summary>
public static class PromotionExecution
{
    public const string AlreadyRunning = "تنفيذ هذا الترفيع جارٍ؛ يُتابَع أو يُلغى من التدخل";
    public const string NoEstimate = "لا تقدير معتمد للأثر المالي لهذا الترفيع؛ يلزم اعتماد جديد";
    public const string Started = "بدأ تنفيذ الترفيع؛ يصبح «منفَّذاً» عندما يطبّق نظام الرواتب أثره";

    /// <summary>The attempt's saga state, if its start was consumed.</summary>
    public static Task<PromotionSagaState?> SagaAsync(MovementsDbContext db, PromotionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(request);
        return request.ExecutionId is Guid execution
            ? db.PromotionSagaStates.AsNoTracking().FirstOrDefaultAsync(s => s.CorrelationId == execution, ct)
            : Task.FromResult<PromotionSagaState?>(null);
    }

    /// <summary>Whether an attempt runs: staged and not yet started, or its saga in a running state.</summary>
    public static async Task<bool> RunningAsync(MovementsDbContext db, PromotionRequest request, CancellationToken ct)
    {
        if (request.ExecutionId is null)
            return false;
        var saga = await SagaAsync(db, request, ct);
        return saga is null || PromotionStateMachine.RunningStates.Contains(saga.CurrentState);
    }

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
