namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-77 (P-7, G-IDA-04): a card stopped being valid — revoked by a person on its page, by the urgent path, or by its substitute's issue.
/// Staged in the save that revokes it; its message id from the card (<c>DeterministicMessageId.For&lt;ICardRevoked&gt;(IssuedCardId)</c>). Why
/// is a code (<c>revoked</c>, <c>urgent</c>, <c>replaced</c>), never the text a person wrote. The tenant travels in the header. A separation's
/// revocation publishes nothing new: its saga tells every party. No consumer yet (IDA-I reads it for doors and verification).
/// </summary>
public interface ICardRevoked
{
    Guid IssuedCardId { get; }
    Guid EmployeeId { get; }
    string SerialNumber { get; }
    DateTime RevokedAt { get; }
    string ReasonCode { get; }

    /// <summary>The substitute, when the card was replaced.</summary>
    Guid? ReplacedByCardId { get; }

    string? CorrelationId { get; }
    int SchemaVersion { get; }
}
