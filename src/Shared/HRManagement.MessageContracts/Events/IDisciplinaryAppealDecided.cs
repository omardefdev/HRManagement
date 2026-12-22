namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-75 (P-8): the appeal of a disciplinary decision was decided — upheld, modified to a lighter type, or revoked. Staged with the
/// appeal's decision, once (its message id comes from the appeal). <see cref="EffectPublished"/> says whether the decision's effect
/// (<see cref="IDisciplinaryActionTaken"/>) had been published before the appeal was decided (an expedited decision, or one from before
/// PLAN-75): PLAN-76 compensates such an effect when the appeal modified or revoked it.
/// </summary>
public interface IDisciplinaryAppealDecided
{
    Guid? TenantId { get; }

    Guid AppealId { get; }

    /// <summary>The disciplinary decision (the action's id, as <see cref="IDisciplinaryActionTaken.ActionId"/>).</summary>
    Guid ActionId { get; }

    Guid EmployeeId { get; }

    /// <summary>Upheld, Modified or Revoked.</summary>
    string Outcome { get; }

    /// <summary>The decision's type as approved.</summary>
    string ActionType { get; }

    /// <summary>The lighter type of a modified decision; empty otherwise.</summary>
    string? SubstituteActionType { get; }

    bool EffectPublished { get; }

    DateTime DecidedAt { get; }

    string SourceSystem { get; }

    /// <summary>PLAN-76 (P-6): the effect published before the appeal carried a sanction of the catalogue (<see cref="IDisciplinaryActionTaken.Effect"/>):
    /// the services that applied it bring it to <see cref="StandingEffect"/>. False for a decision from before PLAN-76.</summary>
    bool EffectHadSnapshot => false;

    /// <summary>PLAN-76 (P-6): the effect that stands after the appeal — the substitute's for «modified»; absent for «revoked» (nothing stands)
    /// and for «upheld» (nothing changes).</summary>
    DisciplinaryEffectDto? StandingEffect => null;

    int SchemaVersion => 1;
}
