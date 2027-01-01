using HR.Core.Domain.Enums;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Services.Recruitment;

/// <summary>
/// HCM-027 (D): expires Issued offers whose expiry date has passed, with the same logic as
/// <see cref="RecruitmentOfferService.ExpireAsync"/> (offer Expired, application OfferDeclined). Idempotent.
/// PLAN-69 (P-5): runs inside one agency (<see cref="RecruitmentOfferExpiryJob"/> loops over them with TenantScope): the session and
/// EF's filter both carry that agency, so no bypass is needed.
/// </summary>
public sealed class RecruitmentOfferExpirer(
    HRCoreDbContext db,
    RecruitmentOfferService offerService,
    ILogger<RecruitmentOfferExpirer> logger)
{
    public async Task<int> ExpireDueAsync(DateTime nowUtc, CancellationToken ct)
    {
        // PLAN-30 (F5): the reminder before expiry (Recruitment:OfferReminderHours, 48) is recorded by
        // CandidateNotificationDispatcher.RemindDueOffersAsync every minute, so this method's contract is unchanged.
        var due = await db.OfferLetters
            .Include(o => o.RecruitmentApplication)
            .Where(o => o.Status == OfferStatus.Issued && o.ExpiryDate != null && o.ExpiryDate < nowUtc)
            .ToListAsync(ct);
        if (due.Count == 0)
            return 0;

        foreach (var offer in due)
            offerService.ApplyExpiry(offer, nowUtc);

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Recruitment offer expiry: {Count} issued offer(s) expired.", due.Count);

        if (offerService.AutoDraftNextOfferEnabled)
            await AutoDraftNextOffersAsync(due, ct);

        return due.Count;
    }

    /// <summary>
    /// HCM-027 (F3): drafts the next candidate's offer for each expired offer, inside the agency the job entered (the offers are
    /// its own; tenant filters and the Payroll <c>X-Tenant-ID</c> header apply to it). A failure is logged and does not undo the expiry.
    /// </summary>
    private async Task AutoDraftNextOffersAsync(IReadOnlyList<HR.Core.Domain.Entities.OfferLetter> expired, CancellationToken ct)
    {
        foreach (var offer in expired)
        {
            try
            {
                var (draft, error) = await offerService.TryAutoDraftNextOfferAsync(offer.Id, actorUserId: null, ct);
                if (draft is not null)
                    logger.LogInformation("Auto-drafted offer {OfferNumber} after expiry of {Expired}.", draft.OfferNumber, offer.OfferNumber);
                else if (error is not null)
                    logger.LogInformation("No auto-draft after expiry of {Expired}: {Reason}", offer.OfferNumber, RecruitmentOfferService.NextDraftRefusalCode(error));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "Auto-draft after expiry of {Expired} failed.", offer.OfferNumber);
            }
        }
    }
}
