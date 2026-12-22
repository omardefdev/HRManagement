using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IDCard.Infrastructure.Services;

/// <summary>The answer of a card's step: done, or the refusal's text; a replacement's request.</summary>
public sealed record CardStepResult(bool Success, string? Error = null, Guid? RequestId = null, bool CardMissing = false)
{
    public static CardStepResult Done(Guid? requestId = null) => new(true, RequestId: requestId);

    public static CardStepResult Refused(string error, Guid? requestId = null) => new(false, error, requestId);

    public static CardStepResult Missing { get; } = new(false, CardMissing: true);
}

/// <summary>A delivery as the card's page posts it.</summary>
public sealed record CardDelivery(bool ByProxy, string? ProxyName, string? ProxyAuthority, string? Receipt, Guid? ReceiptFileId);

/// <summary>
/// PLAN-77 (P-7, G-IDA-04, G-IDA-11, D-77-4): every step of a card after its issue — printing, delivery with its proof, loss with its reason, a
/// replacement's request, revocation with its reason, the urgent report and its revocation, and expiry. Each step changes the card in its state
/// only, marks the checklist's step it performs, and a revocation stages <c>ICardRevoked</c> in the same save. A reason a person wrote never
/// leaves the service and is never logged.
/// </summary>
public sealed class CardLifecycleService(
    IDCardDbContext db,
    IPublishEndpoint publish,
    IFileReferenceClient fileReferences,
    ICardHolderStatusCheck holders,
    TimeProvider clock,
    IOptions<CardIssuanceOptions> options,
    ILogger<CardLifecycleService> logger)
{
    public DateTime Now() => clock.GetUtcNow().UtcDateTime;

    /// <summary>Damascus's day of the injected clock.</summary>
    public DateOnly Today() => DateOnly.FromDateTime(HrLocalTime.ToLocal(Now(), HrLocalTime.DefaultZone));

    public async Task<CardStepResult> PrintAsync(Guid cardId, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (!CardStepRules.CanPrint(card)) return CardStepResult.Refused(CardStepRules.PrintNotActiveMessage);

        var now = Now();
        if (card.DeliveryRecord is null)
        {
            card.DeliveryRecord = new CardDeliveryRecord { IssuedCardId = card.Id };
            db.CardDeliveryRecords.Add(card.DeliveryRecord);
        }

        card.DeliveryRecord.PrintedAt = now;
        card.DeliveryRecord.PrintedBy = actor;
        await MarkAsync(card, CardChecklistStep.Printed, actor, $"printed:{card.SerialNumber}", ct);
        return await SaveAsync(ct);
    }

    public async Task<CardStepResult> DeliverAsync(Guid cardId, CardDelivery delivery, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (card.Status != CardStatus.Active) return CardStepResult.Refused(CardStepRules.DeliverNotActiveMessage);
        if (card.DeliveryRecord?.PrintedAt is null) return CardStepResult.Refused(CardStepRules.DeliverNotPrintedMessage);
        if (card.DeliveryRecord.DeliveredAt is not null) return CardStepResult.Refused(CardStepRules.AlreadyDeliveredMessage);
        if (CardStepRules.DeliveryRefusal(delivery.ByProxy, delivery.ProxyName, delivery.ProxyAuthority, delivery.Receipt, delivery.ReceiptFileId)
            is { } refused)
            return CardStepResult.Refused(refused);

        var record = card.DeliveryRecord;
        if (delivery.ReceiptFileId is Guid fileId)
        {
            try
            {
                await fileReferences.RegisterReferenceAsync(fileId, FileReferenceClientExtensions.BuildHolderKey(
                    HrFileServices.IdCard, nameof(CardDeliveryRecord), record.Id, nameof(CardDeliveryRecord.ReceiptFileId)), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "IDCard: the delivery receipt file of card {CardId} was refused by the file store.", card.Id);
                return CardStepResult.Refused("رفض مخزن الملفات ملف الإيصال؛ أعد رفعه أو اكتب نص الإيصال.");
            }

            record.ReceiptFileId = fileId;
        }

        record.DeliveredAt = Now();
        record.DeliveredBy = actor;
        record.ReceivedByProxy = delivery.ByProxy;
        record.DeliveredTo = delivery.ByProxy ? null : card.EmployeeId;
        record.ProxyName = delivery.ByProxy ? Bounded(delivery.ProxyName, 200) : null;
        record.ProxyAuthority = delivery.ByProxy ? CardStepRules.Reason(delivery.ProxyAuthority) : null;
        record.SignatureOrReceipt = CardStepRules.Reason(delivery.Receipt);
        await MarkAsync(card, CardChecklistStep.Delivered, actor, $"delivered:{card.SerialNumber}", ct);
        return await SaveAsync(ct);
    }

    public async Task<CardStepResult> MarkLostAsync(Guid cardId, string? reason, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (CardStepRules.Reason(reason) is not { } text) return CardStepResult.Refused(CardStepRules.LostReasonMessage);
        if (!CardStepRules.CanMarkLost(card)) return CardStepResult.Refused(CardStepRules.CannotMarkLostMessage);

        card.Status = CardStatus.Lost;
        card.LostAt = Now();
        card.LostReason = text;
        card.LostReportedBy = actor;
        return await SaveAsync(ct);
    }

    /// <summary>A revocation by a person: always with a reason, with who and when; <c>ICardRevoked</c> in the same save.</summary>
    public async Task<CardStepResult> RevokeAsync(Guid cardId, string? reason, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (CardStepRules.Reason(reason) is not { } text) return CardStepResult.Refused(CardStepRules.RevokeReasonMessage);
        if (!CardStepRules.CanRevoke(card)) return CardStepResult.Refused(CardStepRules.CannotRevokeMessage);

        return await RevokeCoreAsync(card, text, CardRevocationReasons.Revoked, urgent: false, actor, ct);
    }

    /// <summary>D-77-4, the urgent path's first step: the card office's report — its reason, its time, and the deadline's hours stored on the card.</summary>
    public async Task<CardStepResult> ReportUrgentAsync(Guid cardId, string? reason, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (CardStepRules.Reason(reason) is not { } text) return CardStepResult.Refused(CardStepRules.UrgentReasonMessage);
        if (card.UrgentReportedAt is not null) return CardStepResult.Refused(CardStepRules.AlreadyReportedMessage);
        if (!CardStepRules.CanRevoke(card)) return CardStepResult.Refused(CardStepRules.CannotRevokeMessage);

        RecordReport(card, text, actor);
        return await SaveAsync(ct);
    }

    /// <summary>
    /// D-77-4, the urgent path's second step, by whoever may revoke: the report's reason (or the one given). On a card with no report one click
    /// records both, and needs the reason.
    /// </summary>
    public async Task<CardStepResult> UrgentRevokeAsync(Guid cardId, string? reason, Guid? actor, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (!CardStepRules.CanRevoke(card)) return CardStepResult.Refused(CardStepRules.CannotRevokeMessage);
        var text = CardStepRules.Reason(reason);
        if (card.UrgentReportedAt is null)
        {
            if (text is null) return CardStepResult.Refused(CardStepRules.UrgentNeedsReasonMessage);
            RecordReport(card, text, actor);
        }

        return await RevokeCoreAsync(card, text ?? card.UrgentReportReason!, CardRevocationReasons.Urgent, urgent: true, actor, ct);
    }

    /// <summary>An active card past its last day becomes expired (the page's button).</summary>
    public async Task<CardStepResult> ExpireAsync(Guid cardId, CancellationToken ct = default)
    {
        var card = await CardAsync(cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (!CardStepRules.CanExpire(card, Today())) return CardStepResult.Refused(CardStepRules.NotExpiredMessage);

        card.Status = CardStatus.Expired;
        return await SaveAsync(ct);
    }

    /// <summary>
    /// PLAN-77 (P-7): <c>CardExpiryJob</c>'s pass inside one agency — every active card whose last day has passed (Damascus's day of the injected
    /// clock) becomes expired, once: a second pass finds none. Answers how many.
    /// </summary>
    public async Task<int> ExpireDueAsync(CancellationToken ct = default)
    {
        var today = Today();
        var due = await db.IssuedCards
            .Where(c => c.Status == CardStatus.Active && c.ExpiresAt != null && c.ExpiresAt < today)
            .ToListAsync(ct);
        foreach (var card in due)
            card.Status = CardStatus.Expired;
        if (due.Count == 0)
            return 0;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A card changed by a person during the pass (revoked, lost): nothing of this pass is saved; the next pass reads them again.
            logger.LogWarning("IDCard: the expiry pass met a card changed at the same moment; it runs again on its next pass.");
            return 0;
        }

        return due.Count;
    }

    /// <summary>
    /// PLAN-46/77 (P-7): a replacement issues nothing — it opens a replacement request, approved like any other. Refused for a card in another
    /// state, while the card has an open replacement request or the employee another active card, and for an employee HR.Core does not say is
    /// in service.
    /// </summary>
    /// <summary>
    /// What the card's page asks before it shows «طلب بطاقة بديلة» (no HR.Core call): the card's state, no open replacement request of it, and
    /// no other active card of its employee.
    /// </summary>
    public async Task<bool> ReplacementOpenToAsync(IssuedCard card, CancellationToken ct = default) =>
        CardStepRules.CanRenew(card)
        && !await db.CardRequests.AnyAsync(r => r.ReplacesCardId == card.Id && !r.IsCancelled
            && (r.Status == CardRequestStatus.Pending || r.Status == CardRequestStatus.PendingApproval || r.Status == CardRequestStatus.Approved), ct)
        && !await db.IssuedCards.AnyAsync(c => c.EmployeeId == card.EmployeeId && c.Status == CardStatus.Active && c.Id != card.Id, ct);

    public async Task<CardStepResult> RequestReplacementAsync(Guid cardId, Guid? actor, CancellationToken ct = default)
    {
        var card = await db.IssuedCards.FirstOrDefaultAsync(c => c.Id == cardId, ct);
        if (card is null) return CardStepResult.Missing;
        if (!CardStepRules.CanRenew(card)) return CardStepResult.Refused(CardStepRules.RenewStateMessage);

        var open = await db.CardRequests.AsNoTracking()
            .Where(r => r.ReplacesCardId == card.Id && !r.IsCancelled
                && (r.Status == CardRequestStatus.Pending || r.Status == CardRequestStatus.PendingApproval || r.Status == CardRequestStatus.Approved))
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);
        if (open is Guid openId) return CardStepResult.Refused(CardStepRules.RenewOpenRequestMessage, openId);

        if (await db.IssuedCards.AnyAsync(c => c.EmployeeId == card.EmployeeId && c.Status == CardStatus.Active && c.Id != card.Id, ct))
            return CardStepResult.Refused(CardStepRules.RenewActiveSubstituteMessage);

        // P-6: asked when a replacement is asked for; a failed answer is a refusal.
        if (CardHolderRules.Refusal(await holders.CheckAsync(card.EmployeeId, card.TenantId, ct)) is { } notInService)
            return CardStepResult.Refused(notInService);

        var request = new CardRequest
        {
            EmployeeId = card.EmployeeId,
            RequestDate = Today(),
            Purpose = CardRequestPurpose.Replacement,
            Status = CardRequestStatus.Pending,
            RequestedBy = actor,
            ReplacesCardId = card.Id
        };
        await CardRequestDrafts.AddDraftAsync(db, request, ct);
        return CardStepResult.Done(request.Id);
    }

    private void RecordReport(IssuedCard card, string reason, Guid? actor)
    {
        card.UrgentReportedAt = Now();
        card.UrgentReportedBy = actor;
        card.UrgentReportReason = reason;
        card.RevokeSlaHours = Math.Max(1, options.Value.UrgentRevokeSlaHours);
    }

    private async Task<CardStepResult> RevokeCoreAsync(IssuedCard card, string reason, string code, bool urgent, Guid? actor, CancellationToken ct)
    {
        card.Status = CardStatus.Revoked;
        card.RevokedAt = Now();
        card.RevokedBy = actor;
        card.RevocationReason = reason;
        card.RevocationReasonCode = code;
        card.UrgentRevoke = urgent || card.UrgentRevoke;
        await MarkAsync(card, CardChecklistStep.Revoked, actor, $"revoked:{code}", ct);
        await CardRevokedMessages.StageAsync(publish, card, null, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another step changed the card at the same moment (its concurrency token): the card, its mark and its message were not saved.
            return CardStepResult.Refused(CardStepRules.ChangedMessage);
        }

        logger.LogInformation("IDCard: card {CardId} revoked ({ReasonCode}).", card.Id, code);
        return CardStepResult.Done();
    }

    /// <summary>One save of a step; a card another step changed at the same moment refuses it by its text and keeps nothing.</summary>
    private async Task<CardStepResult> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return CardStepResult.Done();
        }
        catch (DbUpdateConcurrencyException)
        {
            return CardStepResult.Refused(CardStepRules.ChangedMessage);
        }
    }

    private Task<IssuedCard?> CardAsync(Guid cardId, CancellationToken ct) =>
        db.IssuedCards.Include(c => c.DeliveryRecord).FirstOrDefaultAsync(c => c.Id == cardId, ct);

    /// <summary>The checklist of the request the card was issued from; a seeded or imported card has none.</summary>
    private async Task MarkAsync(IssuedCard card, CardChecklistStep step, Guid? actor, string evidence, CancellationToken ct)
    {
        if (await CardRequestDrafts.RequestOfCardAsync(db, card.Id, ct) is Guid requestId)
            await CardRequestDrafts.MarkStepAsync(db, requestId, step, actor, evidence, ct);
    }

    private static string? Bounded(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim().Length <= max ? text.Trim() : text.Trim()[..max];
}
