namespace HRManagement.MessageContracts.Commands;

/// <summary>INT-003: party identifier for orchestrated journeys.</summary>
public static class ProcessParties
{
    // Separation
    public const string Payroll = "Payroll";
    public const string HrCore = "HR.Core";
    public const string IdCard = "IDCard";
    public const string AuthDirectory = "Auth.Directory";
    public const string AdminLogistics = "Admin.Logistics";
    public const string ItInfra = "IT.Infra";
    public const string Archive = "Records.Archive";
    public const string Contracts = "HR.Contracts";
    public const string Health = "HR.Health";
    public const string Movements = "HR.Movements";

    // Hire
    public const string Diwan = "Diwan";
}

public interface IExecuteSeparationParty
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string SeparationType { get; }
    DateTime EffectiveDate { get; }
    Guid? ContractId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    bool Compensate { get; }
    int RemainingLeaveDays { get; }
    string? SourceLegalRegimeId => null;
    string? PayrollRegimeCode => null;

    /// <summary>PLAN-63 (§1): the separation's administrative decision (<c>DEC-SEP-YYYY-#####</c>), carried to HR.Core's vacated position
    /// version. Null from a saga started before this release.</summary>
    string? DecisionNumber => null;

    /// <summary>PLAN-64 (§1): the service snapshot HR.Contracts took at the execution — the start of the counted service (HR.Core's service
    /// record), the interruption days, the leave balance prorated to the effective date and its basis. Null from a saga started before
    /// this release: Payroll's party then faults «رسالة فصل بلا لقطة خدمة».</summary>
    DateTime? ServiceStartDate => null;
    int? ServiceInterruptionDays => null;
    decimal? LeaveDaysBalance => null;
    string? LeaveBalanceBasis => null;

    int SchemaVersion => 4;
}

public interface ISeparationPartyCompleted
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string? EvidenceRef { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }

    /// <summary>
    /// PLAN-63 (§2): true when this acknowledges a compensation (the command's <c>Compensate</c>), false for an execution. The saga takes an
    /// acknowledgement in its own mode only; a service older than this release omits it (false), see
    /// <c>Sagas:Separation:LegacyCompensationAckParties</c>.
    /// </summary>
    bool Compensated => false;

    int SchemaVersion => 1;
}

public interface ISeparationPartyFaulted
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }

    /// <summary>PLAN-63 (§2): true when a compensation faulted. An execution's fault seen while the saga compensates undid nothing (the party
    /// rolled its work back) and is not an intervention of the compensation.</summary>
    bool Compensated => false;

    int SchemaVersion => 1;
}

public interface IStartSeparationSaga
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string SeparationType { get; }
    DateTime EffectiveDate { get; }
    Guid? ContractId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int RemainingLeaveDays { get; }
    string? SourceLegalRegimeId => null;
    string? PayrollRegimeCode => null;

    /// <summary>PLAN-63 (§1): the record's administrative decision number, kept on the saga and carried to every party.</summary>
    string? DecisionNumber => null;

    /// <summary>PLAN-64 (§1): the execution's service snapshot, kept on the saga and carried to every party (Payroll settles with it).</summary>
    DateTime? ServiceStartDate => null;
    int? ServiceInterruptionDays => null;
    decimal? LeaveDaysBalance => null;
    string? LeaveBalanceBasis => null;

    int SchemaVersion => 4;
}

