namespace Payroll.Domain.Entities;

/// <summary>PLAN-80 (P-7): the references of system adjustments that pay one upstream fact once (<see cref="PayrollAdjustment.SourceReference"/>).</summary>
public static class PayrollAdjustmentReferences
{
    /// <summary>The unique index on (agency, reference) where a reference is set.</summary>
    public const string UniqueIndexName = "IX_PayrollAdjustments_Tenant_SourceReference";

    public const string MissionAllowancePrefix = "mission-allowance:";

    /// <summary>The reference of a mission's allowance: one row per mission and agency.</summary>
    public static string MissionAllowance(Guid missionFileId) => $"{MissionAllowancePrefix}{missionFileId:D}";
}
