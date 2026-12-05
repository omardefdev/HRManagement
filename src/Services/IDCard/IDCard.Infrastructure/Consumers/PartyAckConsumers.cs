using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace IDCard.Infrastructure.Consumers;

/// <summary>
/// The separation's IDCard party: the leaver's live cards (Active, Lost) are revoked urgently. PLAN-63 (§2, P-7): each card it revokes
/// carries the separation and what it was before; the compensation gives back exactly that on the cards this separation marked — never
/// on another card of the employee (an older lost card stays lost, an older revocation stays).
/// </summary>
public class SeparationPartyAckConsumer(IDCardDbContext db)
    : SeparationPartyAckConsumerBase(ProcessParties.IdCard)
{
    protected override async Task<string?> ExecuteAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var employeeId = m.EmployeeId;
        var cards = await db.IssuedCards
            .Where(c => c.EmployeeId == employeeId && (c.Status == CardStatus.Active || c.Status == CardStatus.Lost))
            .ToListAsync(context.CancellationToken);

        foreach (var card in cards)
        {
            card.RevokedBySeparationId = m.SeparationRecordId;
            card.StatusBeforeSeparation = card.Status;
            card.RevokedAtBeforeSeparation = card.RevokedAt;
            card.UrgentRevokeBeforeSeparation = card.UrgentRevoke;
            card.Status = CardStatus.Revoked;
            card.RevokedAt ??= DateTime.UtcNow;
            card.UrgentRevoke = true;
        }

        if (cards.Count > 0)
            await db.SaveChangesAsync(context.CancellationToken);

        return cards.Count > 0 ? $"idcard:revoked:{cards.Count}" : "idcard:ack-noop";
    }

    protected override async Task<string?> CompensateAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var cards = await db.IssuedCards
            .Where(c => c.EmployeeId == m.EmployeeId && c.RevokedBySeparationId == m.SeparationRecordId)
            .ToListAsync(context.CancellationToken);

        foreach (var card in cards)
        {
            card.Status = card.StatusBeforeSeparation ?? card.Status;
            card.RevokedAt = card.RevokedAtBeforeSeparation;
            card.UrgentRevoke = card.UrgentRevokeBeforeSeparation ?? false;
            card.RevokedBySeparationId = null;
            card.StatusBeforeSeparation = null;
            card.RevokedAtBeforeSeparation = null;
            card.UrgentRevokeBeforeSeparation = null;
        }

        if (cards.Count > 0)
            await db.SaveChangesAsync(context.CancellationToken);

        return cards.Count > 0 ? $"idcard:compensate-restored:{cards.Count}" : "idcard:compensate-noop";
    }
}

public class HirePartyAckConsumer() : HirePartyAckConsumerBase(ProcessParties.IdCard);
