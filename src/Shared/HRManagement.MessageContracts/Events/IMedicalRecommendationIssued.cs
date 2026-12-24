namespace HRManagement.MessageContracts.Events;



public interface IMedicalRecommendationIssued

{

    Guid EmployeeId { get; }

    string RecommendationType { get; }

    /// <summary>
    /// Deprecated (DEP-2026-005, PLAN-79 P-7): sent empty and read by no consumer — no clinical text leaves HR.Health. It stays in the
    /// contract until its window ends (REL-004); Tbh079ContractTextGuardTests keeps both true.
    /// </summary>
    string Details { get; }

    DateTime IssuedAt { get; }



    Guid? ReportId => null;

    DateOnly? CommitteeDate => null;

    string? RecommendationEnum => null;

    Guid? CorrelationId => null;

    string? SourceSystem => null;

    Guid RecommendationId { get; }



    Guid? TenantId => null;




    int SchemaVersion => 2;

}

