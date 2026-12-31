namespace HRManagement.SharedKernel.Employment;

/// <summary>A gap between two employment records of one episode (inclusive dates).</summary>
public sealed record ServiceInterruption(DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
}

/// <summary>
/// PLAN-64 (§1, P-4): an employee's service record as HR.Core keeps it, the input of an end-of-service settlement. <see cref="HireDate"/>
/// is the employee's; <see cref="FirstAppointmentDate"/> the oldest employment record's start; <see cref="CurrentEpisodeStart"/> the start
/// of the episode after his last end of service (PLAN-63's rehire), none when he was never separated; <see cref="Interruptions"/> the
/// gaps between the records of the counted episode.
/// </summary>
public sealed record ServiceRecordDto(
    Guid EmployeeId,
    DateOnly? HireDate,
    DateOnly? FirstAppointmentDate,
    DateOnly? CurrentEpisodeStart,
    IReadOnlyList<ServiceInterruption> Interruptions,
    DateOnly? AsOf)
{
    public int InterruptionDays => Interruptions.Sum(i => i.Days);

    /// <summary>The service start a settlement counts from (<see cref="ServiceRecordRules.ServiceStart"/>).</summary>
    public DateOnly? ServiceStart => ServiceRecordRules.ServiceStart(this);

    /// <summary>The record in one line of Arabic, for the separation's snapshot and the settlement's inputs.</summary>
    public string SummaryAr() =>
        $"تاريخ التعيين {Show(HireDate)}؛ أول سجل وظيفي {Show(FirstAppointmentDate)}؛ بداية الحلقة الحالية {Show(CurrentEpisodeStart)}؛ " +
        $"الانقطاعات {Interruptions.Count} ({InterruptionDays} يوماً)؛ بداية الخدمة المحتسبة {Show(ServiceStart)}";

    private static string Show(DateOnly? date) => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>
/// PLAN-71 (P-5, P-7): one employee in service in his agency, with the hire date HR.Core holds (none when it holds none) and his national
/// number's hash (the opening file may name him by it; never the number itself). PLAN-82 (P-7): and the grade of his open employment
/// record with the day he got it, against which Payroll checks a file of salaries.
/// </summary>
public sealed record InServiceEmployee(
    Guid EmployeeId, DateOnly? HireDate, string Status, string? NationalIdHash = null, string? PayGradeCode = null, DateOnly? GradeEffectiveFrom = null);

/// <summary>PLAN-71 (P-5): a page of an agency's employees in service, in the order of their ids.</summary>
public sealed record InServiceEmployeesPage(IReadOnlyList<InServiceEmployee> Items, int Total, int Skip, int Take);

/// <summary>One employment record, as the service record reads it.</summary>
public sealed record ServiceRecordEntry(DateOnly StartDate, DateOnly? EndDate, bool IsEndOfService, DateTime CreatedAt);

/// <summary>
/// PLAN-64 (§1, P-4): the service record's rules, one place for HR.Core (which builds it) and its readers (HR.Contracts at the execution,
/// Payroll at a recalculation).
/// <list type="bullet">
/// <item>An end-of-service record (HR.Core's «إنهاء خدمة» row of a completed separation) closes an episode. One dated on or after
/// <c>asOf</c> (the separation being settled) is ignored, so a recalculation after the saga completed reads what the execution read.</item>
/// <item>The current episode: the records after the last earlier end of service; its first record's start is
/// <see cref="ServiceRecordDto.CurrentEpisodeStart"/> — none when no end of service precedes the records.</item>
/// <item>The interruptions: the gaps between the counted records (a record's end, then a later start), none for an open record.</item>
/// <item>The service start: the current episode's start when there is one; otherwise the earlier of the hire date and the first record.
/// A previous episode had its own settlement and is never counted again.</item>
/// </list>
/// </summary>
public static class ServiceRecordRules
{
    public const string EndOfServiceTitle = "إنهاء خدمة";
    public const string SeparationCompletedNotePrefix = "SeparationCompleted ";

    public static bool IsEndOfServiceEntry(string? positionTitle, string? notes) =>
        string.Equals(positionTitle, EndOfServiceTitle, StringComparison.Ordinal)
        || (notes?.StartsWith(SeparationCompletedNotePrefix, StringComparison.Ordinal) ?? false);

    public static ServiceRecordDto Build(Guid employeeId, DateOnly? hireDate, IEnumerable<ServiceRecordEntry> entries, DateOnly? asOf)
    {
        var all = entries
            .Where(e => asOf is null || e.StartDate <= asOf.Value)
            .OrderBy(e => e.StartDate).ThenBy(e => e.CreatedAt)
            .ToList();
        var markers = all.Where(e => e.IsEndOfService && (asOf is null || e.StartDate < asOf.Value)).ToList();
        var records = all.Where(e => !e.IsEndOfService).ToList();
        var first = records.Count > 0 ? records.Min(e => e.StartDate) : (DateOnly?)null;

        var counted = records;
        DateOnly? episodeStart = null;
        if (markers.Count > 0)
        {
            var last = markers[^1];
            counted = records
                .Where(e => e.StartDate > last.StartDate || (e.StartDate == last.StartDate && e.CreatedAt > last.CreatedAt))
                .ToList();
            episodeStart = counted.Count > 0 ? counted.Min(e => e.StartDate) : null;
        }

        return new ServiceRecordDto(employeeId, hireDate, first, episodeStart, Interruptions(counted), asOf);
    }

    public static IReadOnlyList<ServiceInterruption> Interruptions(IReadOnlyList<ServiceRecordEntry> records)
    {
        var gaps = new List<ServiceInterruption>();
        DateOnly? coveredUntil = null;
        foreach (var record in records.OrderBy(e => e.StartDate).ThenBy(e => e.CreatedAt))
        {
            if (coveredUntil is DateOnly covered && record.StartDate > covered.AddDays(1))
                gaps.Add(new ServiceInterruption(covered.AddDays(1), record.StartDate.AddDays(-1)));

            // A record with no end covers every later day: no gap after it.
            if (record.EndDate is null)
                break;
            coveredUntil = coveredUntil is DateOnly c && c > record.EndDate.Value ? c : record.EndDate.Value;
        }

        return gaps;
    }

    public static DateOnly? ServiceStart(ServiceRecordDto record)
    {
        if (record.CurrentEpisodeStart is DateOnly episode)
            return episode;
        if (record.HireDate is DateOnly hire && record.FirstAppointmentDate is DateOnly first)
            return hire < first ? hire : first;
        return record.HireDate ?? record.FirstAppointmentDate;
    }
}
