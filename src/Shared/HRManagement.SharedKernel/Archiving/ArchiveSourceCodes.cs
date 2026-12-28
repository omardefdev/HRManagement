namespace HRManagement.SharedKernel.Archiving;

/// <summary>
/// PLAN-81 (P-8, P-9): the codes of the four kinds of record HR.Contracts waits for the archive to keep, as the archive names them
/// (<c>ArchiveItem.SourceType</c>): in the archive's answer (<c>ITransactionArchived.SourceType</c>) and in a request sent again
/// (<c>IArchiveTransactionRequested.SourceType</c>).
/// </summary>
public static class ArchiveSourceCodes
{
    /// <summary>A hire; its source is HR.Contracts' transaction.</summary>
    public const string Hire = "hire";

    /// <summary>A separation; its source is the separation's record.</summary>
    public const string Separation = "separation";

    /// <summary>An approved leave; its source is the request.</summary>
    public const string LeaveApproval = "leave-approval";

    /// <summary>An approved advance; its source is the request.</summary>
    public const string AdvanceApproval = "advance-approval";
}
