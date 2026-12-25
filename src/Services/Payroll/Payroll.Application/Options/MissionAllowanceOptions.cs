namespace Payroll.Application.Options;

/// <summary>
/// PLAN-80 (P-7, D-TBH-8): the mission allowance's switch, in Payroll's host configuration (<c>Training:Missions:AllowancesEnabled</c>).
/// Off by default and set in no environment's file: the allowance is paid only once its legal basis is shown. While it is off a mission's
/// message writes nothing in Payroll. The amount stays the configuration's <c>MissionAllowanceAmount</c> (part of each approved version's
/// fingerprint).
/// </summary>
public sealed class MissionAllowanceOptions
{
    public const string SectionName = "Training:Missions";

    public bool AllowancesEnabled { get; set; }
}
