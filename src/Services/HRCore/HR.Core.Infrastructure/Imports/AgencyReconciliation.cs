using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HRManagement.SharedKernel.Imports;

namespace HR.Core.Infrastructure.Imports;

/// <summary>What an employee of a batch lacks in the two services.</summary>
[Flags]
public enum AgencyLack
{
    None = 0,
    PayProfile = 1,
    Pay = 2,
    Unit = 4,
    Balance = 8
}

/// <summary>An employee of the batch who lacks something. <paramref name="IsNew"/>: this batch added him.</summary>
public sealed record LackingEmployee(Guid Id, bool IsNew, AgencyLack Lack);

public sealed record PayrollReceived(int Profiles, int Paid, int VerifiedAccounts, int PendingAccounts, int Units, IReadOnlyList<AppliedPayFile> Files);

public sealed record ContractsReceived(int InUnit, int WithBalance, int Units, IReadOnlyList<AppliedBalancesFile> Files);

/// <summary>
/// PLAN-82 (P-11): what the file of a batch held beside what each service received of it. <paramref name="Payroll"/> or
/// <paramref name="Contracts"/> is null when that service did not answer: nothing matches then.
/// </summary>
public sealed record AgencyReconciliation(
    IReadOnlyList<ImportPartTotals> Source, int Employees, int NewEmployees, int Units, PayrollReceived? Payroll, ContractsReceived? Contracts,
    IReadOnlyList<LackingEmployee> Lacking, int LackingCount, int NewLackingCount, int ArrivingCount)
{
    /// <summary>Of the employees who lack something, this many are named.</summary>
    public const int Named = 100;

    /// <summary>What comes by HR.Core's own events, and so needs only time. A salary comes from a file of its own.</summary>
    public const AgencyLack ComesByItself = AgencyLack.PayProfile | AgencyLack.Unit | AgencyLack.Balance;

    public bool Answered => Payroll is not null && Contracts is not null;

    /// <summary>Every new employee is in Payroll with a salary and a grade, and in HR.Contracts with his unit and his balance.</summary>
    public bool Matched => Answered && NewLackingCount == 0;

    /// <summary>The services that did not answer, by name.</summary>
    public IReadOnlyList<string> Silent => [.. new[] { Payroll is null ? "الرواتب" : null, Contracts is null ? "عقود الموارد البشرية" : null }.OfType<string>()];

    public static AgencyReconciliation Of(
        IReadOnlyList<ImportPartTotals> source, IReadOnlySet<Guid> added, IReadOnlySet<Guid> existing, int units,
        PayrollPresence? payroll, ContractsPresence? contracts)
    {
        var lacks = new Dictionary<Guid, AgencyLack>();
        Note(payroll?.WithoutProfile, AgencyLack.PayProfile);
        Note(payroll?.WithoutPay, AgencyLack.Pay);
        Note(contracts?.WithoutUnit, AgencyLack.Unit);
        Note(contracts?.WithoutBalance, AgencyLack.Balance);
        var employees = added.Count + existing.Count;
        return new AgencyReconciliation(
            source, employees, added.Count, units,
            payroll is null ? null : new PayrollReceived(
                employees - payroll.WithoutProfile.Count, employees - payroll.WithoutPay.Count, payroll.VerifiedAccounts, payroll.PendingAccounts,
                payroll.Units, payroll.Files),
            contracts is null ? null : new ContractsReceived(
                employees - contracts.WithoutUnit.Count, employees - contracts.WithoutBalance.Count, contracts.Units, contracts.Files),
            // The new ones first: the result hangs on them.
            [.. lacks.Select(l => new LackingEmployee(l.Key, added.Contains(l.Key), l.Value)).OrderByDescending(l => l.IsNew).ThenBy(l => l.Id).Take(Named)],
            lacks.Count,
            lacks.Keys.Count(added.Contains),
            lacks.Values.Count(l => (l & ComesByItself) != 0));

        void Note(IReadOnlyList<Guid>? ids, AgencyLack lack)
        {
            foreach (var id in ids ?? [])
                lacks[id] = lacks.GetValueOrDefault(id) | lack;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    public static AgencyReconciliation FromJson(string json) => JsonSerializer.Deserialize<AgencyReconciliation>(json)!;

    /// <summary>A mark of these very numbers: a signature is given to what the signer saw.</summary>
    public string Mark() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ToJson())))[..16];
}
