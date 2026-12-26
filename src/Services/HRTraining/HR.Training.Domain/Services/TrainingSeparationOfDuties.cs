namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-80 (P-4, G-TBH-05): who decides is not who made the thing decided. Each rule compares the acting user (the token's subject) with
/// the makers the record keeps — never with a posted value. A maker that is empty, or that is not a user of the platform (a row from
/// before this plan, whose <c>NominatedBy</c> is an employee's id), matches no user, so such a row passes. An actor that is unknown
/// never decides.
/// </summary>
public static class TrainingSeparationOfDuties
{
    public const string NominationSameActor = "لا يبتّ في الترشيح من قدّمه";
    public const string PlanSameActor = "لا يعتمد الخطة من أعدّها";
    public const string MissionSameActor = "لا يعتمد الإيفاد من أنشأه أو راجعه";
    public const string UnknownActor = "تعذّر تحديد المستخدم الذي ينفّذ الإجراء";

    /// <summary>A nomination is approved or rejected by someone who did not make it.</summary>
    public static bool MayDecideNomination(Guid? actor, Guid? nominatedBy) => actor is Guid a && a != Guid.Empty && nominatedBy != a;

    /// <summary>A plan is approved by someone who neither created it nor last edited it.</summary>
    public static bool MayApprovePlan(Guid? actor, Guid? createdBy, Guid? editedBy) =>
        actor is Guid a && a != Guid.Empty && createdBy != a && editedBy != a;

    /// <summary>A mission is approved or rejected by someone who neither created it, last edited it, nor reviewed it.</summary>
    public static bool MayDecideMission(Guid? actor, Guid? createdBy, Guid? editedBy, Guid? reviewedBy) =>
        actor is Guid a && a != Guid.Empty && createdBy != a && editedBy != a && reviewedBy != a;

    /// <summary>
    /// The last who prepared a record: its own <c>EditedBy</c>, or — for a row from before PLAN-80, which has none — the audit's
    /// <c>UpdatedBy</c>.
    /// </summary>
    public static Guid? LastEditor(Guid? editedBy, Guid? updatedBy) => editedBy ?? updatedBy;
}
