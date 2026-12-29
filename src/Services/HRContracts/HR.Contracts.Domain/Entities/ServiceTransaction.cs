using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

public class ServiceTransaction : AuditableEntity
{
    private static readonly IReadOnlyDictionary<ServiceTransactionState, ServiceTransactionState[]> AllowedTransitions =
        new Dictionary<ServiceTransactionState, ServiceTransactionState[]>
        {
            [ServiceTransactionState.Draft] = [ServiceTransactionState.Submitted, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.Submitted] = [ServiceTransactionState.UnderReview, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.UnderReview] = [ServiceTransactionState.NeedsInfo, ServiceTransactionState.InProcess, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.NeedsInfo] = [ServiceTransactionState.UnderReview, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.InProcess] = [ServiceTransactionState.PendingApproval, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.PendingApproval] = [ServiceTransactionState.Approved, ServiceTransactionState.Rejected, ServiceTransactionState.InProcess],
            [ServiceTransactionState.Rejected] = [ServiceTransactionState.InProcess, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.Approved] = [ServiceTransactionState.Executing, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.Executing] = [ServiceTransactionState.PostProcessing, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.PostProcessing] = [ServiceTransactionState.Completed, ServiceTransactionState.Cancelled],
            [ServiceTransactionState.Completed] = [ServiceTransactionState.Archived],
            [ServiceTransactionState.Archived] = [],
            [ServiceTransactionState.Cancelled] = []
        };

    public Guid EmployeeId { get; set; }
    public ServiceTransactionType TransactionType { get; set; }
    public ServiceTransactionState State { get; private set; } = ServiceTransactionState.Draft;
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
    public Guid? CurrentApproverId { get; set; }

    // ── FUN-029: explicit recruitment lineage (was parsed from Notes) and hire tracking.

    public Guid? RecruitmentApplicationId { get; set; }

    public Guid? RequisitionId { get; set; }

    public Guid? OfferLetterId { get; set; }

    /// <summary>FUN-029 (J): expected start date from the hire event; drives the commencement watch.</summary>
    public DateOnly? ExpectedStartDate { get; set; }

    /// <summary>FUN-029 (I3): the appointment decision issued for this hire.</summary>
    public Guid? AppointmentDecisionId { get; set; }

    /// <summary>FUN-029 (J): set once when commencement is overdue (intervention published).</summary>
    public DateTime? CommencementOverdueAt { get; set; }

    /// <summary>
    /// FUN-029 (F3): offer terms (JSON <c>ContractOfferTerms</c>) kept while no contract type matched, so the manual
    /// "create pending contract" action can use them. Null once the contract exists.
    /// </summary>
    public string? PendingContractTerms { get; set; }

    /// <summary>
    /// PLAN-60 (G-SEP-11): the separation record this transaction belongs to. Every lookup of a separation's transaction goes by it, and
    /// its state is moved only with the record's status (<c>SeparationStatusSync</c>), never by hand.
    /// </summary>
    public Guid? SeparationRecordId { get; set; }

    /// <summary>
    /// PLAN-81 (P-8): when the work ended — the move to <see cref="ServiceTransactionState.Completed"/>, and for a hire the end of its saga
    /// (<see cref="EndHire"/>): the publish sets a hire's state before its saga has run, so a hire without this one is still running.
    /// </summary>
    public DateTime? CompletedAt { get; private set; }

    /// <summary>PLAN-81 (P-8): when the archive made the item it answered with.</summary>
    public DateTime? ArchivedAt { get; private set; }

    /// <summary>PLAN-81 (P-8): the reference of the archive's item; null until the archive has answered.</summary>
    public string? ArchiveReference { get; private set; }

    public ICollection<ServiceTransactionStateHistory> StateHistory { get; set; } = new List<ServiceTransactionStateHistory>();

    /// <summary>PLAN-81 (P-8): the longest reference the archive gives.</summary>
    public const int ArchiveReferenceMaxLength = 100;

    public const string ArchivedByAnswerMessage = "تُؤرشف هذه المعاملة آلياً حين يؤكد الأرشيف حفظها.";

    /// <summary>
    /// PLAN-81 (P-8): a hire, a separation, a leave or an advance: Records.Archive keeps its record and answers, and only that answer archives it.
    /// Nothing archives a confirmation or a job update: a person does.
    /// </summary>
    public static bool IsArchivedByAnswer(ServiceTransactionType type) =>
        type is ServiceTransactionType.Appointment or ServiceTransactionType.Separation or ServiceTransactionType.LeaveAdvance;

    /// <summary>
    /// PLAN-81 (P-8): the archive's answer. The reference and the time are kept first, whatever the state — the answer may come before the
    /// work's end — and the transaction is archived if its work is done. A second answer changes nothing.
    /// </summary>
    public void KeepArchiveAnswer(string reference, DateTime archivedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (ArchiveReference is null)
        {
            ArchiveReference = reference.Trim();
            ArchivedAt = archivedAt;
        }

        ArchiveWhenAnswered();
    }

    /// <summary>PLAN-81 (P-8): a completed transaction the archive has answered for is archived; any other stays as it is.</summary>
    public void ArchiveWhenAnswered()
    {
        if (State == ServiceTransactionState.Completed && ArchiveReference is not null)
            MoveTo(ServiceTransactionState.Archived, null, $"أكد الأرشيف الحفظ — المرجع {ArchiveReference} (النظام)");
    }

    /// <summary>PLAN-81 (P-8): the hire's saga ended: every party did its part. The first end stands.</summary>
    public void EndHire(DateTime endedAt)
    {
        if (TransactionType == ServiceTransactionType.Appointment)
            CompletedAt ??= endedAt;
    }

    /// <summary>Whether <see cref="MoveTo"/> accepts <paramref name="next"/> from <paramref name="current"/>.</summary>
    public static bool CanMove(ServiceTransactionState current, ServiceTransactionState next) =>
        AllowedTransitions.TryGetValue(current, out var allowed) && allowed.Contains(next);

    /// <summary>
    /// PLAN-60: a history row for an event of the owning record that leaves the transaction's state as it is (for instance a separation
    /// waiting for an intervention while its transaction stays Executing), so every transition of the record has its row and its actor.
    /// </summary>
    public void AppendHistory(Guid? byUserId, string reason) =>
        StateHistory.Add(new ServiceTransactionStateHistory
        {
            TransactionId = Id,
            FromState = State,
            ToState = State,
            ChangedBy = byUserId,
            Reason = reason
        });

    public void MoveTo(ServiceTransactionState nextState, Guid? byUserId, string? reason = null)
    {
        if (State == nextState)
        {
            return;
        }

        if (!AllowedTransitions.TryGetValue(State, out var allowed) || !allowed.Contains(nextState))
        {
            throw new InvalidOperationException($"Invalid state transition from {State} to {nextState}.");
        }

        if (nextState == ServiceTransactionState.Archived && ArchiveReference is null && IsArchivedByAnswer(TransactionType))
            throw new InvalidOperationException(ArchivedByAnswerMessage);

        StateHistory.Add(new ServiceTransactionStateHistory
        {
            TransactionId = Id,
            FromState = State,
            ToState = nextState,
            ChangedBy = byUserId,
            Reason = reason
        });

        State = nextState;
        if (nextState == ServiceTransactionState.Completed && TransactionType != ServiceTransactionType.Appointment)
            CompletedAt ??= DateTime.UtcNow;
    }
}
