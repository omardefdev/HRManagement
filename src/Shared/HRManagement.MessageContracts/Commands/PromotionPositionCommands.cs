namespace HRManagement.MessageContracts.Commands;

/// <summary>
/// PLAN-74 (P-6): HR.Movements asks HR.Core to hold a free funded position of the target grade for an approved promotion — staged in the
/// outbox with the approval. HR.Core takes the nearest free position (the employee's unit, then its ancestors, then by code) under its
/// unique indexes and answers <see cref="IPromotionPositionHeld"/> or <see cref="IPromotionPositionHoldRefused"/>. Idempotent by the request.
/// </summary>
public interface IHoldPromotionPosition
{
    Guid PromotionRequestId { get; }
    Guid EmployeeId { get; }
    string ToGradeCode { get; }
    DateOnly EffectiveDate { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

/// <summary>PLAN-74 (P-6): HR.Core held this position for the promotion.</summary>
public interface IPromotionPositionHeld
{
    Guid PromotionRequestId { get; }
    Guid EmployeeId { get; }
    Guid FundedPositionId { get; }
    string PositionCode { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

/// <summary>PLAN-74 (P-6): HR.Core held nothing (no free position is left in the target grade, or the request was released before).</summary>
public interface IPromotionPositionHoldRefused
{
    Guid PromotionRequestId { get; }
    Guid EmployeeId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}

/// <summary>
/// PLAN-74 (P-6, P-10): a rejection or a cancellation releases what the promotion holds — staged with the decision. A release of nothing is
/// recorded, so a hold that arrives after it takes nothing.
/// </summary>
public interface IReleasePromotionPosition
{
    Guid PromotionRequestId { get; }
    Guid EmployeeId { get; }
    string Reason { get; }
    string? CorrelationId { get; }
    Guid? TenantId { get; }
    int SchemaVersion => 1;
}
