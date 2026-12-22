namespace HRManagement.MessageContracts.Events;



public interface IDisciplinaryActionTaken

{

    Guid EmployeeId { get; }

    string ActionType { get; }

    DateTime IssuedAt { get; }

    string? Notes { get; }

    Guid? ComplaintId { get; }

    Guid? CorrelationId { get; }

    string SourceSystem { get; }

    int PenaltyDays { get; }

    Guid ActionId { get; }



    Guid? TenantId => null;




    /// <summary>PLAN-76 (P-6): the sanction's frozen effect; absent for a decision with no type of the catalogue (made before PLAN-76).
    /// A consumer knows a typed message by this member being present.</summary>
    DisciplinaryEffectDto? Effect => null;

    /// <summary>PLAN-76 (P-6): the effect's day — the day the message was staged (finality's, or an expedited execution's approval's), in
    /// Damascus's calendar; every period of the effect counts from it.</summary>
    DateOnly? EffectFrom => null;

    int SchemaVersion => 1;

}

