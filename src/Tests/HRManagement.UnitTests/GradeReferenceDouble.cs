using Payroll.Application.Abstractions;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-84 (P-12, P-13): HR.Core's reference of grades as a test sees it — the codes it holds, or no answer at all — counting each question.
/// The default holds every code, so a test of PLAN-53's rules keeps its meaning.
/// </summary>
public sealed class GradeReferenceDouble : IPayGradeReferenceCheck
{
    private readonly HashSet<string>? _codes;

    private GradeReferenceDouble(IEnumerable<string>? codes, bool unavailable)
    {
        _codes = codes is null ? null : new HashSet<string>(codes, StringComparer.Ordinal);
        IsUnavailable = unavailable;
    }

    /// <summary>A reference that holds every code.</summary>
    public static GradeReferenceDouble Any() => new(null, false);

    /// <summary>A reference that holds exactly these codes.</summary>
    public static GradeReferenceDouble Holding(params string[] codes) => new(codes, false);

    /// <summary>HR.Core cannot be asked.</summary>
    public static GradeReferenceDouble Unavailable() => new(null, true);

    public bool IsUnavailable { get; set; }

    public List<string> Asked { get; } = [];

    public void Remove(string code) => _codes?.Remove(code);

    public Task<PayGradeReferenceAnswer> CheckAsync(string gradeCode, CancellationToken ct = default)
    {
        Asked.Add(gradeCode);
        if (IsUnavailable)
            return Task.FromResult(PayGradeReferenceAnswer.Unavailable);
        return Task.FromResult(_codes is null || _codes.Contains(gradeCode)
            ? PayGradeReferenceAnswer.InReference
            : PayGradeReferenceAnswer.NotInReference);
    }
}
