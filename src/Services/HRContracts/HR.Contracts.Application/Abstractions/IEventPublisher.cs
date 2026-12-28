using HRManagement.ServiceDefaults.Messaging;
using HR.Contracts.Domain.Entities;



namespace HR.Contracts.Application.Abstractions;



public interface IEventPublisher

{

    [StagesOutboxMessages]
    Task PublishContractActivatedAsync(Contract contract, CancellationToken ct);

    [StagesOutboxMessages]
    Task PublishCommencementRecordedAsync(Guid transactionId, Guid employeeId, DateOnly startDate, string? correlationId, CancellationToken ct);

    [StagesOutboxMessages]
    Task PublishConfirmationApprovedAsync(Guid transactionId, Guid employeeId, Guid contractId, string result, string? correlationId, CancellationToken ct);

    [StagesOutboxMessages]
    Task PublishLeaveApprovedAsync(Guid transactionId, Guid leaveRequestId, Guid employeeId, Guid approvedBy, string? correlationId, CancellationToken ct, string? leaveType = null, DateOnly? startDate = null, DateOnly? endDate = null, int durationDays = 0);

    [StagesOutboxMessages]
    Task PublishLeaveCancelledAsync(Guid transactionId, Guid leaveRequestId, Guid employeeId, Guid cancelledBy, string? correlationId, CancellationToken ct, string? leaveType = null, DateOnly? startDate = null, DateOnly? endDate = null, int durationDays = 0);

    [StagesOutboxMessages]
    Task PublishAdvanceApprovedAsync(Guid transactionId, Guid advanceRequestId, Guid employeeId, decimal amount, Guid approvedBy, string? correlationId, CancellationToken ct, decimal monthlyInstallment = 0, int numberOfInstallments = 0);

    [StagesOutboxMessages]
    Task PublishJobUpdateAppliedAsync(Guid transactionId, Guid decisionId, Guid employeeId, string decisionNumber, string subject, string? correlationId, CancellationToken ct);

    [StagesOutboxMessages]
    Task PublishTransactionArchivedAsync(Guid transactionId, Guid employeeId, string archiveRef, string? correlationId, CancellationToken ct);

    /// <summary>PLAN-81 (P-9): asks the archive again for a completed transaction it has not answered for.</summary>
    [StagesOutboxMessages]
    Task PublishArchiveTransactionRequestedAsync(Guid transactionId, Guid employeeId, string sourceType, Guid sourceId, DateTime completedAt, CancellationToken ct);

    [StagesOutboxMessages]
    Task PublishSeparationCompletedAsync(Guid employeeId, string separationType, DateOnly effectiveDate, CancellationToken ct, Guid? contractId = null, Guid? separationRecordId = null);

    /// <summary>INT-003: start separation process manager (replaces immediate fan-out).</summary>
    [StagesOutboxMessages]
    Task StartSeparationSagaAsync(
        Guid separationRecordId,
        Guid employeeId,
        string separationType,
        DateOnly effectiveDate,
        CancellationToken ct,
        Guid? contractId = null,
        int remainingLeaveDays = 0,
        string? sourceLegalRegimeId = null,
        string? payrollRegimeCode = null,
        string? decisionNumber = null,
        SeparationServiceSnapshot? service = null);

    /// <summary>
    /// FUN-002 / PLAN-63 (P-6): the cancel of an executing separation — its parties compensated by marker, the record told the end. Its one
    /// caller is <c>CancelSeparationHandler</c> (the record's page and the intervention's cancel both go through it).
    /// </summary>
    [StagesOutboxMessages]
    Task CancelSeparationSagaAsync(
        Guid separationRecordId,
        string reason,
        CancellationToken ct);

    [StagesOutboxMessages]
    Task StartHireSagaAsync(
        Guid serviceTransactionId,
        Guid employeeId,
        Guid? contractId,
        CancellationToken ct,
        Guid? recruitmentApplicationId = null);

    [StagesOutboxMessages]
    Task PublishHireCaseCompletedAsync(Guid employeeId, Guid serviceTransactionId, Guid? contractId, CancellationToken ct, Guid? recruitmentApplicationId = null);

    /// <summary>
    /// FUN-029: open an intervention (IProcessInterventionRequested → ProcessInterventions) outside the saga — unresolved
    /// hire contract type, overdue commencement. Default no-op keeps the test doubles compiling; the MassTransit
    /// publisher implements it.
    /// </summary>
    [StagesOutboxMessages]
    Task PublishProcessInterventionRequestedAsync(
        string sagaType,
        Guid correlationId,
        string reason,
        string? failedParty,
        Guid? tenantId,
        CancellationToken ct) => Task.CompletedTask;

}

/// <summary>PLAN-64 (§1): the service snapshot an execution carries to the saga and its parties (messages v4).</summary>
public sealed record SeparationServiceSnapshot(DateOnly? ServiceStartDate, int ServiceInterruptionDays, decimal LeaveDaysBalance, string LeaveBalanceBasis);