public interface IResumeSeparationSaga
{
    Guid SeparationRecordId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ICancelSeparationSaga
{
    Guid SeparationRecordId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ISeparationPartyTimeout
{
    Guid SeparationRecordId { get; }
    string Party { get; }
    int SchemaVersion => 1;
}

public interface IExecuteHireParty
{
    Guid ServiceTransactionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    Guid? ContractId { get; }
    Guid? RecruitmentApplicationId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    bool Compensate { get; }
    int SchemaVersion => 1;
}

public interface IHirePartyCompleted
{
    Guid ServiceTransactionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string? EvidenceRef { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IHirePartyFaulted
{
    Guid ServiceTransactionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IStartHireSaga
{
    Guid ServiceTransactionId { get; }
    Guid EmployeeId { get; }
    Guid? ContractId { get; }
    Guid? RecruitmentApplicationId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IResumeHireSaga
{
    Guid ServiceTransactionId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ICancelHireSaga
{
    Guid ServiceTransactionId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IHirePartyTimeout
{
    Guid ServiceTransactionId { get; }
    string Party { get; }
    int SchemaVersion => 1;
}

public interface IExecuteTransferParty
{
    Guid TransferRequestId { get; }
    Guid EmployeeId { get; }
    Guid FromOrgUnitId { get; }
    Guid ToOrgUnitId { get; }
    string Party { get; }
    DateTime ExecutedAt { get; }
    /// <summary>Sent empty since PLAN-73 and read by nobody: Payroll computes the pay effect from the target grade (D-MOV-5).</summary>
    decimal? SalaryChange { get; }

    /// <summary>Sent empty since PLAN-73 and read by nobody: a transfer applies no allowance (D-73-1).</summary>
    decimal? AllowanceChange { get; }
    string? PayrollRegimeCode => null;
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    bool Compensate { get; }

    /// <summary>PLAN-73: the decision's effective date. Null in an earlier version: Payroll takes <see cref="ExecutedAt"/>'s day.</summary>
    DateOnly? EffectiveDate => null;

    /// <summary>PLAN-73: the grade the request names (empty: the same grade).</summary>
    string? TargetPayGradeCode => null;

    /// <summary>PLAN-73 (P-9): the estimate stored with the approval — the new grade, base and start — for Payroll's comparison at the
    /// execution; never an instruction to pay.</summary>
    string? ApprovedPayGradeCode => null;
    decimal? ApprovedBaseSalary => null;
    DateOnly? ApprovedPayStartsFrom => null;

    int SchemaVersion => 3;
}

public interface ITransferPartyCompleted
{
    Guid TransferRequestId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string? EvidenceRef { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ITransferPartyFaulted
{
    Guid TransferRequestId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IStartTransferSaga
{
    Guid TransferRequestId { get; }
    Guid EmployeeId { get; }
    Guid FromOrgUnitId { get; }
    Guid ToOrgUnitId { get; }
    DateTime ExecutedAt { get; }

    /// <summary>Sent empty since PLAN-73 (the execution takes no amount).</summary>
    decimal? SalaryChange { get; }

    /// <summary>Sent empty since PLAN-73 (D-73-1).</summary>
    decimal? AllowanceChange { get; }
    string? SourceLegalRegimeId => null;
    string? TargetLegalRegimeId => null;
    string? TransitionDecisionRef => null;
    string? ConditionCode => null;
    string? ConflictNotes => null;
    string? CorrelationId { get; }
    Guid? TenantId { get; }

    /// <summary>PLAN-73: the decision's effective date.</summary>
    DateOnly? EffectiveDate => null;

    /// <summary>PLAN-73: the grade the request names (empty: the same grade).</summary>
    string? TargetPayGradeCode => null;

    /// <summary>PLAN-73 (P-9): the estimate stored with the approval, for Payroll's comparison at the execution.</summary>
    string? ApprovedPayGradeCode => null;
    decimal? ApprovedBaseSalary => null;
    DateOnly? ApprovedPayStartsFrom => null;

    int SchemaVersion => 3;
}

public interface IResumeTransferSaga
{
    Guid TransferRequestId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ICancelTransferSaga
{
    Guid TransferRequestId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ITransferPartyTimeout
{
    Guid TransferRequestId { get; }
    string Party { get; }
    int SchemaVersion => 1;
}

public interface IExecuteSecondmentParty
{
    Guid SecondmentRequestId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    DateTime ActivatedAt { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    bool Compensate { get; }

    /// <summary>PLAN-73: the secondment period's first day. Null in an earlier version: Payroll takes <see cref="ActivatedAt"/>'s day.</summary>
    DateOnly? StartDate => null;

    int SchemaVersion => 2;
}

public interface ISecondmentPartyCompleted
{
    Guid SecondmentRequestId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string? EvidenceRef { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ISecondmentPartyFaulted
{
    Guid SecondmentRequestId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IStartSecondmentSaga
{
    Guid SecondmentRequestId { get; }
    Guid EmployeeId { get; }
    DateTime ActivatedAt { get; }
    string HostOrg { get; }
    DateTime EndDate { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }

    /// <summary>PLAN-73: the secondment period's first day, passed to the parties.</summary>
    DateOnly? StartDate => null;

    int SchemaVersion => 2;
}

public interface IResumeSecondmentSaga
{
    Guid SecondmentRequestId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ICancelSecondmentSaga
{
    Guid SecondmentRequestId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ISecondmentPartyTimeout
{
    Guid SecondmentRequestId { get; }
    string Party { get; }
    int SchemaVersion => 1;
}

/// <summary>INT-003: open a human intervention row in the owning service.</summary>
public interface IProcessInterventionRequested
{
    string SagaType { get; }
    Guid CorrelationId { get; }
    string Reason { get; }
    string? FailedParty { get; }
    Guid? TenantId { get; }
}

/// <summary>
/// PLAN-74 (P-7): starts a promotion's execution — staged by <c>PromotionRequestsController.Execute</c> through the outbox inside the guard,
/// after the last checks. One saga per execution attempt (<see cref="ExecutionId"/>; the first attempt is the request's own id). The
/// request stays «معتمد» while it runs; the saga publishes <c>IPromotionExecuted</c> when Payroll, its one party, has acknowledged.
/// </summary>
public interface IStartPromotionSaga
{
    Guid PromotionRequestId { get; }
    Guid ExecutionId { get; }
    Guid EmployeeId { get; }
    DateTime ExecutedAt { get; }
    DateOnly EffectiveDate { get; }
    string FromGradeCode { get; }
    string ToGradeCode { get; }
    int? GradeStep { get; }
    string? SourceLegalRegimeId { get; }
    string TransitionDecisionRef { get; }
    Guid? HeldPositionId { get; }
    string? HeldPositionCode { get; }

    /// <summary>The estimate stored with the approval, for Payroll's comparison at the execution; never an instruction to pay.</summary>
    string? ApprovedPayGradeCode { get; }
    decimal? ApprovedBaseSalary { get; }
    DateOnly? ApprovedPayStartsFrom { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

/// <summary>PLAN-74 (P-7, P-8): the promotion saga's command to a party (Payroll applies, or with <see cref="Compensate"/> undoes).</summary>
public interface IExecutePromotionParty
{
    Guid PromotionRequestId { get; }
    Guid ExecutionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    DateTime ExecutedAt { get; }
    DateOnly EffectiveDate { get; }
    string FromGradeCode { get; }
    string ToGradeCode { get; }
    string? ApprovedPayGradeCode { get; }
    decimal? ApprovedBaseSalary { get; }
    DateOnly? ApprovedPayStartsFrom { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    bool Compensate { get; }
    int SchemaVersion => 1;
}

/// <summary>PLAN-74 (P-7): a party's acknowledgement; <see cref="Compensated"/> says which mode it acknowledges.</summary>
public interface IPromotionPartyCompleted
{
    Guid PromotionRequestId { get; }
    Guid ExecutionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string? EvidenceRef { get; }
    bool Compensated { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

/// <summary>PLAN-74 (P-7): a party's refusal, with its reason (shown on the request's page through the intervention).</summary>
public interface IPromotionPartyFaulted
{
    Guid PromotionRequestId { get; }
    Guid ExecutionId { get; }
    Guid EmployeeId { get; }
    string Party { get; }
    string Reason { get; }
    bool Compensated { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IResumePromotionSaga
{
    Guid ExecutionId { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface ICancelPromotionSaga
{
    Guid ExecutionId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

public interface IPromotionPartyTimeout
{
    Guid ExecutionId { get; }
    string Party { get; }
    int SchemaVersion => 1;
}
