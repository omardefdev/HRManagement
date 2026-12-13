using System.Globalization;
using System.Text;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Application.Services;

/// <summary>PLAN-71 (P-5): the accrual's and the year opening's settings (<c>Leave:Accrual</c>, <c>Leave:YearOpening</c>).</summary>
public sealed class LeaveAccrualOptions
{
    public const string SectionName = "Leave:Accrual";

    /// <summary><c>Leave:Accrual:Rounding</c>: Floor (D-71-2, the default) or HalfUp.</summary>
    public LeaveAccrualRounding Rounding { get; set; } = LeaveAccrualRounding.Floor;
}

public sealed class LeaveYearOpeningOptions
{
    public const string SectionName = "Leave:YearOpening";

    /// <summary><c>Leave:YearOpening:Enabled</c> (default true; false in a restore drill).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary><c>Leave:YearOpening:DaysAhead</c>: the next year opens this many days before its first day (31: from 1 December).</summary>
    public int DaysAhead { get; set; } = 31;

    /// <summary><c>Leave:YearOpening:IntervalMinutes</c> (default 1440, daily).</summary>
    public int IntervalMinutes { get; set; } = 1440;

    /// <summary><c>Leave:YearOpening:BatchSize</c>: balances written per transaction (default 200).</summary>
    public int BatchSize { get; set; } = 200;

    /// <summary><c>Leave:YearOpening:PageSize</c>: employees read from HR.Core per call (default 500).</summary>
    public int PageSize { get; set; } = 500;
}

/// <summary>PLAN-71: the leave year is the calendar year in Damascus (UTC+3): the year changes there three hours before it does in UTC.</summary>
public static class LeaveYearClock
{
    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), HrLocalTime.DefaultZone).DateTime);

    /// <summary>The years a balance may be opened for on <paramref name="today"/>: this one, and the next inside the opening window.</summary>
    public static IReadOnlyList<int> OpenYears(DateOnly today, int daysAhead) =>
        today >= new DateOnly(today.Year + 1, 1, 1).AddDays(-Math.Max(0, daysAhead)) ? [today.Year, today.Year + 1] : [today.Year];
}

/// <summary>What one employee's entitlement for a year came to.</summary>
public sealed record LeaveEntitlementOutcome(int Made, int Skipped, string? Refusal)
{
    public static LeaveEntitlementOutcome Refused(string reason) => new(0, 0, reason);
}

/// <summary>One balance a year's opening would make.</summary>
public sealed record LeaveYearPlanItem(Guid EmployeeId, LeaveType LeaveType, int Entitlement, DateOnly? EntitlementFrom);

/// <summary>An employee a year's opening could not open, and why (Arabic).</summary>
public sealed record LeaveYearRefusal(Guid EmployeeId, string Reason);

/// <summary>What a year's opening made (or, in a dry run, would make), by type, and whom it could not open.</summary>
public sealed record LeaveYearOpeningResult(
    int Year,
    bool Applied,
    int InService,
    IReadOnlyDictionary<LeaveType, int> MadeByType,
    int Skipped,
    IReadOnlyList<LeaveYearRefusal> Refusals,
    string? Note,
    Guid? RunId)
{
    public int Made => MadeByType.Values.Sum();
}

/// <summary>A year's opening that could not read the agency's employees from HR.Core: nothing was made, and the run is recorded Failed.</summary>
public sealed class LeaveYearOpeningUnavailableException(string message) : Exception(message);

