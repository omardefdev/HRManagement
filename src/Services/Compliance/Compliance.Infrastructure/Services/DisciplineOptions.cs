namespace Compliance.Infrastructure.Services;

/// <summary>
/// PLAN-75 (D-75-2, P-7): <c>Discipline:AppealWindowDays</c> — the appeal's window from the notification, provisional (15 days) until the
/// legal catalogue's value is approved (D-ER-1); <c>Discipline:Finality</c> — the finality job's interval (60 minutes, 1 on the acceptance
/// stacks) and its switch.
/// </summary>
public sealed class DisciplineOptions
{
    public const string SectionName = "Discipline";

    public int AppealWindowDays { get; set; } = 15;

    public FinalityOptions Finality { get; set; } = new();

    public sealed class FinalityOptions
    {
        public bool Enabled { get; set; } = true;

        public int IntervalMinutes { get; set; } = 60;
    }
}
