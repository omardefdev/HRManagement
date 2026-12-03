namespace HR.Contracts.Application.Abstractions;

/// <summary>FUN-002-B: cross-service gate (legal hold). PLAN-42: at creation and at publication, and a failed check refuses.</summary>
public interface IEmployeeLifecycleGate
{
    Task<SeparationGateResult> AssertCanStartSeparationAsync(Guid employeeId, CancellationToken ct);

    Task<SeparationGateResult> AssertCanPublishSeparationAsync(Guid employeeId, CancellationToken ct);
}

/// <summary>
/// PLAN-61 (P-7): why a separation was refused, beside its Arabic message. An inbound request judges by the kind, never by the text: an
/// employee missing, unknown or whose service ended is refused for good; a refusal a person can fix, or that may pass, goes back to the
/// broker's retry and error path.
/// </summary>
public enum SeparationRefusalKind
{
    None,
    EmployeeMissing,
    EmployeeUnknown,
    ServiceEnded,
    LegalHold,
    /// <summary>HR.Core did not answer (or answered without the hold, the status or the regime).</summary>
    Unverified,
    OpenRecord,
    /// <summary>The same inbound source already opened a record (a redelivery, or a concurrent second delivery that met the index).</summary>
    SourceAlreadyRecorded,
    ContractNotEmployees,
    ContractChoiceRequired,
    TypeNotAllowed,
    NoRegime,
    PendingLegalReview,
    NoticeTooShort,
    EvidenceMissing,
    FinalityMissing
}

public static class SeparationRefusalKinds
{
    /// <summary>The refusals no retry can change: the request names nobody, or nobody HR.Core knows, or a person whose service has ended.</summary>
    public static bool IsPermanentForInbound(SeparationRefusalKind kind) =>
        kind is SeparationRefusalKind.EmployeeMissing or SeparationRefusalKind.EmployeeUnknown or SeparationRefusalKind.ServiceEnded;
}

/// <summary>The gate's answer: allowed, or refused with its message and its kind. It deconstructs as PLAN-42's pair.</summary>
public readonly record struct SeparationGateResult(bool Allowed, string? Error, SeparationRefusalKind Kind)
{
    public static SeparationGateResult Allow { get; } = new(true, null, SeparationRefusalKind.None);

    public static SeparationGateResult Refuse(SeparationRefusalKind kind, string message) => new(false, message, kind);

    public void Deconstruct(out bool allowed, out string? error)
    {
        allowed = Allowed;
        error = Error;
    }
}
