namespace HRManagement.MessageContracts.Events;

public interface IMissionApproved
{
    Guid MissionFileId { get; }
    Guid EmployeeId { get; }
    string Destination { get; }
    DateTime StartDate { get; }
    DateTime EndDate { get; }
    Guid CorrelationId { get; }
    string SourceSystem { get; }

    Guid? TenantId => null;

    /// <summary>PLAN-80 (P-6, REL-004 additive): the administrative decision's number; set by HR.Training from PLAN-80, null before.</summary>
    string? DecisionNumber => null;

    /// <summary>PLAN-80 (P-6, REL-004 additive): the administrative decision's day; set by HR.Training from PLAN-80, null before.</summary>
    DateOnly? DecisionDate => null;


    int SchemaVersion => 1;
}
