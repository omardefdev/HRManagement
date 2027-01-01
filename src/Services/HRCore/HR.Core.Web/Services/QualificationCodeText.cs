using HR.Core.Domain.Entities;

namespace HR.Core.Web.Services;

/// <summary>PLAN-85 (P-9): how a page prints a qualification's code: the reference's name with the code beside it.</summary>
public static class QualificationCodeText
{
    /// <summary>What stands where a row that a completed training wrote has no code of the reference.</summary>
    public const string Course = "دورة تدريبية";

    public static string Of(string? code, IReadOnlyDictionary<string, string> names) =>
        string.IsNullOrWhiteSpace(code) ? "—"
        : Qualification.IsCourseCode(code) ? Course
        : names.TryGetValue(code, out var name) ? $"{name} ({code})"
        : $"قيمة قديمة ({code})";
}
