using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Services.Discipline;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-8, P-9): the sanction in force — nobody lifts a disciplinary suspension by hand; its days leave the attendance calendar up to its
/// last day or the day an appeal lifted it; a block in force refuses a promotion by name and an erased or ended sanction counts no more; the
/// archive's class keeps the records matrix's retention.
/// </summary>
public sealed class Er076SanctionEffectsTests
{
    private static readonly DateOnly Day = new(2027, 1, 10);

    [Theory]
    [InlineData(StatusChangeSource.ManualEdit)]
    [InlineData(StatusChangeSource.Correction)]
    [InlineData(StatusChangeSource.Medical)]
    public void Nobody_lifts_a_disciplinary_suspension_by_hand(StatusChangeSource source)
    {
        var employee = new Employee { CurrentStatus = EmploymentStatus.Suspended, DisciplinarySuspendedUntil = Day };
        var (ok, error) = EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Active, "تعديل", null, [], source, allowAdminOverride: true);

        Assert.False(ok);
        Assert.Equal(EmployeeLifecycleService.DisciplinarySuspensionMessage(Day), error);
        Assert.Equal(EmploymentStatus.Suspended, employee.CurrentStatus);
    }

    [Fact]
    public void The_sanctions_own_source_returns_him_and_a_separation_still_ends_the_service()
    {
        var employee = new Employee { CurrentStatus = EmploymentStatus.Suspended, DisciplinarySuspendedUntil = Day };
        Assert.True(EmployeeLifecycleService.TryChangeStatus(employee, EmploymentStatus.Active, "عودة", null, [], StatusChangeSource.DisciplinarySanction).Success);

        var dismissed = new Employee { CurrentStatus = EmploymentStatus.Suspended, DisciplinarySuspendedUntil = Day };
        Assert.True(EmployeeLifecycleService.TryChangeStatus(dismissed, EmploymentStatus.Terminated, "إنهاء", null, [], StatusChangeSource.SeparationCompleted).Success);

        // Suspended by hand (no disciplinary suspension in force): the edit page lifts it as before.
        var byHand = new Employee { CurrentStatus = EmploymentStatus.Suspended };
        Assert.True(EmployeeLifecycleService.TryChangeStatus(byHand, EmploymentStatus.Active, "تعديل", null, [], StatusChangeSource.ManualEdit).Success);
    }

    [Fact]
    public void A_suspensions_days_run_to_its_last_day_or_to_the_day_before_it_ended()
    {
        var row = new ActiveSanction { EffectFrom = Day, SuspensionLastDay = Day.AddDays(9), SuspensionApplied = true };
        Assert.Equal((Day, Day.AddDays(9)), row.SuspendedDays());

        row.SuspensionEndedOn = Day.AddDays(10);
        Assert.Equal((Day, Day.AddDays(9)), row.SuspendedDays());

        row.SuspensionEndedOn = Day.AddDays(4);
        Assert.Equal((Day, Day.AddDays(3)), row.SuspendedDays());

        // Review of PLAN-76: an appeal shortened it to three days on its sixth day — he was away five days, and those five are counted.
        var shortened = new ActiveSanction { EffectFrom = Day, SuspensionLastDay = Day.AddDays(2), SuspensionApplied = true, SuspensionEndedOn = Day.AddDays(5) };
        Assert.Equal((Day, Day.AddDays(4)), shortened.SuspendedDays());

        row.SuspensionEndedOn = Day;
        Assert.Null(row.SuspendedDays());
        Assert.Null(new ActiveSanction { EffectFrom = Day }.SuspendedDays());

        // A sanction that suspended nobody (he was not in service) took no day.
        Assert.Null(new ActiveSanction { EffectFrom = Day, SuspensionLastDay = Day.AddDays(9) }.SuspendedDays());
    }

    [Fact]
    public void A_sanction_is_in_force_from_its_day_until_it_ends_or_is_erased()
    {
        var row = new ActiveSanction { EffectFrom = Day, ErasureDueOn = Day.AddMonths(12) };
        Assert.False(row.InForceOn(Day.AddDays(-1)));
        Assert.True(row.InForceOn(Day));
        Assert.True(row.InForceOn(Day.AddMonths(12).AddDays(-1)));
        Assert.False(row.InForceOn(Day.AddMonths(12)));

        row.EndedOn = Day.AddDays(5);
        Assert.True(row.InForceOn(Day.AddDays(4)));
        Assert.False(row.InForceOn(Day.AddDays(5)));
    }

    [Fact]
    public void The_attendance_calendar_drops_the_suspended_days_only()
    {
        var inner = new AllDays();
        var calendar = SuspensionFreeCalendar.For(inner,
            new Dictionary<Guid, IReadOnlySet<DateOnly>> { [Guid.Empty] = new HashSet<DateOnly> { Day } }, Guid.Empty);
        Assert.False(calendar.IsWorkingDay(Day));
        Assert.True(calendar.IsWorkingDay(Day.AddDays(1)));
        Assert.Same(inner, SuspensionFreeCalendar.For(inner, new Dictionary<Guid, IReadOnlySet<DateOnly>>(), Guid.NewGuid()));
    }

    // ---------------------------------------------------------------- the promotion's check

    private static PromotionEligibilityContext Context(DateOnly effective, IReadOnlyList<PromotionSanctionFact>? sanctions) =>
        new(new PromotionRequest { EmployeeId = Guid.NewGuid(), EffectiveDate = effective }, null, new Facts(sanctions));

    [Fact]
    public async Task A_block_that_covers_the_promotions_date_refuses_it_by_name()
    {
        var block = new PromotionSanctionFact("حجب الترفيع سنة", Day, Day.AddMonths(12).AddDays(-1));
        var outcome = await new ActiveSanctionCheck().CheckAsync(Context(Day.AddMonths(6), [block]), default);

        Assert.False(outcome.Passed);
        Assert.Equal(PromotionEligibilityRules.SanctionRefusal("حجب الترفيع سنة", Day, Day.AddMonths(12).AddDays(-1)), outcome.Refusal);
        Assert.Contains("حجب الترفيع سنة", outcome.Refusal);
    }

    [Fact]
    public async Task After_the_block_or_with_no_block_the_check_passes_and_a_silent_hr_core_fails_it()
    {
        var block = new PromotionSanctionFact("حجب الترفيع سنة", Day, Day.AddMonths(12).AddDays(-1));
        Assert.True((await new ActiveSanctionCheck().CheckAsync(Context(Day.AddMonths(12), [block]), default)).Passed);
        Assert.True((await new ActiveSanctionCheck().CheckAsync(Context(Day, [new PromotionSanctionFact("تنبيه", Day, null)]), default)).Passed);

        var silent = await new ActiveSanctionCheck().CheckAsync(Context(Day, null), default);
        Assert.False(silent.Passed);
        Assert.Equal(PromotionEligibilityRules.SanctionUnreadable, silent.Refusal);
    }

    // ---------------------------------------------------------------- the archive's class

    [Fact]
    public void The_investigation_case_keeps_the_records_matrix_retention()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(RepoPaths.Resolve("docs", "syr", "records-retention-matrix.json")));
        var entry = doc.RootElement.GetProperty("recordClasses").EnumerateArray()
            .Single(c => c.GetProperty("code").GetString() == ArchiveRecordClasses.InvestigationCase.Code);
        Assert.Equal(ArchiveRecordClasses.InvestigationCase.RetentionYears, entry.GetProperty("retentionYears").GetInt32());
    }

    [Theory]
    [InlineData("Upheld", "تأييد")]
    [InlineData("Modified", "تعديل إلى عقوبة أخف")]
    [InlineData("Revoked", "إلغاء")]
    public void The_archives_index_names_the_outcome_in_arabic(string outcome, string arabic) =>
        Assert.Equal(arabic, DisciplinaryArchiveConsumer.OutcomeAr(outcome));

    private sealed class AllDays : IAttendanceWorkingDays
    {
        public bool IsWorkingDay(DateOnly date) => true;
    }

    private sealed class Facts(IReadOnlyList<PromotionSanctionFact>? sanctions) : IPromotionFacts
    {
        public Task<PromotionGradeFact?> GradeAsync(CancellationToken ct) => Task.FromResult<PromotionGradeFact?>(null);

        public Task<DateOnly?> ServiceStartAsync(CancellationToken ct) => Task.FromResult<DateOnly?>(null);

        public Task<PromotionVacancyFact?> VacancyAsync(CancellationToken ct) => Task.FromResult<PromotionVacancyFact?>(null);

        public Task<IReadOnlyList<PromotionSanctionFact>?> SanctionsAsync(CancellationToken ct) => Task.FromResult(sanctions);
    }
}
