namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-80 (P-8, D-TBH-10): a pass mark per course, out of 100; 60 where the course sets none. A score below the mark fails: no
/// certificate, no file and no message. At or above it passes.
/// </summary>
public static class TrainingPassMark
{
    public const int Default = 60;
    public const int Minimum = 0;
    public const int Maximum = 100;
    public const string ScoreOutOfRange = "الدرجة بين 0 و100";

    /// <summary>The mark in force for a course: its own, or <see cref="Default"/>.</summary>
    public static int For(int? courseMark) => courseMark ?? Default;

    public static bool IsValidScore(decimal score) => score is >= Minimum and <= Maximum;

    public static bool Passes(decimal score, int mark) => score >= mark;
}
