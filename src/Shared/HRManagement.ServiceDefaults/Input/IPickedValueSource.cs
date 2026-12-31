using System.Globalization;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>What stands behind a picked value.</summary>
public enum PickedVerdict
{
    /// <summary>The value is one the list offers.</summary>
    Accepted,

    /// <summary>Nothing of the caller's agency has it.</summary>
    Missing,

    /// <summary>A code that exists and is not in force on the day asked.</summary>
    Ended,

    /// <summary>A person whose service has ended.</summary>
    Left,

    /// <summary>A unit that is not the employee's.</summary>
    NotOfEmployee,

    /// <summary>No answer in time, or an error: a refusal, never a pass.</summary>
    Unavailable
}

/// <summary>A question about one value. Two fields that ask the same are one question.</summary>
public sealed record PickedQuestion
{
    public CatalogKind? Reference { get; init; }

    public HrLookupKind? Lookup { get; init; }

    /// <summary>The code, or the record's id.</summary>
    public required string Value { get; init; }

    /// <summary>The day a code must be in force.</summary>
    public DateOnly? AsOf { get; init; }

    public bool InService { get; init; }

    public Guid? OfEmployee { get; init; }

    public Guid? Under { get; init; }

    public Guid? Id => Guid.TryParse(Value, CultureInfo.InvariantCulture, out var id) ? id : null;
}

/// <param name="ConditionCode">Of a regime an employee's own may change to: the condition of the change, as the rules name it.</param>
public sealed record PickedAnswer(PickedVerdict Verdict, string? ConditionCode = null)
{
    public static readonly PickedAnswer Accepted = new(PickedVerdict.Accepted);
    public static readonly PickedAnswer Missing = new(PickedVerdict.Missing);
    public static readonly PickedAnswer Ended = new(PickedVerdict.Ended);
    public static readonly PickedAnswer Left = new(PickedVerdict.Left);
    public static readonly PickedAnswer NotOfEmployee = new(PickedVerdict.NotOfEmployee);
    public static readonly PickedAnswer Unavailable = new(PickedVerdict.Unavailable);
}

/// <summary>
/// PLAN-85 (P-6): who knows whether a picked value is one the list offers — HR.Core's own database in HR.Core, the pickers' endpoints
/// elsewhere. A question it leaves out of its answer counts as <see cref="PickedVerdict.Unavailable"/>. It keeps no answer between requests.
/// </summary>
public interface IPickedValueSource
{
    Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct = default);
}

/// <summary>The source of a host with no configuration: it cannot ask, as an unreachable HR.Core cannot, so every value is refused.</summary>
public sealed class UnavailablePickedValueSource : IPickedValueSource
{
    public Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(
        IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<PickedQuestion, PickedAnswer>>(new Dictionary<PickedQuestion, PickedAnswer>());
}
