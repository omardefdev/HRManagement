using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Policy;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace IDCard.Infrastructure.Services;

/// <summary>PLAN-77 (D-77-3, D-77-4): <c>IdCard</c>.</summary>
public sealed class CardIssuanceOptions
{
    public const string SectionName = "IdCard";

    /// <summary>D-77-3: the validity of a card whose design sets no days.</summary>
    public int DefaultValidityMonths { get; set; } = 60;

    /// <summary>D-77-4: the hours an urgent report gives the revocation.</summary>
    public int UrgentRevokeSlaHours { get; set; } = 4;
}

/// <summary>The answer of an issue: the card, or the refusal's text.</summary>
public sealed record CardIssueResult(bool Success, string? Error, Guid? CardId = null, bool RequestMissing = false)
{
    public static CardIssueResult Refused(string error) => new(false, error);
}

/// <summary>
/// PLAN-77 (P-4, P-5, P-6, G-IDA-03, D-77-1, D-77-3): the one place that makes a card. A card comes from its approved request only — approved
/// in HR.Core's engine, linked to that approval, not cancelled, not processed — with the design the card office chose among the agency's
/// designs, for an employee HR.Core says is in service and who holds no active card unless this request replaces it. Nothing about the card
/// comes from a form but the design: the serial is HR.Core's code service's, the expiry the design's (or the default), the status Active.
/// The replaced card (if any) stops being active, the card is added, the request is Processed and linked, its checklist marked and
/// <c>ICardIssued</c> staged (and <c>ICardRevoked</c> for the replaced card), in one transaction; what stops being active is saved before what becomes active (the partial unique index).
/// </summary>
public sealed class CardIssuanceService(
    IDCardDbContext db,
    ICodeGenerationClient codes,
    ICardHolderStatusCheck holders,
    IPolicyEnforceClient policy,
    IPublishEndpoint publish,
    TimeProvider clock,
    IOptions<CardIssuanceOptions> options,
    ILogger<CardIssuanceService> logger)
{
    /// <summary>The partial unique index: one active card for an employee in an agency.</summary>
    public const string OneActiveCardIndex = "UX_IssuedCards_OneActivePerEmployee";

    /// <summary>The unique index: a serial never repeats in an agency.</summary>
    public const string SerialIndex = "UX_IssuedCards_Serial";

    public async Task<CardIssueResult> IssueFromRequestAsync(Guid requestId, Guid? cardDesignId, Guid? actor, CancellationToken ct = default)
    {
        var request = await db.CardRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
            return new CardIssueResult(false, null, RequestMissing: true);
        if (request.IsCancelled)
            return CardIssueResult.Refused(CardIssuanceRules.CancelledMessage);
        if (request.IssuedCardId is not null || request.Status == CardRequestStatus.Processed)
            return CardIssueResult.Refused(CardIssuanceRules.AlreadyProcessedMessage);
        // PLAN-46: approved in the engine, by someone other than the requester, and linked to that approval.
        if (!CardIssuanceWorkflow.CanProcess(request.Status) || request.WorkflowInstanceId is null)
            return CardIssueResult.Refused(CardIssuanceRules.NotApprovedMessage);

        // PLAN-43/46/49: the policy is a signal here (its shadow row); it starts no instance.
        var policyResult = await policy.EnforceAsync(
            PolicyDomainFactsBuilders.ForIDCardRequest(request.Id, request.TenantId, request.Purpose.ToString(), "Process"), ct);
        if (!policyResult.Allowed)
            return CardIssueResult.Refused(policyResult.Decision.DenyReason ?? "مرفوض بسياسة البطاقة");

        if (cardDesignId is not Guid designId)
            return CardIssueResult.Refused(CardIssuanceRules.NoDesignMessage);
        // The tenant filter keeps the choice among the agency's designs.
        var design = await db.CardDesigns.AsNoTracking().FirstOrDefaultAsync(d => d.Id == designId, ct);
        if (design is null)
            return CardIssueResult.Refused(CardIssuanceRules.UnknownDesignMessage);

        IssuedCard? replaced = null;
        if (request.ReplacesCardId is Guid replacedId)
        {
            replaced = await db.IssuedCards.FirstOrDefaultAsync(c => c.Id == replacedId, ct);
            if (replaced is null || replaced.EmployeeId != request.EmployeeId)
                return CardIssueResult.Refused(CardIssuanceRules.ReplacedCardMismatchMessage);
        }

        var activeCards = await db.IssuedCards.AsNoTracking()
            .Where(c => c.EmployeeId == request.EmployeeId && c.Status == CardStatus.Active)
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (CardIssuanceRules.HoldsBlockingActiveCard(request.Purpose, request.ReplacesCardId, activeCards))
            return CardIssueResult.Refused(CardIssuanceRules.HoldsActiveCardMessage);

        // P-6: asked at the issue, of HR.Core; a failed answer is a refusal, never a yes.
        var standing = await holders.CheckAsync(request.EmployeeId, request.TenantId, ct);
        if (CardHolderRules.Refusal(standing) is { } notInService)
            return CardIssueResult.Refused(notInService);

        var (ok, serial, error) = await CodeGenerationGateway.GenerateOrErrorAsync(codes, CodeGenerationRequests.IdCardSerial(), ct);
        if (!ok || string.IsNullOrWhiteSpace(serial))
            return CardIssueResult.Refused(error ?? CardIssuanceRules.SerialUnavailableMessage);

        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var issueDay = DateOnly.FromDateTime(HrLocalTime.ToLocal(now, HrLocalTime.DefaultZone));
        var card = new IssuedCard
        {
            EmployeeId = request.EmployeeId,
            CardDesignId = design.Id,
            IssuedAt = now,
            ExpiresAt = CardIssuanceRules.ExpiryFor(issueDay, design.ValidityDays, settings.DefaultValidityMonths),
            Status = CardStatus.Active,
            SerialNumber = serial,
            RevokeSlaHours = Math.Max(1, settings.UrgentRevokeSlaHours),
            ReplacesCardId = request.ReplacesCardId,
        };

        try
        {
            await OutboxUnitOfWork.ExecuteAsync(db, async token =>
            {
                if (replaced is not null && CardIssuanceRules.ReplacedCardBecomes(replaced.Status) != replaced.Status)
                {
                    replaced.Status = CardStatus.Revoked;
                    replaced.RevokedAt = now;
                    replaced.RevokedBy = actor;
                    replaced.RevocationReasonCode = CardRevocationReasons.Replaced;
                    replaced.RevocationReason = CardIssuanceRules.ReplacedReason(serial);
                    if (await CardRequestDrafts.RequestOfCardAsync(db, replaced.Id, token) is Guid replacedRequest)
                        await CardRequestDrafts.MarkStepAsync(db, replacedRequest, CardChecklistStep.Revoked, actor, $"replaced-by:{serial}", token);
                    await CardRevokedMessages.StageAsync(publish, replaced, card.Id, token);
                    // The partial unique index is checked statement by statement: the old card stops being active first.
                    await db.SaveChangesAsync(token);
                }

                db.IssuedCards.Add(card);
                request.Status = CardRequestStatus.Processed;
                request.IssuedCardId = card.Id;
                await CardRequestDrafts.MarkStepAsync(db, request.Id, CardChecklistStep.Designed, actor, $"design:{design.Id:D}", token);
                await CardRequestDrafts.MarkStepAsync(db, request.Id, CardChecklistStep.Issued, actor, $"card:{serial}", token);

                await publish.Publish<ICardIssued>(new
                {
                    EmployeeId = card.EmployeeId,
                    IssuedCardId = card.Id,
                    SerialNumber = card.SerialNumber,
                    IssuedAt = card.IssuedAt,
                    CorrelationId = CorrelationIdFlow.Get()
                }, context => context.MessageId = DeterministicMessageId.For<ICardIssued>(card.Id), token);
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // PLAN-46: the request was processed or cancelled at the same moment; the card and its message were not saved.
            return CardIssueResult.Refused(CardIssuanceRules.ConcurrentMessage);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            logger.LogWarning("IDCard: the issue from request {RequestId} met the unique index {Index}; nothing was saved.", request.Id, unique.ConstraintName);
            // The same request processed at the same moment by another person: its own text, not the employee's other card.
            var processedMeanwhile = await db.CardRequests.AsNoTracking().AnyAsync(r => r.Id == request.Id && r.IssuedCardId != null, ct);
            return CardIssueResult.Refused(processedMeanwhile
                ? CardIssuanceRules.AlreadyProcessedMessage
                : unique.ConstraintName == OneActiveCardIndex
                    ? CardIssuanceRules.HoldsActiveCardMessage
                    : CardIssuanceRules.ConcurrentMessage);
        }

        logger.LogInformation("IDCard: card {CardId} issued from request {RequestId}.", card.Id, request.Id);
        return new CardIssueResult(true, null, card.Id);
    }
}
