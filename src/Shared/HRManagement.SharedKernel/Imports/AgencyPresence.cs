namespace HRManagement.SharedKernel.Imports;

/// <summary>
/// PLAN-82 (P-11): what HR.Core asks Payroll and HR.Contracts about an applied batch — which of these employees and units they hold. The
/// answers carry numbers and ids alone: no salary, no account, no name.
/// </summary>
public sealed record AgencyPresenceQuestion(IReadOnlyList<Guid> EmployeeIds, IReadOnlyList<Guid> UnitIds, bool WithFiles)
{
    public const string Path = "api/internal/agency-import/presence";
    public const int MaxIds = 500;

    public bool IsAnswerable => EmployeeIds is { Count: <= MaxIds } && UnitIds is { Count: <= MaxIds };
}

/// <summary>Payroll's answer. <paramref name="WithoutProfile"/>: no pay profile at all. <paramref name="WithoutPay"/>: none in force with a salary
/// and a grade, those without a profile among them.</summary>
public sealed record PayrollPresence(
    IReadOnlyList<Guid> WithoutProfile, IReadOnlyList<Guid> WithoutPay, int VerifiedAccounts, int PendingAccounts, int Units,
    IReadOnlyList<AppliedPayFile> Files);

/// <summary>One part of a file Payroll applied, by the batch's number there.</summary>
public sealed record AppliedPayFile(
    ImportBatchKind Kind, int Number, DateTime? EndedAt, ImportRowPart Part, int Source, int Made, int Existing, int Refused, int Waiting);

/// <summary>HR.Contracts' answer. A balance is one of the current leave year.</summary>
public sealed record ContractsPresence(
    IReadOnlyList<Guid> WithoutUnit, IReadOnlyList<Guid> WithoutBalance, int Units, IReadOnlyList<AppliedBalancesFile> Files);

/// <summary>The opening balances of one year.</summary>
public sealed record AppliedBalancesFile(int Year, DateTime? AppliedAt, int Source, int Made, int Adjusted);
