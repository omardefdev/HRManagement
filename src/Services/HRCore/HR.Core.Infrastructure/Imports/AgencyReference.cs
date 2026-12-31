namespace HR.Core.Infrastructure.Imports;

/// <summary>A unit of the agency. <paramref name="Depth"/>: the root's is one.</summary>
public sealed record KnownUnit(Guid Id, string Code, string NameAr, string? NameEn, string? ParentCode, int Depth);

/// <summary>A person of the agency by the number's hash. <paramref name="InService"/>: his service has not ended.</summary>
public sealed record KnownPerson(Guid Id, bool InService);

/// <summary>An active job of the agency's catalogue.</summary>
public sealed record KnownJob(string TitleAr, string? GradeCode, string? Classification);

/// <summary>
/// PLAN-82 (P-6): what a file's rows are compared with. Codes are compared without regard to case. A regime or a grade is here with the
/// sentence that refuses it, or with none.
/// </summary>
public sealed record AgencyReference(
    DateOnly Today,
    IReadOnlyDictionary<string, KnownUnit> Units,
    IReadOnlyDictionary<string, KnownJob> Jobs,
    IReadOnlyDictionary<string, string?> Regimes,
    IReadOnlyDictionary<string, string?> Grades,
    IReadOnlyDictionary<string, KnownPerson> People)
{
    public KnownUnit? Root { get; } = Units.Values.FirstOrDefault(u => u.ParentCode is null);
}