/// <summary>
/// PLAN-71 (§2, P-5): a year's leave balances for the types that use one (<see cref="LeavePolicy.UsesBalance"/>), in proportion to the
/// service start date (<see cref="LeaveEntitlementRules"/>), through the ledger (one <c>Accrual</c> line each). The unique index on
/// (agency, employee, type, year) makes a second call a no-op. The service start date is the hire's (the snapshot keeps what
/// <c>IEmployeeCreated</c> carried), else HR.Core's hire date; with neither, no balance and a named refusal — never a guess. An agency
/// without a policy that uses a balance gets nothing, and the record says so.
/// </summary>
public sealed class LeaveEntitlementService(
    IContractsRepository repository,
    IHrCoreServiceRecordClient hrCore,
    IOptions<LeaveAccrualOptions> accrual,
    IOptions<LeaveYearOpeningOptions> opening,
    TimeProvider clock,
    ILogger<LeaveEntitlementService> logger)
{
    /// <summary>The shadow column of the employee snapshot that holds the hire's service start (HR.Contracts' model maps it).</summary>
    public const string ServiceStartDateProperty = "ServiceStartDate";

    public const string NoPolicyNote = "لا توجد سياسة إجازة تُحتسب من رصيد سنوي في هذه الجهة؛ لم يُنشأ أي رصيد.";

    public const string NoHireDateReason = "لا تاريخ تعيين في الموارد البشرية الأساسية؛ لم يُنشأ رصيد.";

    public const string NotKnownReason = "الموظف غير موجود في الموارد البشرية الأساسية؛ لم يُنشأ رصيد.";

    public static string NoHireDate(Guid employeeId) =>
        string.Create(CultureInfo.InvariantCulture, $"الموظف {employeeId:D}: {NoHireDateReason}");

    public static string NotKnownToHrCore(Guid employeeId) =>
        string.Create(CultureInfo.InvariantCulture, $"الموظف {employeeId:D}: {NotKnownReason}");

    private Task<List<LeavePolicy>> BalancePoliciesAsync(CancellationToken ct) =>
        repository.LeavePolicies.AsNoTracking().Where(p => p.UsesBalance).OrderBy(p => p.LeaveType).ToListAsync(ct);

    /// <summary>The service start the hire's event left on the snapshot, if any.</summary>
    private Task<DateOnly?> SnapshotStartAsync(Guid employeeId, CancellationToken ct) =>
        repository.EmployeeOrgUnitSnapshots.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId)
            .Select(s => EF.Property<DateOnly?>(s, ServiceStartDateProperty))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// One employee's balances for <paramref name="year"/> (the consumer at hire, the single Create). <paramref name="knownStart"/> is the
    /// start the caller holds (the event's); otherwise the snapshot's, then HR.Core's hire date. Added to the context; the caller saves.
    /// HR.Core unreachable throws (a message is retried); an employee HR.Core does not know, or with no hire date, is a refusal.
    /// </summary>
    public async Task<LeaveEntitlementOutcome> EnsureAsync(
        Guid employeeId, int year, DateOnly? knownStart, LeaveBalanceMovement movement, CancellationToken ct, LeaveType? onlyType = null)
    {
        var policies = (await BalancePoliciesAsync(ct)).Where(p => onlyType is null || p.LeaveType == onlyType).ToList();
        if (policies.Count == 0)
            return LeaveEntitlementOutcome.Refused(NoPolicyNote);

        var start = knownStart ?? await SnapshotStartAsync(employeeId, ct);
        if (start is null)
        {
            var record = await hrCore.GetAsync(employeeId, null, ct);
            if (record.Record is null)
            {
                if (record.Error == HrCoreServiceRecordClient.NotFoundMessage)
                    return LeaveEntitlementOutcome.Refused(NotKnownToHrCore(employeeId));
                throw new LeaveYearOpeningUnavailableException(record.Error ?? HrCoreServiceRecordClient.UnavailableMessage);
            }

            start = record.Record.HireDate;
        }

        if (start is not DateOnly serviceStart)
            return LeaveEntitlementOutcome.Refused(NoHireDate(employeeId));

        var existing = await repository.LeaveBalances.AsNoTracking()
            .Where(b => b.EmployeeId == employeeId && b.Year == year)
            .Select(b => b.LeaveType)
            .ToListAsync(ct);
        var made = 0;
        var skipped = 0;
        foreach (var policy in policies)
        {
            if (existing.Contains(policy.LeaveType) || !LeaveEntitlementRules.InServiceDuring(year, serviceStart))
            {
                skipped++;
                continue;
            }

            await LeaveBalanceLedger.CreateAsync(repository,
                new LeaveBalanceOpening(employeeId, policy.LeaveType, year,
                    LeaveEntitlementRules.Entitlement(policy.MaxDaysPerYear, year, serviceStart, accrual.Value.Rounding),
                    LeaveEntitlementRules.EntitlementFrom(year, serviceStart)),
                LeaveBalanceEntryKind.Accrual, movement, ct);
            made++;
        }

        return new LeaveEntitlementOutcome(made, skipped, null);
    }

    /// <summary>
    /// A year's opening for the agency in the session: every employee in service (HR.Core's list, read whole before anything is written)
    /// without a balance of a type that uses one gets it. A dry run computes and writes nothing; an apply writes in batches of
    /// <see cref="LeaveYearOpeningOptions.BatchSize"/>, one transaction each, and records the run. HR.Core unreachable: nothing is made, the
    /// run is recorded Failed, and <see cref="LeaveYearOpeningUnavailableException"/> is thrown.
    /// </summary>
    public async Task<LeaveYearOpeningResult> OpenYearAsync(int year, bool apply, Guid? actorId, CancellationToken ct)
    {
        var started = clock.GetUtcNow().UtcDateTime;
        var policies = await BalancePoliciesAsync(ct);
        if (policies.Count == 0)
        {
            var none = new LeaveYearOpeningResult(year, apply, 0, new Dictionary<LeaveType, int>(), 0, [], NoPolicyNote, null);
            return apply ? await RecordAsync(none, LeaveYearRunOutcome.Completed, actorId, started, ct) : none;
        }

        List<HRManagement.SharedKernel.Employment.InServiceEmployee> employees;
        try
        {
            employees = await ReadInServiceAsync(ct);
        }
        catch (LeaveYearOpeningUnavailableException ex)
        {
            if (apply)
            {
                await RecordAsync(new LeaveYearOpeningResult(year, true, 0, new Dictionary<LeaveType, int>(), 0, [], ex.Message, null),
                    LeaveYearRunOutcome.Failed, actorId, started, ct);
            }

            throw;
        }

        var plan = await PlanAsync(year, policies, employees, ct);
        if (!apply)
            return plan.Result with { Applied = false };

        var runId = Guid.NewGuid();
        var movement = new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, runId.ToString("D"), actorId);
        var madeByType = policies.ToDictionary(p => p.LeaveType, _ => 0);
        var skipped = plan.Result.Skipped;
        var batchSize = Math.Max(1, opening.Value.BatchSize);
        foreach (var batch in plan.Items.Chunk(batchSize))
        {
            var (made, raced) = await WriteBatchAsync(year, batch, movement, ct);
            foreach (var item in made)
                madeByType[item.LeaveType]++;
            skipped += raced;
        }

        var result = plan.Result with { Applied = true, MadeByType = madeByType, Skipped = skipped };
        return await RecordAsync(result, LeaveYearRunOutcome.Completed, actorId, started, ct, runId);
    }

    private async Task<List<HRManagement.SharedKernel.Employment.InServiceEmployee>> ReadInServiceAsync(CancellationToken ct)
    {
        var all = new List<HRManagement.SharedKernel.Employment.InServiceEmployee>();
        var take = Math.Clamp(opening.Value.PageSize, 1, 1000);
        for (var skip = 0; ; skip += take)
        {
            var lookup = await hrCore.ListInServiceAsync(skip, take, ct);
            if (lookup.Page is null)
                throw new LeaveYearOpeningUnavailableException(lookup.Error ?? HrCoreServiceRecordClient.UnavailableMessage);
            all.AddRange(lookup.Page.Items);
            if (lookup.Page.Items.Count < take || all.Count >= lookup.Page.Total)
                break;
        }

        return all.DistinctBy(e => e.EmployeeId).ToList();
    }

    private async Task<(LeaveYearOpeningResult Result, List<LeaveYearPlanItem> Items)> PlanAsync(
        int year, List<LeavePolicy> policies, List<HRManagement.SharedKernel.Employment.InServiceEmployee> employees, CancellationToken ct)
    {
        var existing = (await repository.LeaveBalances.AsNoTracking()
                .Where(b => b.Year == year)
                .Select(b => new { b.EmployeeId, b.LeaveType })
                .ToListAsync(ct))
            .Select(b => (b.EmployeeId, b.LeaveType))
            .ToHashSet();
        var starts = (await repository.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Select(s => new { s.EmployeeId, Start = EF.Property<DateOnly?>(s, ServiceStartDateProperty) })
                .Where(s => s.Start != null)
                .ToListAsync(ct))
            .ToDictionary(s => s.EmployeeId, s => s.Start);

        var items = new List<LeaveYearPlanItem>();
        var madeByType = policies.ToDictionary(p => p.LeaveType, _ => 0);
        var refusals = new List<LeaveYearRefusal>();
        var skipped = 0;
        foreach (var employee in employees)
        {
            var start = starts.TryGetValue(employee.EmployeeId, out var s) ? s : employee.HireDate;
            if (start is not DateOnly serviceStart)
            {
                refusals.Add(new LeaveYearRefusal(employee.EmployeeId, NoHireDateReason));
                continue;
            }

            foreach (var policy in policies)
            {
                if (existing.Contains((employee.EmployeeId, policy.LeaveType)) || !LeaveEntitlementRules.InServiceDuring(year, serviceStart))
                {
                    skipped++;
                    continue;
                }

                items.Add(new LeaveYearPlanItem(employee.EmployeeId, policy.LeaveType,
                    LeaveEntitlementRules.Entitlement(policy.MaxDaysPerYear, year, serviceStart, accrual.Value.Rounding),
                    LeaveEntitlementRules.EntitlementFrom(year, serviceStart)));
                madeByType[policy.LeaveType]++;
            }
        }

        return (new LeaveYearOpeningResult(year, false, employees.Count, madeByType, skipped, refusals, null, null), items);
    }

    /// <summary>One batch in one transaction. A balance made meanwhile by the hire's consumer fails the batch on the unique index: the
    /// batch is written again without it (counted skipped).</summary>
    private async Task<(List<LeaveYearPlanItem> Made, int Raced)> WriteBatchAsync(
        int year, LeaveYearPlanItem[] batch, LeaveBalanceMovement movement, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var ids = batch.Select(i => i.EmployeeId).Distinct().ToList();
            var present = (await repository.LeaveBalances.AsNoTracking()
                    .Where(b => b.Year == year && ids.Contains(b.EmployeeId))
                    .Select(b => new { b.EmployeeId, b.LeaveType })
                    .ToListAsync(ct))
                .Select(b => (b.EmployeeId, b.LeaveType))
                .ToHashSet();
            var todo = batch.Where(i => !present.Contains((i.EmployeeId, i.LeaveType))).ToList();
            try
            {
                foreach (var item in todo)
                {
                    await LeaveBalanceLedger.CreateAsync(repository,
                        new LeaveBalanceOpening(item.EmployeeId, item.LeaveType, year, item.Entitlement, item.EntitlementFrom),
                        LeaveBalanceEntryKind.Accrual, movement, ct);
                }

                await repository.SaveChangesAsync(ct);
                repository.ClearTracked();
                return (todo, batch.Length - todo.Count);
            }
            catch (DbUpdateException) when (attempt < 2)
            {
                repository.ClearTracked();
                logger.LogInformation("Leave year {Year}: a batch met a balance made meanwhile; writing it again without it.", year);
            }
        }
    }

    private async Task<LeaveYearOpeningResult> RecordAsync(
        LeaveYearOpeningResult result, LeaveYearRunOutcome outcome, Guid? actorId, DateTime started, CancellationToken ct, Guid? runId = null)
    {
        var details = new StringBuilder();
        if (result.Note is not null)
            details.AppendLine(result.Note);
        foreach (var refusal in result.Refusals)
            details.AppendLine(string.Create(CultureInfo.InvariantCulture, $"الموظف {refusal.EmployeeId:D}: {refusal.Reason}"));
        var text = details.Length == 0 ? null : details.ToString().TrimEnd();
        if (text is { Length: > LeaveYearRun.DetailsMaxLength })
            text = text[..(LeaveYearRun.DetailsMaxLength - 1)] + "…";

        var run = new LeaveYearRun
        {
            Year = result.Year,
            Step = LeaveYearStep.Opening,
            Outcome = outcome,
            Made = result.Made,
            Skipped = result.Skipped,
            Refused = result.Refusals.Count,
            Details = text,
            ActorId = actorId,
            StartedAt = started,
            FinishedAt = clock.GetUtcNow().UtcDateTime
        };
        if (runId is Guid id)
            run.Id = id;
        await repository.AddAsync(run, ct);
        await repository.SaveChangesAsync(ct);
        return result with { RunId = run.Id };
    }
}
