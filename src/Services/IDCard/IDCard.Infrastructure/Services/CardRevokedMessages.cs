using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using IDCard.Domain.Entities;
using MassTransit;

namespace IDCard.Infrastructure.Services;

/// <summary>PLAN-77 (P-7): <c>ICardRevoked</c> for a card just revoked, staged in the outbox; its caller saves it with the card.</summary>
public static class CardRevokedMessages
{
    [StagesOutboxMessages]
    public static Task StageAsync(IPublishEndpoint publish, IssuedCard card, Guid? replacedBy, CancellationToken ct) =>
        publish.Publish<ICardRevoked>(new
        {
            IssuedCardId = card.Id,
            EmployeeId = card.EmployeeId,
            SerialNumber = card.SerialNumber,
            RevokedAt = card.RevokedAt ?? throw new InvalidOperationException("A card is revoked before its message is staged."),
            ReasonCode = card.RevocationReasonCode ?? throw new InvalidOperationException("A revoked card carries its reason's code."),
            ReplacedByCardId = replacedBy,
            CorrelationId = CorrelationIdFlow.Get(),
            SchemaVersion = 1
        }, context => context.MessageId = DeterministicMessageId.For<ICardRevoked>(card.Id), ct);
}
