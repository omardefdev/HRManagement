using HRManagement.SharedKernel.Legal;
using HR.Movements.Domain.Entities;

namespace HR.Movements.Infrastructure.Services;

/// <summary>SYR-008: validates service regime fields on movement requests.</summary>
public static class MovementRegimeValidationService
{
    public const string TransferMovementCode = "transfer";

    public static string? ValidateTransferRegimeFields(TransferRequest transfer)
    {
        var preserveError = ServiceRegimeMovementRules.ValidateRegimeChangeFields(
            TransferMovementCode,
            transfer.TargetLegalRegimeId,
            transfer.TransitionDecisionRef);
        if (preserveError is not null)
            return preserveError;

        return ServiceRegimeMovementRules.ValidateCrossRegimeDecisionRequired(
            transfer.SourceLegalRegimeId,
            transfer.TargetLegalRegimeId,
            transfer.TransitionDecisionRef);
    }

    public static string? ValidatePreservingMovement(string movementCode, string? targetRegimeId) =>
        ServiceRegimeMovementRules.ValidateRegimeChangeFields(movementCode, targetRegimeId, null);

    /// <summary>PLAN-72: one definition, shared with the conflict rules (a pending promotion meets a cross-regime transfer).</summary>
    public static bool IsCrossRegimeTransfer(TransferRequest transfer) =>
        HR.Movements.Domain.Services.MovementConflictRules.IsCrossRegime(transfer.SourceLegalRegimeId, transfer.TargetLegalRegimeId);
}
