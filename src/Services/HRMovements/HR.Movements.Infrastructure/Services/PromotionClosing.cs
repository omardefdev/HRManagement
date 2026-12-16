using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Infrastructure.Data;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-74 (P-6, P-10): what a promotion's rejection or cancellation does besides its state.</summary>
public static class PromotionClosing
{
    public const string RunningCancelThroughIntervention = "تنفيذ هذا الترفيع جارٍ؛ يُلغى من صفحة التدخلات، فيُعوَّض أثر الرواتب ويبقى الطلب معتمداً";

    /// <summary>
    /// The hold asked for or confirmed is released by a command staged with the decision (HR.Core's release of nothing is recorded, so a hold
    /// that arrives after it takes nothing).
    /// </summary>
    [StagesOutboxMessages]
    public static async Task ReleaseHoldAsync(PromotionRequest request, IPublishEndpoint publish, string reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(publish);
        if (request.HoldState is not (PromotionHoldState.Requested or PromotionHoldState.Held))
            return;
        request.HoldState = PromotionHoldState.Released;
        request.HoldUpdatedAt = DateTime.UtcNow;
        await publish.Publish<IReleasePromotionPosition>(new
        {
            PromotionRequestId = request.Id,
            request.EmployeeId,
            Reason = reason,
            CorrelationId = CorrelationIdFlow.Get(),
            TenantId = TenantIdFlow.Get() ?? (request.TenantId == Guid.Empty ? (Guid?)null : request.TenantId),
        }, ct);
    }

    public static Task<List<MovementChecklist>> ChecklistAsync(MovementsDbContext db, Guid requestId, CancellationToken ct) =>
        db.MovementChecklists.Where(c => c.CorrelationId == requestId && c.MovementKind == MovementKind.Promotion).ToListAsync(ct);
}
