using System.Net;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using static HRManagement.AcceptanceTests.SeparationJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-SEP-63a..h (PLAN-63, P-11) on the production-like profile: the position vacated with the decision's number (a), a true cancel while
/// executing (b), a compensation interrupted and resumed as a compensation (c), HR.Core's party refusing a status it cannot set (d), the
/// leaver's pending requests closed (e), rehire by rule (f), a compensation that meets a position someone else now holds (g), and a late
/// acknowledgement recorded with only the missing party sent again (h).
/// <para>
/// Each scenario takes new copies of <c>a-leaver</c> (no persona is added; f's eligible, disciplinary and death subjects are copies too).
/// b's copy is made by the hire path (AC-HCM-29's hire through its saga, with that class's documented test-only preconditions), so it has a
/// funded position, an active contract and a priced pay profile; the other copies' positions come from the fixture's named SQL allowance.
/// The class writes SQL only through its named allowances (P-10, listed in scripts/sep063-validate.ps1): <c>OccupyPositionAllowanceAsync</c>
/// (a copy's funded position), d's <c>RetiredAllowanceAsync</c>, g's <c>SomeoneElseAllowanceAsync</c> and its undo, and g's clean-up
/// <c>ReleasePositionAllowanceAsync</c>; they live here, not in
/// the shared fixture, which writes no SQL (PLAN-60/61's rule). psql otherwise only reads.
/// </para>
/// <para>
/// The class stops services and recreates <c>hr-contracts-web</c> with PLAN-62's one-minute timeout overlay, so it runs alone, in a group
/// of its own (<c>compensation</c>). A scenario that needs a saga still waiting holds one party back (its service stopped before the
/// execution); when it then cancels, the held execution runs once the service starts and is answered with its compensation (P-5), and
/// the scenario waits for that compensation's acknowledgement. Every service it stops or recreates is back as its compose files define it
/// at the end, whatever happened; no saga waits, no intervention or requisition is left open, and every copy's Keycloak user ends disabled.
/// </para>
/// </summary>
[Trait("Plan", "63")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcSep63SagaCompensationTests
{
    private const string Ac = "AC-SEP-63";
    private const string Template = AcceptanceLeaverFixture.TemplatePersona;
    private const string Health = "a-health";
    private const string DirectoryChecker = "a-directory-checker";
    private const string CancelReason = "AC-SEP-63: إلغاء الفصل بعد التنفيذ لاختبار التعويض الحقيقي";
    private const string CleanupReason63 = "AC-SEP-63: تنظيف بعد السيناريو — إلغاء التنفيذ وتعويضه";
    private const string ReviewReason = "AC-SEP-63: مراجعة إعادة تعيين بعد فصل تأديبي — سجل الأداء بعده مقبول";
    private const string HealthService = "hr-health-web";
    private const string IdCardService = "idcard-web";
    private const string ArchiveService = "records-archive-web";
    private const string HealthDirect = "http://localhost:6230/";
    private const string IdCardDirect = "http://localhost:6270/";
    private const string ArchiveDirect = "http://localhost:6280/";

    // HR.Core's party messages (SeparationHrCoreEffectsService), RehireRules' refusals, and the saga's compensation timeout.
    private const string TransitionRefused = "لا يمكن تطبيق إنهاء الخدمة في HR.Core: حالة الموظف «Retired» لا تنتقل إلى «Terminated».";
    private const string PositionTaken = "المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل";
    private const string CompensationTimeout = "انتهت مهلة انتظار إقرار التعويض";
    private const string ReviewMissing = "إعادة تعيين هذا الموظف تتطلب مراجعة: يسجّلها معتمد إدارة الموارد البشرية من صفحة الموظف بسبب لا يقل عن 20 حرفاً، ثم يُعاد التعيين.";
    private const string Deceased = "لا إعادة تعيين لموظف متوفى.";

    private static readonly TimeSpan JourneyWindow = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan TimeoutWindow = TimeSpan.FromMinutes(3);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [Template], key, scenario, personas);

    // ── Reads.

    /// <summary>The saga's row: CurrentState|IsCompensating|PendingParties|CompletedParties|LastFaultParty|LastFaultReason.</summary>
    private static async Task<string[]> SagaAsync(Guid record)
    {
        // Six fields, empty while the saga has not written its row yet.
        var parts = (await ReadAsync(Contracts,
            "SELECT \"CurrentState\" || '|' || \"IsCompensating\"::text || '|' || \"PendingParties\" || '|' || \"CompletedParties\" || '|' || " +
            "COALESCE(\"LastFaultParty\",'') || '|' || COALESCE(\"LastFaultReason\",'') FROM \"SeparationSagaStates\" " +
            $"WHERE \"SeparationRecordId\"='{record:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1;")).Split('|', 6);
        return parts.Length == 6 ? parts : [.. parts, .. Enumerable.Repeat("", 6 - parts.Length)];
    }

    private static string[] Parties(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>A checklist item of the record: IsCompleted|EvidenceRef|Notes.</summary>
    private static Task<string> ChecklistAsync(Guid record, string step) =>
        ReadAsync(Contracts, "SELECT \"IsCompleted\"::text || '|' || COALESCE(\"EvidenceRef\",'') || '|' || COALESCE(\"Notes\",'') " +
                             $"FROM \"SeparationChecklists\" WHERE \"SeparationRecordId\"='{record:D}' AND \"Step\"='{step}';");

    private static Task<string> TransactionAsync(Guid record) =>
        ReadAsync(Contracts, $"SELECT \"State\" FROM \"ServiceTransactions\" WHERE \"SeparationRecordId\"='{record:D}';");

    /// <summary>The record's cancel: CompensationRequestedAt set|CancellationReason.</summary>
    private static Task<string> CancelOfAsync(Guid record) =>
        ReadAsync(Contracts, "SELECT (\"CompensationRequestedAt\" IS NOT NULL)::text || '|' || COALESCE(\"CancellationReason\",'') " +
                             $"FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';");

    private static Task<string> InterventionAsync(Guid intervention) =>
        ReadAsync(Contracts, "SELECT \"Status\" || '|' || COALESCE(\"FailedParty\",'') || '|' || \"Reason\" " +
                             $"FROM \"ProcessInterventions\" WHERE \"Id\"='{intervention:D}';");

    private static Task<long> OpenInterventionsAsync(Guid record) =>
        CountAsync(Contracts, $"SELECT count(*) FROM \"ProcessInterventions\" WHERE \"CorrelationId\"='{record:D}' AND \"Status\"='Open';");

    /// <summary>HR.Core's employee: CurrentStatus|LastSeparationRecordId|RehireEligibility|RehireApproverId.</summary>
    private static async Task<string[]> EmployeeAsync(Guid employee) =>
        (await ReadAsync(Core,
            "SELECT \"CurrentStatus\"::text || '|' || COALESCE(\"LastSeparationRecordId\"::text,'') || '|' || COALESCE(\"RehireEligibility\",'') || '|' || " +
            $"COALESCE(\"RehireApproverId\"::text,'') FROM \"Employees\" WHERE \"Id\"='{employee:D}';")).Split('|');

    /// <summary>The copy's login: IsActive|IdpDisabledAt set|IdpDisabledBySeparationId|IdpRemovedRolesJson.</summary>
    private static async Task<string[]> LoginAsync(Guid employee) =>
        (await ReadAsync(Sep62Db.Auth,
            "SELECT \"IsActive\"::text || '|' || (\"IdpDisabledAt\" IS NOT NULL)::text || '|' || COALESCE(\"IdpDisabledBySeparationId\"::text,'') || '|' || " +
            $"COALESCE(\"IdpRemovedRolesJson\",'') FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employee:D}' ORDER BY \"CreatedAt\" LIMIT 1;")).Split('|');

    /// <summary>The copy's active pay profiles: how many|their base salaries.</summary>
    private static Task<string> ProfilesAsync(Guid employee) =>
        ReadAsync(Payroll, "SELECT count(*)::text || '|' || COALESCE(string_agg(\"BaseSalary\"::text, ',' ORDER BY \"BaseSalary\"),'') " +
                           $"FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\";");

    /// <summary>A leave: Status|CancelledBySeparationId|CancellationReason.</summary>
    private static Task<string> LeaveAsync(Guid leave) =>
        ReadAsync(Contracts, "SELECT \"Status\" || '|' || COALESCE(\"CancelledBySeparationId\"::text,'') || '|' || COALESCE(\"CancellationReason\",'') " +
                             $"FROM \"LeaveRequests\" WHERE \"Id\"='{leave:D}';");

    /// <summary>An advance: Status|CancelledBySeparationId|CancellationReason.</summary>
    private static Task<string> AdvanceAsync(Guid advance) =>
        ReadAsync(Contracts, "SELECT \"Status\" || '|' || COALESCE(\"CancelledBySeparationId\"::text,'') || '|' || COALESCE(\"CancellationReason\",'') " +
                             $"FROM \"AdvanceRequests\" WHERE \"Id\"='{advance:D}';");

    /// <summary>An insurance card: Status|IsCancelled|CancellationReason (the party's marker names the separation).</summary>
    private static Task<string> InsuranceAsync(Guid card) =>
        ReadAsync(Sep62Db.Health, "SELECT \"Status\"::text || '|' || \"IsCancelled\"::text || '|' || COALESCE(\"CancellationReason\",'') " +
                                  $"FROM \"InsuranceCards\" WHERE \"Id\"='{card:D}';");

    /// <summary>
    /// HR.Health's inbox records on its separation party's queue. Every party's command is fanned out to every party's queue (a party's
    /// consumer skips the others'), and the inbox records each: the count moves by every command the saga publishes, not by HR.Health's alone.
    /// </summary>
    private static Task<long> HealthPartyReceiptsAsync() =>
        CountAsync(Sep62Db.Health, "SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"ConsumerType\" LIKE '%separation-party-ack%';");

    /// <summary>An insurance card's last change (HR.Health stamps <c>UpdatedAt</c> on every save).</summary>
    private static Task<string> InsuranceChangedAtAsync(Guid card) =>
        ReadAsync(Sep62Db.Health, $"SELECT to_char(\"UpdatedAt\", 'YYYY-MM-DD\"T\"HH24:MI:SS.US') FROM \"InsuranceCards\" WHERE \"Id\"='{card:D}';");

    /// <summary>Payroll's inbox records of <c>ILeaveCancelled</c> (its consumer records the message under its own name).</summary>
    private static Task<long> PayrollLeaveCancelledReceiptsAsync() =>
        CountAsync(Payroll, "SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"ConsumerType\"='LeaveCancelledConsumer' OR \"ConsumerType\" LIKE '%leave-cancelled%';");

    private static async Task<bool> PollAsync(Func<Task<bool>> condition, TimeSpan window, TimeSpan? every = null)
    {
        var deadline = DateTime.UtcNow + window;
        do
        {
            if (await condition())
                return true;
            await Task.Delay(every ?? TimeSpan.FromSeconds(2));
        } while (DateTime.UtcNow < deadline);

        return await condition();
    }

    /// <summary>Polls the record until it is one of <paramref name="expected"/>, keeping every record status and saga state it saw.</summary>
    private static async Task<string> ObserveAsync(Guid record, List<string> statuses, List<string> states, TimeSpan window, params string[] expected)
    {
        var deadline = DateTime.UtcNow + window;
        while (true)
        {
            var status = await StatusAsync(record);
            var state = (await SagaAsync(record))[0];
            if (statuses.LastOrDefault() != status)
                statuses.Add(status);
            if (states.LastOrDefault() != state)
                states.Add(state);
            if (expected.Contains(status, StringComparer.Ordinal) || DateTime.UtcNow >= deadline)
                return status;
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    // ── The copies' own positions: the hire path (b), or the named allowance (a, g).

    private static readonly TimeSpan HireWindow = TimeSpan.FromMinutes(3);

    /// <summary>
    /// PLAN-63 (P-10): a copy made by the hire path — AC-HCM-29's hire through its saga, the hired person then the leaver: his funded position
    /// (the hire closure occupies it), his contract active with the offer's grade and salary, his pay profile active and priced, HR.Core
    /// Active once the hire saga completed. The fixture waits for each, and for HR.Contracts to hold his unit.
    /// </summary>
    private static async Task<(LeaverCopy Copy, Guid Position)> HiredAsync(string tag, EvidenceRecorder recorder)
    {
        // Hired today (the UTC date, never after Damascus's): the separation executes today, and a contract that starts later refuses it.
        var (employeeText, transaction) = await AcHcm29HireContractTests.HireThroughTheSagaAsync(tag, expectedStart: DateOnly.FromDateTime(DateTime.UtcNow));
        var employee = Guid.Parse(employeeText);
        var status = await AcceptanceLeaverFixture.PollReadAsync(Core, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}';", "0", HireWindow);
        Assert.True(status == "0", $"The hired employee {employee:D} is not Active after the hire saga ({status}).");
        var contractText = await ReadAsync(Contracts,
            $"SELECT \"Id\" FROM \"Contracts\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"='Active' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(contractText, out var contract), $"No active contract for the hired employee {employee:D}.");
        var unitText = await ReadAsync(Core, $"SELECT COALESCE(\"PrimaryOrgUnitId\"::text,'') FROM \"Employees\" WHERE \"Id\"='{employee:D}';");
        Assert.True(Guid.TryParse(unitText, out var unit), $"The hired employee {employee:D} has no unit.");
        var positionText = await ReadAsync(Core,
            $"SELECT \"Id\" FROM \"FundedPositions\" WHERE \"OccupantEmployeeId\"='{employee:D}' AND \"Status\"='Occupied' LIMIT 1;");
        Assert.True(Guid.TryParse(positionText, out var position), $"The hired employee {employee:D} occupies no funded position.");
        var priced = await AcceptanceLeaverFixture.PollReadAsync(Payroll,
            $"SELECT count(*)::text FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\" AND \"BaseSalary\" > 0;", "1", HireWindow);
        Assert.True(priced == "1", $"The hired employee {employee:D} has no active priced pay profile ({priced}).");

        var label = $"{AcceptanceLeaverFixture.Marker63}-{tag}";
        await AcceptanceLeaverFixture.AwaitUnitAsync(employee, unit, label);
        recorder.CaptureHttp($"copy-hired-{tag}", "FIXTURE", "/fixture/leaver-hired", 200, new { tag, employee, contract, unit, position, transaction });
        return (new LeaverCopy(employee, contract, unit, label), position);
    }

    /// <summary>
    /// PLAN-63 (P-10), a named SQL allowance (listed in scripts/sep063-validate.ps1 with its reason): no screen assigns an existing employee to
    /// a funded position — only the hire closure does. A vacant, graded agency-A position under BR1 that no requisition blocks (as AC-HCM-29
    /// picks one) is occupied by the copy, its open version closed and an Occupied version written, as the hire closure writes them.
    /// </summary>
    private static async Task<Guid> OccupyPositionAllowanceAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var position = await AcceptanceLeaverFixture.FreePositionAsync(recorder);
        var row = await ReadAsync(Core,
            "WITH pos AS (UPDATE \"FundedPositions\" SET \"Status\"='Occupied', \"OccupantEmployeeId\"=" +
            $"'{copy.EmployeeId:D}', \"UpdatedAt\"=now() WHERE \"Id\"='{position:D}' AND \"Status\"='Vacant' AND \"OccupantEmployeeId\" IS NULL RETURNING *), " +
            "closed AS (UPDATE \"FundedPositionVersions\" SET \"ValidTo\"=now(), \"UpdatedAt\"=now() " +
            "WHERE \"FundedPositionId\" IN (SELECT \"Id\" FROM pos) AND \"ValidTo\" IS NULL RETURNING 1), " +
            "added AS (INSERT INTO \"FundedPositionVersions\" (\"Id\",\"TenantId\",\"FundedPositionId\",\"ValidFrom\",\"PositionCode\",\"GradeCode\",\"FTE\"," +
            "\"BudgetYear\",\"Status\",\"OrgUnitId\",\"JobCatalogEntryId\",\"OccupantEmployeeId\",\"CostCenter\",\"FreezeReason\",\"OperationType\",\"CreatedAt\",\"UpdatedAt\") " +
            "SELECT gen_random_uuid(), \"TenantId\", \"Id\", now(), \"PositionCode\", \"GradeCode\", \"FTE\", \"BudgetYear\", 'Occupied', \"OrgUnitId\", " +
            "\"JobCatalogEntryId\", \"OccupantEmployeeId\", \"CostCenter\", \"FreezeReason\", 'Occupied', now(), now() FROM pos RETURNING \"Id\") " +
            "SELECT (SELECT count(*) FROM pos) || '|' || (SELECT count(*) FROM closed) || '|' || COALESCE((SELECT \"Id\"::text FROM added),'');");
        var parts = row.Split('|');
        Assert.True(parts.Length == 3 && parts[0] == "1" && Guid.TryParse(parts[2], out _), $"The position allowance for {copy.Label} wrote '{row}'.");
        recorder.CaptureHttp($"copy-position-{copy.Label}", "FIXTURE", "/fixture/leaver-position", 200,
            new { copy = copy.Label, position, allowance = nameof(OccupyPositionAllowanceAsync), versionsClosed = parts[1], version = parts[2] });
        return position;
    }

    // ── The separation, by the screens (PLAN-60's path): created, approved on its chain, decided, notified, then executed by the checker.

    private static async Task<Guid> CreateRecordAsync(ScreenSession maker, LeaverCopy copy, string type, DateOnly effective, ICollection<Guid> created,
        IReadOnlyDictionary<string, string>? extra = null)
    {
        var fields = RecordFields(copy.EmployeeId, copy.FormContract, type, effective, $"{Ac} {copy.Label}");
        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
            fields[key] = value;
        var page = await maker.PostAsync($"create-{type}-{copy.Label}", "ui/hr-contracts/SeparationRecords/Create", "ui/hr-contracts/SeparationRecords/Create", fields);
        var id = await OpenRecordOfAsync(copy.EmployeeId);
        Assert.True(id is not null, $"No separation record for {copy.Label}: {(int)page.Status} {page.Alerts} {ValidationErrors(page.Html)}");
        created.Add(id!.Value);
        return id.Value;
    }

    private static async Task<Guid> ReadyToExecuteAsync(ScreenSession maker, ScreenSession checker, LeaverCopy copy, Sep60Scenario s, ICollection<Guid> created,
        string type = "Termination", IReadOnlyDictionary<string, string>? extra = null)
    {
        var record = await CreateRecordAsync(maker, copy, type, TodayInDamascus(), created, extra);
        var instance = await SubmitAsync(maker, record);
        if ((await InstanceAsync(instance)).Code == SensitiveCode)
        {
            await CustodyJourney.ApproveFromInboxAsync(CoreStep, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(ComplianceStep, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(Management, instance, s.Recorder);
        }
        else
        {
            await ApproveStandardAsync(instance, s.Recorder);
        }

        await AwaitStatusAsync(record, "Approved");
        await IssueDecisionAsync(checker, record);
        await CompleteItemAsync(checker, record, "EmployeeNotified", $"{Ac}-NOTICE-{copy.Label}");
        Assert.True(await checker.RendersAsync(Details(record), "execute"), $"The page of {copy.Label}'s record offers no execution.");
        return record;
    }

    private static async Task<DateTime> ExecuteNowAsync(ScreenSession checker, Guid record)
    {
        var executedAt = DateTime.UtcNow;
        var page = await ExecuteAsync(checker, record);
        var status = await StatusAsync(record);
        Assert.True(status is "Executing" or "AwaitingIntervention" or "Completed", $"After the execution: {status} {page.Alerts}");
        return executedAt;
    }

    /// <summary>The record's cancel after its execution, as the approver posts it on the record's page with its reason (one cancel path).</summary>
    private static async Task<ScreenPage> CancelOnThePageAsync(ScreenSession checker, Guid record, string step)
    {
        var page = await checker.PostRenderedAsync(step, Details(record), "cancel", fields: new Dictionary<string, string> { ["reason"] = CancelReason });
        var status = await StatusAsync(record);
        Assert.True(status is "Compensating" or "Cancelled", $"After the cancel: {status} {page.Alerts}");
        return page;
    }

    // ── Isolation: every service as its compose files define it, every record ended, every copy's Keycloak user disabled.

    private static async Task<List<string>> RestoreStackAsync()
    {
        var problems = new List<string>();
        try
        {
            if (await Sep62Stack.EnvironmentAsync("hr-contracts-web", "Sagas__Separation__PartyTimeoutMinutes") is not null)
            {
                await Sep62Stack.RecreateAsync("hr-contracts-web");
                if (await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.HrContractsDirect, 200) != 200)
                    problems.Add("hr-contracts-web is not ready after its restore");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add($"hr-contracts-web: {ex.Message}");
        }

        foreach (var (service, direct) in new[] { (HealthService, HealthDirect), (IdCardService, IdCardDirect), (ArchiveService, ArchiveDirect) })
        {
            try
            {
                if (!await Sep62Stack.RunningAsync(service))
                {
                    await Sep62Stack.StartServiceAsync(service);
                    if (await Sep62Stack.AwaitReadyStatusAsync(direct, 200) != 200)
                        problems.Add($"{service} is not ready after its start");
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                problems.Add($"{service}: {ex.Message}");
            }
        }

        return problems;
    }

    /// <summary>
    /// The isolation rule on every path: a record the scenario left executing or waiting is cancelled (the record's own cancel, then its
    /// intervention if its compensation waits there) and its compensation waited for; a record before its execution is cancelled by
    /// PLAN-60's cleanup; then every copy's Keycloak user ends disabled.
    /// </summary>
    private static async Task<List<string>> EndAsync(EvidenceRecorder recorder, IEnumerable<Guid> records, params Guid[] employees)
    {
        var problems = await CancelLeftoversAsync(recorder, records);
        try
        {
            foreach (var record in records.Distinct())
            {
                var status = await StatusAsync(record);
                if (status is "Executing" or "AwaitingIntervention")
                {
                    using var checker = await ScreenSession.OpenAsync(Checker, recorder);
                    var page = await checker.PostAsync("cleanup-cancel-executed", Details(record), ActionPath("Cancel", record),
                        new Dictionary<string, string> { ["reason"] = CleanupReason63 });
                    status = await PollStatusAsync(record, JourneyWindow, "Cancelled", "AwaitingIntervention", "Completed");
                    if (status is not ("Cancelled" or "Completed" or "AwaitingIntervention"))
                        problems.Add($"{record:D} is {status} after its cleanup cancel: {page.Alerts}");
                }
                else if (status == "Compensating")
                {
                    status = await PollStatusAsync(record, JourneyWindow, "Cancelled", "AwaitingIntervention");
                }

                if (status == "AwaitingIntervention" && await Sep62Api.OpenInterventionAsync("Separation", record, TimeSpan.Zero) is Guid open)
                {
                    var cancelled = await Sep62Api.InterventionAsync(Checker, open, "cancel", CleanupReason63);
                    if (cancelled != HttpStatusCode.OK)
                        problems.Add($"intervention {open:D}: cancel answered {(int)cancelled}");
                    status = await PollStatusAsync(record, JourneyWindow, "Cancelled", "Completed");
                }

                if (status is not ("Cancelled" or "Completed"))
                    problems.Add($"{record:D} is {status} at the end of the scenario");
                if (await OpenInterventionsAsync(record) > 0)
                    problems.Add($"{record:D} has an open intervention at the end of the scenario");
            }

            using var admin = await Sep62Keycloak.AdminAsync();
            foreach (var employee in employees)
            {
                var users = (await ReadAsync(Sep62Db.Auth,
                        $"SELECT COALESCE(string_agg(\"KeycloakUserId\", ','), '') FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employee:D}' AND \"KeycloakUserId\" IS NOT NULL;"))
                    .Split(',', StringSplitOptions.RemoveEmptyEntries);
                foreach (var user in users)
                {
                    if (await Sep62Keycloak.EnabledAsync(admin, user))
                        await Sep62Keycloak.SetEnabledAsync(admin, user, false);
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    /// <summary>
    /// The held HR.Health command of a cancelled separation, answered with its compensation once the service starts (P-5). The copy's
    /// active insurance card proves both: it changes (the held execution cancels it) and comes back as it was (its compensation), so it
    /// ends as before with a later <c>UpdatedAt</c> — a state the execution alone never leaves. The saga and the record stay Cancelled.
    /// </summary>
    private static async Task<object> ReleaseHeldHealthAsync(Guid record, Guid card)
    {
        var receipts = await HealthPartyReceiptsAsync();
        var cardBefore = await InsuranceAsync(card);
        var changedBefore = await InsuranceChangedAtAsync(card);
        Assert.StartsWith("1|false|", cardBefore, StringComparison.Ordinal);
        await Sep62Stack.StartServiceAsync(HealthService);
        Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(HealthDirect, 200));
        Assert.True(await PollAsync(async () => await InsuranceAsync(card) == cardBefore && await InsuranceChangedAtAsync(card) != changedBefore, JourneyWindow),
            $"HR.Health's held execution was not answered with its compensation: the card is {await InsuranceAsync(card)}, changed at {await InsuranceChangedAtAsync(card)} (before {changedBefore}).");
        Assert.Equal("Cancelled", (await SagaAsync(record))[0]);
        Assert.Equal("Cancelled", await StatusAsync(record));
        return new
        {
            receiptsBefore = receipts,
            receiptsAfter = await HealthPartyReceiptsAsync(),
            cardBefore,
            cardAfter = await InsuranceAsync(card),
            changedBefore,
            changedAfter = await InsuranceChangedAtAsync(card),
            insuranceClosed = await ChecklistAsync(record, "InsuranceClosed")
        };
    }

    // ------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac63a_The_executed_separation_vacates_the_position_with_the_decisions_number()
    {
        var s = await StartAsync("63a",
            "AC-SEP-63a: a copy that occupies a funded position, executed (Termination, today) to Completed → the position Vacant, its Vacated " +
            "version carrying the decision's number, HR.Core's evidence hrcore:vacated:{position}; central-a then creates a vacancy requisition on it",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy of a-leaver; a vacant graded BR1 position occupied by it (the fixture's named SQL allowance, with its Occupied version).
            2. Its separation (Termination, today) approved, decided, notified and executed by a-contracts-checker on PLAN-60's path → Completed.
            3. HR.Core's party vacated the position: Vacant, no occupant, its open version Vacated with the decision's number as its reference;
               the item HrCoreUpdated completed with hrcore:vacated:{position}; the copy Terminated, its eligibility RequiresReview.
            4. central-a creates a vacancy requisition on the position (RecruitmentRequisitions/Create) → Draft.
            5. Cleanup: the requisition cancelled by central-a with a reason; the copy's Keycloak user disabled.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        Guid? requisition = null;
        List<string> leftovers;
        object checks;
        try
        {
            var position = await OccupyPositionAllowanceAsync(copy, s.Recorder);
            var before = await AcceptanceLeaverFixture.PositionAsync(position);
            Assert.Equal(("Occupied", copy.EmployeeId.ToString("D"), "Occupied"), (before[0], before[1], before[2]));
            s.Before(new { copy = copy.Label, position, positionBefore = before });

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            var decision = await DecisionNumberAsync(record.Value);
            var executedAt = await ExecuteNowAsync(checker, record.Value);
            Assert.Equal("Completed", await PollStatusAsync(record.Value, JourneyWindow, "Completed", "AwaitingIntervention"));

            var after = await AcceptanceLeaverFixture.PositionAsync(position);
            Assert.Equal(("Vacant", "", "Vacated", decision), (after[0], after[1], after[2], after[3]));
            var item = await ChecklistAsync(record.Value, "HrCoreUpdated");
            Assert.StartsWith($"true|hrcore:vacated:{position:D}", item, StringComparison.Ordinal);
            Assert.True(await PollAsync(async () => (await EmployeeAsync(copy.EmployeeId))[0] == "2", TimeSpan.FromSeconds(60)), "The copy is not Terminated in HR.Core.");
            var employee = await EmployeeAsync(copy.EmployeeId);
            Assert.Equal(("2", record.Value.ToString("D"), "RequiresReview"), (employee[0], employee[1], employee[2]));

            // central-a creates a vacancy requisition on the vacated position.
            using (var central = await ScreenSession.OpenAsync(CoreStep, s.Recorder))
            {
                var page = await central.PostAsync("63a-requisition", "ui/hr-core/RecruitmentRequisitions/Create", "ui/hr-core/RecruitmentRequisitions/Create",
                    new Dictionary<string, string>
                    {
                        ["ScopeOrgUnitId"] = AcceptanceSeedIds.Br1OrgUnitId.ToString("D"),
                        ["FundedPositionId"] = position.ToString("D"),
                        ["JobTitle"] = "وظيفة شاغرة AC-SEP-63a",
                        ["JustificationNotes"] = "AC-SEP-63a: المنصب أُخلي بالفصل",
                        ["LegalSourceId"] = Syr001LegislationIds.Law50_2004,
                        ["BudgetYear"] = DateTime.UtcNow.Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["PublishingChannel"] = "PublicOnly"
                    });
                var id = await ReadAsync(Core, $"SELECT \"Id\" FROM \"RecruitmentRequisitions\" WHERE \"FundedPositionId\"='{position:D}' AND \"Status\"='Draft' LIMIT 1;");
                Assert.True(Guid.TryParse(id, out var made), $"No requisition on the vacated position: {(int)page.Status} {page.Alerts} {ValidationErrors(page.Html)}");
                requisition = made;
            }

            checks = new
            {
                copy = copy.Label,
                record,
                executedAt,
                decision,
                position = new { id = position, before, after },
                hrCoreUpdated = item,
                employee = new { status = employee[0], lastSeparation = employee[1], eligibility = employee[2] },
                requisition,
                saga = await SagaAsync(record.Value)
            };
        }
        finally
        {
            if (requisition is Guid made)
            {
                using var central = await ScreenSession.OpenAsync(CoreStep, s.Recorder);
                await central.PostAsync("63a-requisition-cancel", $"ui/hr-core/RecruitmentRequisitions/Details/{made:D}", $"ui/hr-core/RecruitmentRequisitions/Cancel/{made:D}",
                    new Dictionary<string, string> { ["reason"] = "AC-SEP-63a: تنظيف بعد السيناريو" });
            }

            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
            if (requisition is Guid r && await ReadAsync(Core, $"SELECT \"Status\" FROM \"RecruitmentRequisitions\" WHERE \"Id\"='{r:D}';") != "Cancelled")
                leftovers.Add($"requisition {r:D} is not cancelled");
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac63b_A_cancel_while_executing_gives_back_everything_the_separation_took_and_nothing_older()
    {
        var s = await StartAsync("63b",
            "AC-SEP-63b: a hired copy with its history and requests, executed with HR.Health held back, cancelled on the record's page → " +
            "Compensating then Cancelled; everything the separation took is back and nothing older moved; no ISeparationCompleted; HR.Health's " +
            "held execution answered with its compensation",
            Checker, Maker, CoreStep, Management, Health);
        s.Steps("""
            1. Fixture: a copy made by the hire path (AC-HCM-29's hire through its saga: a funded position, an active contract with the offer's
               salary, an active priced pay profile); its account; its history (a card reported lost beside an active one, a custody returned
               with proof, an IT permission revoked); its requests (a pending leave, an approved leave after the effective date, a pending
               advance); an active insurance card.
            2. hr-health-web stopped; the separation (Termination, today) approved, decided, notified and executed → every other party acknowledges.
            3. a-contracts-checker cancels it on the record's page with a reason → Compensating (its actor and time recorded), then Cancelled.
            4. Then: the pay profile active again with its amount; the contract as before; the position occupied by the copy; the old lost card
               Lost and the other Active; the custody still returned; the permission still revoked (no marker); the pending leave and advance
               Pending; the approved leave stays cancelled and is listed for re-entry on the separation's transaction; the transaction Cancelled.
            5. Negative: no ISeparationCompleted in the whole path — HR.Core's status unchanged with no last separation recorded; the login
               restored and still restored later (Auth.Directory's safety net never ran).
            6. hr-health-web started → its held execution runs and is answered with its compensation (two inbox records); its card as before.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var (copy, position) = await HiredAsync("63b-hire", s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            await AcceptanceLeaverFixture.AccountAsync(copy, s.Recorder);
            var history = await AcceptanceLeaverFixture.HistoryAsync(copy, s.Recorder);
            var requests = await AcceptanceLeaverFixture.RequestsAsync(copy, s.Recorder);
            var insurance = await AcceptanceLeaverFixture.InsuranceAsync(copy, s.Recorder);
            async Task<Dictionary<string, string>> PictureAsync() => new()
            {
                ["profiles"] = await ProfilesAsync(copy.EmployeeId),
                ["contract"] = await ContractAsync(copy.ContractId),
                ["position"] = string.Join('|', (await AcceptanceLeaverFixture.PositionAsync(position)).Take(2)),
                ["lostCard"] = await AcceptanceLeaverFixture.CardStatusAsync(history.LostCard),
                ["activeCard"] = await AcceptanceLeaverFixture.CardStatusAsync(history.ActiveCard),
                ["custody"] = (await CustodyJourney.AssignmentStatusAsync(history.ReturnedAssignment)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["permission"] = await AcceptanceLeaverFixture.PermissionAsync(history.RevokedPermission),
                ["pendingLeave"] = await LeaveAsync(requests.PendingLeave),
                ["approvedLeave"] = await LeaveAsync(requests.ApprovedLeave),
                ["advance"] = await AdvanceAsync(requests.PendingAdvance),
                ["employee"] = string.Join('|', await EmployeeAsync(copy.EmployeeId)),
                ["login"] = string.Join('|', await LoginAsync(copy.EmployeeId)),
                ["insurance"] = await InsuranceAsync(insurance)
            };

            var before = await PictureAsync();
            Assert.StartsWith("1|", before["profiles"], StringComparison.Ordinal);
            Assert.StartsWith("Active|", before["contract"], StringComparison.Ordinal);
            Assert.Equal($"Occupied|{copy.EmployeeId:D}", before["position"]);
            Assert.Equal(("1", "0", "2", "true|"), (before["lostCard"], before["activeCard"], before["custody"], before["permission"]));
            Assert.Equal(("Pending||", "Approved||", "Pending||"), (before["pendingLeave"], before["approvedLeave"], before["advance"]));
            s.Before(new { copy = copy.Label, position, history, requests, insurance, before });

            await Sep62Stack.StopServiceAsync(HealthService);
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            var executedAt = await ExecuteNowAsync(checker, record.Value);
            Assert.True(await PollAsync(async () => (await SagaAsync(record.Value)) is ["AwaitingParties", "false", "HR.Health", ..], JourneyWindow),
                $"The saga does not wait for HR.Health alone: {string.Join('|', await SagaAsync(record.Value))}");
            var during = await PictureAsync();
            Assert.Equal("0|", during["profiles"]);
            Assert.StartsWith("Terminated|", during["contract"], StringComparison.Ordinal);
            Assert.Equal("Vacant|", during["position"]);
            Assert.Equal(("3", "3"), (during["lostCard"], during["activeCard"]));
            Assert.StartsWith($"Cancelled|{record.Value:D}|", during["pendingLeave"], StringComparison.Ordinal);
            Assert.StartsWith($"Cancelled|{record.Value:D}|", during["approvedLeave"], StringComparison.Ordinal);
            Assert.StartsWith($"Cancelled|{record.Value:D}|", during["advance"], StringComparison.Ordinal);

            var cancel = await CancelOnThePageAsync(checker, record.Value, "63b-cancel");
            var firstStatus = await StatusAsync(record.Value);
            Assert.Equal("Cancelled", await PollStatusAsync(record.Value, JourneyWindow, "Cancelled", "AwaitingIntervention"));
            Assert.Equal($"true|{CancelReason}", await CancelOfAsync(record.Value));
            Assert.Equal("Cancelled", await TransactionAsync(record.Value));
            Assert.Equal("Cancelled", (await SagaAsync(record.Value))[0]);

            // The login's restoration ends Auth.Directory's give-back; then everything else is read.
            Assert.True(await PollAsync(async () => (await LoginAsync(copy.EmployeeId)) is ["true", "false", "", ..], JourneyWindow),
                $"The login is not restored: {string.Join('|', await LoginAsync(copy.EmployeeId))}");
            var after = await PictureAsync();
            Assert.Equal(before["profiles"], after["profiles"]);
            Assert.Equal(before["contract"], after["contract"]);
            Assert.Equal(before["position"], after["position"]);
            Assert.Equal(("1", "0", "2", "true|"), (after["lostCard"], after["activeCard"], after["custody"], after["permission"]));
            Assert.Equal(("Pending||", "Pending||"), (after["pendingLeave"], after["advance"]));
            Assert.StartsWith($"Cancelled|{record.Value:D}|", after["approvedLeave"], StringComparison.Ordinal);
            var reEntry = await CountAsync(Contracts,
                "SELECT count(*) FROM \"ServiceTransactionStateHistories\" h JOIN \"ServiceTransactions\" t ON t.\"Id\"=h.\"TransactionId\" " +
                $"WHERE t.\"SeparationRecordId\"='{record.Value:D}' AND h.\"Reason\" LIKE '%{requests.ApprovedLeave:D}%';");
            Assert.Equal(1, reEntry);

            // Negative: no ISeparationCompleted — HR.Core never recorded the separation, and the safety net never cut the login off again.
            Assert.Equal(before["employee"], after["employee"]);
            await Task.Delay(TimeSpan.FromSeconds(20));
            Assert.Equal(new[] { "true", "false", "" }, (await LoginAsync(copy.EmployeeId)).Take(3).ToArray());

            var held = await ReleaseHeldHealthAsync(record.Value, insurance);
            Assert.Equal(before["insurance"], await InsuranceAsync(insurance));
            checks = new
            {
                copy = copy.Label,
                record,
                executedAt,
                position,
                history,
                requests,
                before,
                during,
                cancel = new { firstStatusAfterThePost = firstStatus, alerts = cancel.Alerts, recordCancel = await CancelOfAsync(record.Value) },
                after,
                reEntryListed = reEntry,
                transaction = await TransactionAsync(record.Value),
                saga = await SagaAsync(record.Value),
                healthHeldCommand = held
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac63c_A_compensation_interrupted_times_out_and_its_resume_compensates_never_executes()
    {
        var s = await StartAsync("63c",
            "AC-SEP-63c: a compensation interrupted (IDCard stopped after its acknowledgement) times out into its intervention with the saga " +
            "still compensating; resumed while IDCard is still down → Compensating again; IDCard back → Cancelled; never Executing again",
            Checker, Maker, CoreStep, Management, Health);
        s.Steps("""
            1. Fixture: a copy with an active card (IDCard's approval path) and an active insurance card.
            2. hr-contracts-web recreated with docker-compose.acceptance-sep062-timeout.yml (one-minute timeout); hr-health-web stopped.
            3. The separation executed; once IDCard acknowledged (the card Revoked), idcard-web stopped and the separation cancelled on the
               record's page → the compensation waits for IDCard and times out into its intervention: the record AwaitingIntervention, the
               saga AwaitingIntervention with IsCompensating kept and the compensation's timeout as its reason.
            4. The intervention resumed while idcard-web is still stopped → the record and the saga Compensating again.
            5. idcard-web started → IDCard's compensation completes → Cancelled; the card Active again.
            6. Negative: from the cancel on, the record is never Executing and the saga never AwaitingParties (every state polled is kept).
            7. hr-health-web started → its held execution answered with its compensation (the insurance card changed and back as before);
               hr-contracts-web recreated as its files define it.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            var card = await AcceptanceLeaverFixture.CardAsync(copy, s.Recorder);
            var insurance = await AcceptanceLeaverFixture.InsuranceAsync(copy, s.Recorder);
            s.Before(new { copy = copy.Label, card, cardStatus = await AcceptanceLeaverFixture.CardStatusAsync(card), insurance });

            await Sep62Stack.RecreateAsync("hr-contracts-web", Sep62Stack.TimeoutOverlay);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.HrContractsDirect, 200));
            await Sep62Stack.StopServiceAsync(HealthService);

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            await ExecuteNowAsync(checker, record.Value);
            Assert.True(await PollAsync(async () => Parties((await SagaAsync(record.Value))[3]).Contains("IDCard"), JourneyWindow),
                $"IDCard did not acknowledge: {string.Join('|', await SagaAsync(record.Value))}");
            Assert.Equal("3", await AcceptanceLeaverFixture.CardStatusAsync(card));

            await Sep62Stack.StopServiceAsync(IdCardService);
            var statuses = new List<string>();
            var states = new List<string>();
            var cancel = await CancelOnThePageAsync(checker, record.Value, "63c-cancel");
            var waiting = await ObserveAsync(record.Value, statuses, states, TimeoutWindow, "AwaitingIntervention", "Cancelled");
            Assert.Equal("AwaitingIntervention", waiting);
            var timedOut = await SagaAsync(record.Value);
            Assert.Equal(("AwaitingIntervention", "true", "IDCard", CompensationTimeout), (timedOut[0], timedOut[1], timedOut[2], timedOut[5]));
            var intervention = await Sep62Api.OpenInterventionAsync("Separation", record.Value, TimeSpan.FromSeconds(60));
            Assert.True(intervention is not null, "No intervention for the compensation's timeout.");

            Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention!.Value, "resume"));
            Assert.Equal("Compensating", await ObserveAsync(record.Value, statuses, states, TimeSpan.FromSeconds(60), "Compensating"));
            // The resume API moves the record before the saga consumes IResumeSeparationSaga: the saga's own state is polled.
            Assert.True(await PollAsync(async () => (await SagaAsync(record.Value))[0] == "Compensating", TimeSpan.FromSeconds(60)),
                $"The saga is not compensating again after the resume: {string.Join('|', await SagaAsync(record.Value))}");
            var resumed = await SagaAsync(record.Value);
            Assert.Equal(("Compensating", "true"), (resumed[0], resumed[1]));

            await Sep62Stack.StartServiceAsync(IdCardService);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(IdCardDirect, 200));
            Assert.Equal("Cancelled", await ObserveAsync(record.Value, statuses, states, JourneyWindow, "Cancelled"));
            Assert.Equal("Cancelled", (await SagaAsync(record.Value))[0]);
            Assert.Equal("0", await AcceptanceLeaverFixture.CardStatusAsync(card));
            Assert.DoesNotContain("Executing", statuses);
            Assert.DoesNotContain("AwaitingParties", states);
            Assert.Equal(0, await OpenInterventionsAsync(record.Value));

            var held = await ReleaseHeldHealthAsync(record.Value, insurance);
            checks = new
            {
                copy = copy.Label,
                record,
                card,
                cancel = cancel.Alerts,
                timedOut,
                intervention,
                resumed,
                observed = new { recordStatuses = statuses, sagaStates = states },
                cardAfter = await AcceptanceLeaverFixture.CardStatusAsync(card),
                transaction = await TransactionAsync(record.Value),
                healthHeldCommand = held
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    /// <summary>
    /// AC-SEP-63d's named SQL allowance (the plan's documented SQL set-up, listed in scripts/sep063-validate.ps1): the copy, Active when its
    /// separation was approved and decided, is Retired before the execution — no screen sets a terminal status (PLAN-61).
    /// </summary>
    private static async Task<string> RetiredAllowanceAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var written = await ReadAsync(Core,
            $"WITH u AS (UPDATE \"Employees\" SET \"CurrentStatus\"=3, \"UpdatedAt\"=now() WHERE \"Id\"='{copy.EmployeeId:D}' AND \"CurrentStatus\"=0 RETURNING 1) " +
            "SELECT count(*)::text FROM u;");
        recorder.CaptureHttp($"retired-{copy.Label}", "FIXTURE", "/fixture/retired-allowance", 200, new { copy = copy.Label, allowance = nameof(RetiredAllowanceAsync), written });
        return written;
    }

    [SkippableFact]
    public async Task Ac63d_HR_Core_refuses_a_status_it_cannot_set_into_an_intervention_never_a_silent_warning()
    {
        var s = await StartAsync("63d",
            "AC-SEP-63d: a copy approved and decided while Active, then Retired (the plan's documented SQL set-up), then executed → HR.Core's " +
            "party Faulted with the transition's message, the record AwaitingIntervention, its intervention naming HR.Core",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy. Its separation (Termination, today) approved, decided and notified while the copy is Active.
            2. The copy Retired by the scenario's named SQL allowance (RetiredAllowanceAsync).
            3. a-contracts-checker executes → HR.Core's party checks the status before it acknowledges and faults with «لا يمكن تطبيق إنهاء الخدمة
               في HR.Core: حالة الموظف «Retired» لا تنتقل إلى «Terminated».»; the record AwaitingIntervention; the intervention names HR.Core
               and carries the message; HrCoreUpdated not completed; the copy still Retired.
            4. Cleanup: a-contracts-checker cancels through the intervention with a reason → the compensation runs → Cancelled.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        object checks;
        try
        {
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            Assert.Equal("0", (await EmployeeAsync(copy.EmployeeId))[0]);
            Assert.Equal("1", await RetiredAllowanceAsync(copy, s.Recorder));
            s.Before(new { copy = copy.Label, record, statusBeforeTheExecution = "Retired (3)" });

            await ExecuteNowAsync(checker, record.Value);
            Assert.Equal("AwaitingIntervention", await PollStatusAsync(record.Value, JourneyWindow, "AwaitingIntervention", "Completed"));
            var intervention = await Sep62Api.OpenInterventionAsync("Separation", record.Value, TimeSpan.FromSeconds(60));
            Assert.True(intervention is not null, "No intervention for HR.Core's refusal.");
            var row = (await InterventionAsync(intervention!.Value)).Split('|', 3);
            Assert.Equal(("Open", "HR.Core"), (row[0], row[1]));
            Assert.Contains(TransitionRefused, row[2], StringComparison.Ordinal);
            var saga = await SagaAsync(record.Value);
            Assert.Equal("HR.Core", saga[4]);
            Assert.Contains(TransitionRefused, saga[5], StringComparison.Ordinal);
            var item = await ChecklistAsync(record.Value, "HrCoreUpdated");
            Assert.StartsWith("false|", item, StringComparison.Ordinal);
            Assert.Equal("3", (await EmployeeAsync(copy.EmployeeId))[0]);

            Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention.Value, "cancel", CancelReason));
            Assert.Equal("Cancelled", await PollStatusAsync(record.Value, JourneyWindow, "Cancelled"));
            Assert.Equal("Cancelled", await TransactionAsync(record.Value));
            checks = new
            {
                copy = copy.Label,
                record,
                intervention = new { id = intervention, status = row[0], failedParty = row[1], reason = row[2] },
                saga,
                hrCoreUpdated = item,
                employeeStatus = "Retired",
                afterTheCancel = new { record = await StatusAsync(record.Value), transaction = await TransactionAsync(record.Value), saga = await SagaAsync(record.Value) }
            };
        }
        finally
        {
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac63e_The_execution_closes_the_leavers_pending_requests_and_his_approved_later_leave()
    {
        var s = await StartAsync("63e",
            "AC-SEP-63e: the execution cancels the pending leave, the pending advance and the approved leave that starts after the effective " +
            "date, each with the separation's marker; the approved leave's balance credited back; Payroll consumes ILeaveCancelled",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy with a pending leave, an approved leave starting after today (its balance debited) and a pending advance.
            2. Its separation (Termination, today) approved, decided, notified and executed → Completed.
            3. The three requests Cancelled with this separation's marker and «إنهاء خدمة»; the balance's used days back to 0; Payroll's inbox
               holds one more ILeaveCancelled; PendingRequestsClosed completed with contracts:leave=2:advance=1.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        object checks;
        try
        {
            var requests = await AcceptanceLeaverFixture.RequestsAsync(copy, s.Recorder);
            var usedBefore = await AcceptanceLeaverFixture.BalanceUsedAsync(copy, requests.ApprovedYear);
            var receiptsBefore = await PayrollLeaveCancelledReceiptsAsync();
            s.Before(new { copy = copy.Label, requests, usedBefore, receiptsBefore });

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            await ExecuteNowAsync(checker, record.Value);
            Assert.Equal("Completed", await PollStatusAsync(record.Value, JourneyWindow, "Completed", "AwaitingIntervention"));

            var marker = $"Cancelled|{record.Value:D}|إنهاء خدمة";
            var pendingLeave = await LeaveAsync(requests.PendingLeave);
            var approvedLeave = await LeaveAsync(requests.ApprovedLeave);
            var advance = await AdvanceAsync(requests.PendingAdvance);
            Assert.Equal((marker, marker, marker), (pendingLeave, approvedLeave, advance));
            Assert.Equal(requests.ApprovedDays, usedBefore);
            Assert.Equal(0, await AcceptanceLeaverFixture.BalanceUsedAsync(copy, requests.ApprovedYear));
            Assert.True(await PollAsync(async () => await PayrollLeaveCancelledReceiptsAsync() >= receiptsBefore + 1, TimeSpan.FromSeconds(60)),
                "Payroll did not consume ILeaveCancelled.");
            var item = await ChecklistAsync(record.Value, "PendingRequestsClosed");
            Assert.StartsWith("true|contracts:leave=2:advance=1", item, StringComparison.Ordinal);
            checks = new
            {
                copy = copy.Label,
                record,
                requests,
                pendingLeave,
                approvedLeave,
                advance,
                balanceUsed = new { before = usedBefore, after = 0 },
                payrollLeaveCancelled = new { before = receiptsBefore, after = await PayrollLeaveCancelledReceiptsAsync() },
                pendingRequestsClosed = item
            };
        }
        finally
        {
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    /// <summary>
    /// The old role of f's eligible copy, granted on the directory's own screen (AuthUsers/Edit) by a-directory-checker: a role that is not
    /// privileged (no second approver), synced to Keycloak by the screen. Answers its name.
    /// </summary>
    private static async Task<string> GrantOldRoleAsync(LeaverAccount account, Sep60Scenario s)
    {
        var role = (await ReadAsync(Sep62Db.Auth,
            "SELECT \"Id\"::text || '|' || \"Name\" FROM \"Roles\" WHERE \"Name\" IN ('hr-training','hr-health','hr-movements') " +
            $"AND \"TenantId\"='{AcceptanceSeedIds.AgencyAId:D}' " +
            "ORDER BY array_position(ARRAY['hr-training','hr-health','hr-movements'], \"Name\") LIMIT 1;")).Split('|');
        AcceptanceGate.RequireData(s.Recorder, role.Length == 2,
            "لا يوجد في الدليل دور غير حساس يُمنح للنسخة", "No non-privileged role (hr-training, hr-health, hr-movements) is in the directory.");
        var held = (await ReadAsync(Sep62Db.Auth,
                $"SELECT COALESCE(string_agg(\"RoleId\"::text, ','),'') FROM \"UserRoles\" WHERE \"AuthUserId\"='{account.LoginId:D}';"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Append(role[0]).Distinct().ToList();
        var fields = new Dictionary<string, string> { ["isActive"] = "true" };
        for (var i = 0; i < held.Count; i++)
            fields[$"selectedRoles[{i}]"] = held[i];
        using var directory = await ScreenSession.OpenAsync(DirectoryChecker, s.Recorder);
        var edit = $"ui/auth-directory/AuthUsers/Edit/{account.LoginId:D}";
        var page = await directory.PostAsync("63f-grant-old-role", edit, edit, fields);
        Assert.True((int)page.Status < 400, $"AuthUsers/Edit: {(int)page.Status} {page.Alerts}");
        return role[1];
    }

    /// <summary>A copy separated by the journey to Completed (the type's chain), and its record.</summary>
    private static async Task<Guid> SeparatedAsync(ScreenSession maker, ScreenSession checker, LeaverCopy copy, Sep60Scenario s, ICollection<Guid> created,
        string type, IReadOnlyDictionary<string, string>? extra = null)
    {
        var record = await ReadyToExecuteAsync(maker, checker, copy, s, created, type, extra);
        await ExecuteNowAsync(checker, record);
        var end = await PollStatusAsync(record, JourneyWindow, "Completed", "AwaitingIntervention");
        Assert.True(end == "Completed", $"The {type} of {copy.Label} ended {end}: {string.Join('|', await SagaAsync(record))}");
        Assert.True(await PollAsync(async () => (await EmployeeAsync(copy.EmployeeId))[1] == record.ToString("D"), TimeSpan.FromSeconds(60)),
            $"HR.Core did not record the {type} of {copy.Label}.");
        return record;
    }

    private static string EmployeePage(Guid employee) => $"ui/hr-core/Employees/Details/{employee:D}";

    private static string ReviewPath(Guid employee) => $"ui/hr-core/Employees/RecordRehireReview/{employee:D}";

    [SkippableFact]
    public async Task Ac63f_A_leaver_is_rehired_by_rule_with_the_default_role_only()
    {
        var s = await StartAsync("63f",
            "AC-SEP-63f: an eligible leaver (Retirement) hired again by the recruitment path's link → PendingActivation, its Keycloak user " +
            "enabled with hr-employee only, Active after the hire saga; a disciplinary leaver refused without a review and accepted once " +
            "a-management-approver recorded it (central-a cannot: 403); a death refused, always",
            CoreStep, Management, Maker, Checker, ComplianceStep, DirectoryChecker);
        s.Steps("""
            1. Fixture: three copies with their accounts. The eligible one is given an old role on the directory's own screen (AuthUsers/Edit by
               a-directory-checker, synced to Keycloak).
            2. Each separated by the journey to Completed: a Retirement (→ Retired, Eligible), a Disciplinary on its sensitive chain
               (→ Terminated, RequiresReview), a Death with its certificate (→ Deceased, Ineligible).
            3. An accepted application (AC-HCM-29's path); central-a links the eligible copy on the Hire page → Hired; the copy PendingActivation;
               its Keycloak user enabled with hr-employee and default-roles-* only (not the old role); its login restored; then the hire
               through its saga → Active.
            4. A second accepted application. Negatives: the disciplinary copy's link refused (a review is missing); central-a's review
               refused (403); the death copy's link refused («لا إعادة تعيين لموظف متوفى.»), its status Deceased.
            5. a-management-approver records the review on the employee's page with its reason → the disciplinary copy's link accepted
               (PendingActivation), then its hire through its saga → Active.
            6. Cleanup: every copy's Keycloak user disabled.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var eligible = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var disciplinary = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var death = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        var started = DateTime.UtcNow;
        List<string> leftovers;
        object checks;
        try
        {
            var account = await AcceptanceLeaverFixture.AccountAsync(eligible, s.Recorder);
            await AcceptanceLeaverFixture.AccountAsync(disciplinary, s.Recorder);
            var oldRole = await GrantOldRoleAsync(account, s);
            using var admin = await Sep62Keycloak.AdminAsync();
            Assert.True(await PollAsync(async () => (await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId)).Contains(oldRole), TimeSpan.FromSeconds(30)),
                $"The old role {oldRole} is not on the eligible copy's Keycloak user.");
            var rolesBefore = await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId);
            s.Before(new { eligible = eligible.Label, disciplinary = disciplinary.Label, death = death.Label, oldRole, rolesBefore });

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            var today = TodayInDamascus();
            var eligibleRecord = await SeparatedAsync(maker, checker, eligible, s, created, "Retirement");
            var disciplinaryRecord = await SeparatedAsync(maker, checker, disciplinary, s, created, "Disciplinary");
            var deathRecord = await SeparatedAsync(maker, checker, death, s, created, "Death",
                new Dictionary<string, string> { ["EvidenceReference"] = "شهادة وفاة رقم س-2026-ستون-ثلاثة", ["EvidenceDate"] = Iso(today) });
            var separated = new
            {
                eligible = await EmployeeAsync(eligible.EmployeeId),
                disciplinary = await EmployeeAsync(disciplinary.EmployeeId),
                death = await EmployeeAsync(death.EmployeeId)
            };
            Assert.Equal(("3", "Eligible"), (separated.eligible[0], separated.eligible[2]));
            Assert.Equal(("2", "RequiresReview"), (separated.disciplinary[0], separated.disciplinary[2]));
            Assert.Equal(("7", "Ineligible"), (separated.death[0], separated.death[2]));
            Assert.True(await PollAsync(async () => !await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId), TimeSpan.FromSeconds(60)),
                "The eligible copy's Keycloak user is still enabled after its separation.");

            // 3. The eligible copy, linked by central-a on the Hire page.
            var first = await AcHcm29HireContractTests.PrepareRehireApplicationAsync("63f-eligible");
            var (eligibleHired, eligiblePage) = await first.LinkAsync(eligible.EmployeeId, "link-eligible");
            Assert.True(eligibleHired, $"The eligible copy's link was refused: {AcS2s42TrustBoundaryTests.Alerts(eligiblePage)} {ValidationErrors(eligiblePage)}");
            Assert.Equal("10", (await EmployeeAsync(eligible.EmployeeId))[0]);
            Assert.True(await PollAsync(async () => await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId), TimeSpan.FromSeconds(90)),
                "The eligible copy's Keycloak user is not enabled after the rehire.");
            Assert.True(await PollAsync(async () => (await LoginAsync(eligible.EmployeeId)) is ["true", "false", "", ""], TimeSpan.FromSeconds(60)),
                $"The eligible copy's login is not restored: {string.Join('|', await LoginAsync(eligible.EmployeeId))}");
            var rolesAfter = await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId);
            Assert.Equal(["hr-employee"], rolesAfter.Where(r => !r.StartsWith("default-roles-", StringComparison.Ordinal)).ToArray());
            Assert.DoesNotContain(oldRole, rolesAfter);
            var eligibleHire = await first.CompleteAsync(eligible.EmployeeId, "complete-eligible");
            Assert.True(await PollAsync(async () => (await EmployeeAsync(eligible.EmployeeId))[0] == "0", JourneyWindow),
                $"The rehired copy is not Active after its hire saga: {string.Join('|', await EmployeeAsync(eligible.EmployeeId))}");

            // 4. The negatives, on a second application.
            var second = await AcHcm29HireContractTests.PrepareRehireApplicationAsync("63f-review");
            var (discWithout, discWithoutPage) = await second.LinkAsync(disciplinary.EmployeeId, "link-disciplinary-without-review");
            Assert.False(discWithout, "The disciplinary copy was rehired without a review.");
            Assert.Contains(ReviewMissing, discWithoutPage, StringComparison.Ordinal);
            Assert.Equal("2", (await EmployeeAsync(disciplinary.EmployeeId))[0]);

            ScreenPage centralReview;
            using (var central = await ScreenSession.OpenAsync(CoreStep, s.Recorder))
                centralReview = await central.PostAsync("63f-review-central", EmployeePage(disciplinary.EmployeeId), ReviewPath(disciplinary.EmployeeId),
                    new Dictionary<string, string> { ["reason"] = ReviewReason });
            Assert.Equal(HttpStatusCode.Forbidden, centralReview.Status);
            Assert.Equal("", (await EmployeeAsync(disciplinary.EmployeeId))[3]);

            var (deathHired, deathPage) = await second.LinkAsync(death.EmployeeId, "link-death");
            Assert.False(deathHired, "The death copy was rehired.");
            Assert.Contains(Deceased, deathPage, StringComparison.Ordinal);
            Assert.Equal("7", (await EmployeeAsync(death.EmployeeId))[0]);

            // 5. The review by the approver, in his own session; then the link accepted.
            ScreenPage review;
            using (var approver = await ScreenSession.OpenAsync(Management, s.Recorder))
                review = await approver.PostAsync("63f-review", EmployeePage(disciplinary.EmployeeId), ReviewPath(disciplinary.EmployeeId),
                    new Dictionary<string, string> { ["reason"] = ReviewReason });
            Assert.True((int)review.Status < 400, $"RecordRehireReview: {(int)review.Status} {review.Alerts}");
            var approverId = await PersonaIdAsync(Management);
            Assert.Equal(approverId.ToString("D"), (await EmployeeAsync(disciplinary.EmployeeId))[3]);
            var (discWith, discWithPage) = await second.LinkAsync(disciplinary.EmployeeId, "link-disciplinary-reviewed");
            Assert.True(discWith, $"The reviewed disciplinary copy's link was refused: {AcS2s42TrustBoundaryTests.Alerts(discWithPage)} {ValidationErrors(discWithPage)}");
            Assert.Equal("10", (await EmployeeAsync(disciplinary.EmployeeId))[0]);
            var disciplinaryHire = await second.CompleteAsync(disciplinary.EmployeeId, "complete-disciplinary");
            Assert.True(await PollAsync(async () => (await EmployeeAsync(disciplinary.EmployeeId))[0] == "0", JourneyWindow),
                "The reviewed copy is not Active after its hire saga.");

            checks = new
            {
                records = new { eligible = eligibleRecord, disciplinary = disciplinaryRecord, death = deathRecord },
                separated,
                eligible = new
                {
                    copy = eligible.Label,
                    application = first.ApplicationId,
                    oldRole,
                    rolesBefore,
                    rolesAfter,
                    login = await LoginAsync(eligible.EmployeeId),
                    hireTransaction = eligibleHire,
                    employee = await EmployeeAsync(eligible.EmployeeId)
                },
                negatives = new
                {
                    application = second.ApplicationId,
                    disciplinaryWithoutReview = AcS2s42TrustBoundaryTests.Alerts(discWithoutPage),
                    centralReview = (int)centralReview.Status,
                    death = AcS2s42TrustBoundaryTests.Alerts(deathPage)
                },
                disciplinary = new
                {
                    copy = disciplinary.Label,
                    reviewApprover = approverId,
                    hireTransaction = disciplinaryHire,
                    employee = await EmployeeAsync(disciplinary.EmployeeId)
                }
            };
        }
        finally
        {
            leftovers = await EndAsync(s.Recorder, created, eligible.EmployeeId, disciplinary.EmployeeId, death.EmployeeId);
            leftovers.AddRange(await EndHireLeftoversAsync(s.Recorder, started));
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(created.Select(c => (Guid?)c).ToArray());
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>
    /// f's isolation rule: a hire intervention the scenario opened is cancelled through the API (the hire saga compensates), and a requisition
    /// it created that no hire closed is cancelled by central-a.
    /// </summary>
    private static async Task<List<string>> EndHireLeftoversAsync(EvidenceRecorder recorder, DateTime since)
    {
        var problems = new List<string>();
        try
        {
            var open = (await ReadAsync(Contracts,
                    "SELECT COALESCE(string_agg(\"Id\"::text, ','), '') FROM \"ProcessInterventions\" WHERE \"SagaType\"='Hire' AND \"Status\"='Open' " +
                    $"AND \"CreatedAt\" >= '{since:yyyy-MM-dd HH:mm:ss}';"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var id in open)
            {
                var cancelled = await Sep62Api.InterventionAsync(Checker, Guid.Parse(id), "cancel", CleanupReason63);
                if (cancelled != HttpStatusCode.OK)
                    problems.Add($"hire intervention {id}: cancel answered {(int)cancelled}");
            }

            var requisitions = (await ReadAsync(Core,
                    "SELECT COALESCE(string_agg(\"Id\"::text, ','), '') FROM \"RecruitmentRequisitions\" WHERE \"JobTitle\"='وظيفة AC-HCM-29' " +
                    $"AND \"Status\" IN ('Draft','PendingApproval','Approved','Published') AND \"CreatedAt\" >= '{since:yyyy-MM-dd HH:mm:ss}';"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (requisitions.Length > 0)
            {
                using var central = await ScreenSession.OpenAsync(CoreStep, recorder);
                foreach (var id in requisitions)
                {
                    var page = await central.PostAsync("63f-cleanup-requisition", $"ui/hr-core/RecruitmentRequisitions/Details/{id}",
                        $"ui/hr-core/RecruitmentRequisitions/Cancel/{id}", new Dictionary<string, string> { ["reason"] = CleanupReason63 });
                    if (await ReadAsync(Core, $"SELECT \"Status\" FROM \"RecruitmentRequisitions\" WHERE \"Id\"='{id}';") != "Cancelled")
                        problems.Add($"requisition {id} is left open ({(int)page.Status} {page.Alerts})");
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    // ------------------------------------------------------------------------------------------------ g

    /// <summary>
    /// AC-SEP-63g's named SQL allowance (listed in scripts/sep063-validate.ps1): the position the separation vacated given to someone else (a
    /// second copy) as the hire closure writes an occupancy — the position Occupied by him, its open version closed, an Occupied version
    /// added. Answers that version, which <see cref="UndoSomeoneElseAllowanceAsync"/> removes.
    /// </summary>
    private static async Task<Guid> SomeoneElseAllowanceAsync(Guid position, Guid someoneElse, EvidenceRecorder recorder)
    {
        var row = await ReadAsync(Core,
            "WITH pos AS (UPDATE \"FundedPositions\" SET \"Status\"='Occupied', \"OccupantEmployeeId\"=" +
            $"'{someoneElse:D}', \"UpdatedAt\"=now() WHERE \"Id\"='{position:D}' AND \"Status\"='Vacant' AND \"OccupantEmployeeId\" IS NULL RETURNING *), " +
            "closed AS (UPDATE \"FundedPositionVersions\" SET \"ValidTo\"=now(), \"UpdatedAt\"=now() " +
            "WHERE \"FundedPositionId\" IN (SELECT \"Id\" FROM pos) AND \"ValidTo\" IS NULL RETURNING 1), " +
            "added AS (INSERT INTO \"FundedPositionVersions\" (\"Id\",\"TenantId\",\"FundedPositionId\",\"ValidFrom\",\"PositionCode\",\"GradeCode\",\"FTE\"," +
            "\"BudgetYear\",\"Status\",\"OrgUnitId\",\"JobCatalogEntryId\",\"OccupantEmployeeId\",\"CostCenter\",\"FreezeReason\",\"OperationType\",\"CreatedAt\",\"UpdatedAt\") " +
            "SELECT gen_random_uuid(), \"TenantId\", \"Id\", now(), \"PositionCode\", \"GradeCode\", \"FTE\", \"BudgetYear\", 'Occupied', \"OrgUnitId\", " +
            "\"JobCatalogEntryId\", \"OccupantEmployeeId\", \"CostCenter\", \"FreezeReason\", 'Occupied', now(), now() FROM pos RETURNING \"Id\") " +
            "SELECT (SELECT count(*) FROM pos) || '|' || (SELECT count(*) FROM closed) || '|' || COALESCE((SELECT \"Id\"::text FROM added),'');");
        var parts = row.Split('|');
        Assert.True(parts.Length == 3 && parts[0] == "1" && Guid.TryParse(parts[2], out _), $"The someone-else allowance wrote '{row}'.");
        recorder.CaptureHttp("63g-someone-else", "FIXTURE", "/fixture/someone-else-allowance", 200,
            new { position, someoneElse, allowance = nameof(SomeoneElseAllowanceAsync), versionsClosed = parts[1], version = parts[2] });
        return Guid.Parse(parts[2]);
    }

    /// <summary>
    /// The undo of <see cref="SomeoneElseAllowanceAsync"/> in g's clean-up: its version removed, the version it closed open again, the
    /// position Vacant with no occupant — as the separation left it.
    /// </summary>
    private static async Task<string> UndoSomeoneElseAllowanceAsync(Guid position, Guid someoneElse, Guid version, EvidenceRecorder recorder)
    {
        var row = await ReadAsync(Core,
            $"WITH gone AS (DELETE FROM \"FundedPositionVersions\" WHERE \"Id\"='{version:D}' AND \"OccupantEmployeeId\"='{someoneElse:D}' " +
            "RETURNING \"FundedPositionId\", \"ValidFrom\"), " +
            "reopened AS (UPDATE \"FundedPositionVersions\" SET \"ValidTo\"=NULL, \"UpdatedAt\"=now() WHERE \"FundedPositionId\"=(SELECT \"FundedPositionId\" FROM gone) " +
            "AND \"ValidTo\"=(SELECT \"ValidFrom\" FROM gone) RETURNING 1), " +
            "pos AS (UPDATE \"FundedPositions\" SET \"Status\"='Vacant', \"OccupantEmployeeId\"=NULL, \"UpdatedAt\"=now() " +
            $"WHERE \"Id\"='{position:D}' AND \"OccupantEmployeeId\"='{someoneElse:D}' RETURNING 1) " +
            "SELECT (SELECT count(*) FROM gone) || '|' || (SELECT count(*) FROM reopened) || '|' || (SELECT count(*) FROM pos);");
        recorder.CaptureHttp("63g-someone-else-undo", "FIXTURE", "/fixture/someone-else-undo", 200,
            new { position, someoneElse, allowance = nameof(UndoSomeoneElseAllowanceAsync), written = row });
        return row;
    }

    /// <summary>
    /// AC-SEP-63g's clean-up, a named SQL allowance (listed in scripts/sep063-validate.ps1): the position the class's allowance gave the copy
    /// is vacant again — its open version closed, a Vacated version written — so the class leaves no position it took (P-11). Only while
    /// the copy holds it.
    /// </summary>
    private static async Task<string> ReleasePositionAllowanceAsync(Guid position, Guid copy, EvidenceRecorder recorder)
    {
        var row = await ReadAsync(Core,
            "WITH pos AS (UPDATE \"FundedPositions\" SET \"Status\"='Vacant', \"OccupantEmployeeId\"=NULL, \"UpdatedAt\"=now() " +
            $"WHERE \"Id\"='{position:D}' AND \"OccupantEmployeeId\"='{copy:D}' AND \"Status\"='Occupied' RETURNING *), " +
            "closed AS (UPDATE \"FundedPositionVersions\" SET \"ValidTo\"=now(), \"UpdatedAt\"=now() " +
            "WHERE \"FundedPositionId\" IN (SELECT \"Id\" FROM pos) AND \"ValidTo\" IS NULL RETURNING 1), " +
            "added AS (INSERT INTO \"FundedPositionVersions\" (\"Id\",\"TenantId\",\"FundedPositionId\",\"ValidFrom\",\"PositionCode\",\"GradeCode\",\"FTE\"," +
            "\"BudgetYear\",\"Status\",\"OrgUnitId\",\"JobCatalogEntryId\",\"OccupantEmployeeId\",\"CostCenter\",\"FreezeReason\",\"OperationType\",\"CreatedAt\",\"UpdatedAt\") " +
            "SELECT gen_random_uuid(), \"TenantId\", \"Id\", now(), \"PositionCode\", \"GradeCode\", \"FTE\", \"BudgetYear\", 'Vacant', \"OrgUnitId\", " +
            "\"JobCatalogEntryId\", NULL, \"CostCenter\", \"FreezeReason\", 'Vacated', now(), now() FROM pos RETURNING \"Id\") " +
            "SELECT (SELECT count(*) FROM pos) || '|' || (SELECT count(*) FROM closed) || '|' || (SELECT count(*) FROM added);");
        recorder.CaptureHttp("63g-release-position", "FIXTURE", "/fixture/release-position-allowance", 200,
            new { position, copy, allowance = nameof(ReleasePositionAllowanceAsync), written = row });
        return row;
    }

    [SkippableFact]
    public async Task Ac63g_A_compensation_never_writes_over_a_position_someone_else_now_holds()
    {
        var s = await StartAsync("63g",
            "AC-SEP-63g: the position a held-back separation vacated is given to someone else, then the separation is cancelled → HR.Core's " +
            "compensation Faulted («المنصب أُسند لغيره …»), the record AwaitingIntervention, the new assignment intact; the assignment undone and " +
            "the intervention resumed → Cancelled",
            Checker, Maker, CoreStep, Management, Health);
        s.Steps("""
            1. Fixture: a copy occupying a position (the class's allowance), with an active insurance card, and a second copy, the «someone else».
            2. hr-health-web stopped; the separation executed → HR.Core's party vacated the position (hrcore:vacated:{position}).
            3. The position given to the second copy (the scenario's named SQL allowance); the separation cancelled on the record's page.
            4. → HR.Core's compensation faults with «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل»; the record AwaitingIntervention, the
               saga still compensating; the position still the second copy's.
            5. Cleanup in the scenario: the other assignment undone (the allowance's undo), the intervention resumed → the position the copy's
               again, Cancelled; hr-health-web started → its held execution answered with its compensation.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var other = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        Guid? position = null;
        Guid? version = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            position = await OccupyPositionAllowanceAsync(copy, s.Recorder);
            var insurance = await AcceptanceLeaverFixture.InsuranceAsync(copy, s.Recorder);
            s.Before(new { copy = copy.Label, other = other.Label, position, insurance, positionBefore = await AcceptanceLeaverFixture.PositionAsync(position.Value) });

            await Sep62Stack.StopServiceAsync(HealthService);
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            await ExecuteNowAsync(checker, record.Value);
            Assert.True(await PollAsync(async () => (await SagaAsync(record.Value)) is ["AwaitingParties", "false", "HR.Health", ..], JourneyWindow),
                $"The saga does not wait for HR.Health alone: {string.Join('|', await SagaAsync(record.Value))}");
            Assert.StartsWith($"true|hrcore:vacated:{position:D}", await ChecklistAsync(record.Value, "HrCoreUpdated"), StringComparison.Ordinal);
            Assert.Equal("Vacant", (await AcceptanceLeaverFixture.PositionAsync(position.Value))[0]);

            version = await SomeoneElseAllowanceAsync(position.Value, other.EmployeeId, s.Recorder);
            var given = await AcceptanceLeaverFixture.PositionAsync(position.Value);
            var cancel = await CancelOnThePageAsync(checker, record.Value, "63g-cancel");
            Assert.Equal("AwaitingIntervention", await PollStatusAsync(record.Value, JourneyWindow, "AwaitingIntervention", "Cancelled"));
            var intervention = await Sep62Api.OpenInterventionAsync("Separation", record.Value, TimeSpan.FromSeconds(60));
            Assert.True(intervention is not null, "No intervention for HR.Core's compensation.");
            var row = (await InterventionAsync(intervention!.Value)).Split('|', 3);
            Assert.Equal(("Open", "HR.Core"), (row[0], row[1]));
            Assert.Contains(PositionTaken, row[2], StringComparison.Ordinal);
            var saga = await SagaAsync(record.Value);
            Assert.Equal(("AwaitingIntervention", "true"), (saga[0], saga[1]));
            var intact = await AcceptanceLeaverFixture.PositionAsync(position.Value);
            Assert.Equal(("Occupied", other.EmployeeId.ToString("D")), (intact[0], intact[1]));

            var undone = await UndoSomeoneElseAllowanceAsync(position.Value, other.EmployeeId, version.Value, s.Recorder);
            Assert.Equal("1|1|1", undone);
            version = null;
            Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention.Value, "resume"));
            Assert.Equal("Cancelled", await PollStatusAsync(record.Value, JourneyWindow, "Cancelled"));
            var back = await AcceptanceLeaverFixture.PositionAsync(position.Value);
            Assert.Equal(("Occupied", copy.EmployeeId.ToString("D"), "Occupied"), (back[0], back[1], back[2]));

            var held = await ReleaseHeldHealthAsync(record.Value, insurance);
            checks = new
            {
                copy = copy.Label,
                other = other.Label,
                record,
                position,
                givenToSomeoneElse = given,
                cancel = cancel.Alerts,
                intervention = new { id = intervention, status = row[0], failedParty = row[1], reason = row[2] },
                saga,
                intact,
                undone,
                back,
                transaction = await TransactionAsync(record.Value),
                healthHeldCommand = held
            };
        }
        finally
        {
            if (position is Guid p && version is Guid v)
                await UndoSomeoneElseAllowanceAsync(p, other.EmployeeId, v, s.Recorder);
            restored = await RestoreStackAsync();
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId, other.EmployeeId);
            // The position the class gave the copy, vacant again once its separation ended (cancelled: the copy holds it again).
            if (position is Guid taken)
            {
                await ReleasePositionAllowanceAsync(taken, copy.EmployeeId, s.Recorder);
                var end = await AcceptanceLeaverFixture.PositionAsync(taken);
                if (end[0] != "Vacant")
                    leftovers.Add($"position {taken:D} is {end[0]} ({end[1]}) at the end");
            }
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>PLAN-81: the separation's transaction in HR.Contracts — its state and the archive's reference.</summary>
    private static async Task<string[]> SeparationTransactionAsync(Guid record) =>
        (await SeparationJourney.ReadAsync("hr_contracts_db",
            $"SELECT \"State\" || '|' || coalesce(\"ArchiveReference\", 'none') FROM \"ServiceTransactions\" WHERE \"SeparationRecordId\"='{record:D}';")).Split('|');

    // ------------------------------------------------------------------------------------------------ h

    [SkippableFact]
    public async Task Ac63h_A_late_acknowledgement_is_recorded_and_the_resume_sends_only_the_missing_party()
    {
        var s = await StartAsync("63h",
            "AC-SEP-63h: HR.Health and Records.Archive held back, the saga times out into its intervention; HR.Health back → its late " +
            "acknowledgement recorded; the resume sends only Records.Archive again (HR.Health executed once); Records.Archive back → Completed",
            Checker, Maker, CoreStep, Management, Health);
        s.Steps("""
            1. Fixture: a copy with an active insurance card.
            2. hr-contracts-web recreated with the one-minute timeout; hr-health-web and records-archive-web stopped; the separation executed
               → the saga times out into its intervention, waiting for both.
            3. hr-health-web started → its late acknowledgement recorded: HR.Health among the completed parties, only Records.Archive pending,
               the record still AwaitingIntervention; HR.Health's queue took the nine held commands (every party's command reaches every
               party's queue); the card cancelled with the separation's marker.
            4. a-contracts-checker resumes the intervention → only Records.Archive is sent again: exactly one more command on HR.Health's
               queue (two if HR.Health were sent again), its card and its last change unchanged.
            5. records-archive-web started → Completed, and the separation's transaction Archived with the reference of its item (PLAN-81); both
               services and hr-contracts-web restored.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker63);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            var insurance = await AcceptanceLeaverFixture.InsuranceAsync(copy, s.Recorder);
            s.Before(new { copy = copy.Label, insurance, card = await InsuranceAsync(insurance) });

            await Sep62Stack.RecreateAsync("hr-contracts-web", Sep62Stack.TimeoutOverlay);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.HrContractsDirect, 200));
            await Sep62Stack.StopServiceAsync(HealthService);
            await Sep62Stack.StopServiceAsync(ArchiveService);

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            await ExecuteNowAsync(checker, record.Value);
            Assert.Equal("AwaitingIntervention", await PollStatusAsync(record.Value, TimeoutWindow, "AwaitingIntervention", "Completed"));
            var timedOut = await SagaAsync(record.Value);
            Assert.Equal(("AwaitingIntervention", "false"), (timedOut[0], timedOut[1]));
            Assert.Equal(new[] { "HR.Health", "Records.Archive" }, Parties(timedOut[2]).OrderBy(p => p, StringComparer.Ordinal).ToArray());
            var intervention = await Sep62Api.OpenInterventionAsync("Separation", record.Value, TimeSpan.FromSeconds(60));
            Assert.True(intervention is not null, "No intervention for the timeout.");

            var receipts = await HealthPartyReceiptsAsync();
            await Sep62Stack.StartServiceAsync(HealthService);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(HealthDirect, 200));
            Assert.True(await PollAsync(async () => Parties((await SagaAsync(record.Value))[3]).Contains("HR.Health"), JourneyWindow),
                $"HR.Health's late acknowledgement is not recorded: {string.Join('|', await SagaAsync(record.Value))}");
            var late = await SagaAsync(record.Value);
            Assert.Equal(("AwaitingIntervention", "Records.Archive"), (late[0], late[2]));
            Assert.Equal("AwaitingIntervention", await StatusAsync(record.Value));
            // Each of the nine commands the execution published was fanned out to HR.Health's queue while it was stopped; each recorded once.
            Assert.True(await PollAsync(async () => await HealthPartyReceiptsAsync() >= receipts + 9, TimeSpan.FromSeconds(60)),
                $"HR.Health did not take its held queue: {await HealthPartyReceiptsAsync()} after {receipts}.");
            var held = await HealthPartyReceiptsAsync();
            Assert.Equal(receipts + 9, held);
            var cardLate = await InsuranceAsync(insurance);
            var changedLate = await InsuranceChangedAtAsync(insurance);
            Assert.Contains("|true|", cardLate, StringComparison.Ordinal);
            Assert.Contains($"separation-saga:{record.Value:N}", cardLate, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention!.Value, "resume"));
            Assert.True(await PollAsync(async () => (await SagaAsync(record.Value))[0] == "AwaitingParties", TimeSpan.FromSeconds(60)),
                $"The resume did not send the missing party: {string.Join('|', await SagaAsync(record.Value))}");
            var resumed = await SagaAsync(record.Value);
            Assert.Equal("Records.Archive", resumed[2]);
            // The resume publishes one command — Records.Archive's — which reaches HR.Health's queue too: exactly one more record, never two.
            Assert.True(await PollAsync(async () => await HealthPartyReceiptsAsync() >= held + 1, TimeSpan.FromSeconds(60)),
                "The resume's command did not reach the queues.");

            // A second one-minute timeout may come before Records.Archive answers; its late acknowledgement then ends the saga the same way.
            await Sep62Stack.StartServiceAsync(ArchiveService);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(ArchiveDirect, 200));
            Assert.Equal("Completed", await PollStatusAsync(record.Value, JourneyWindow, "Completed"));
            Assert.Equal(held + 1, await HealthPartyReceiptsAsync());
            Assert.Equal((cardLate, changedLate), (await InsuranceAsync(insurance), await InsuranceChangedAtAsync(insurance)));

            // PLAN-81 (P-8, P-15): the separation's transaction is archived by the archive's answer alone, with the reference of its one item.
            Assert.True(await PollAsync(async () => await SeparationTransactionAsync(record.Value) is ["Archived", _], JourneyWindow),
                $"The separation's transaction: {string.Join('|', await SeparationTransactionAsync(record.Value))}");
            var archiveReference = (await SeparationTransactionAsync(record.Value))[1];
            Assert.Equal(archiveReference, await SeparationJourney.ReadAsync("archive_db",
                $"SELECT coalesce(string_agg(\"ReferenceNumber\", ','), 'none') FROM \"ArchiveItems\" WHERE \"SourceType\"='separation' AND \"SourceId\"='{record.Value:D}';"));
            Assert.StartsWith("ARC-SEP-", archiveReference, StringComparison.Ordinal);
            checks = new
            {
                copy = copy.Label,
                record,
                timedOut,
                intervention,
                late,
                resumed,
                archiveReference,
                healthReceipts = new { before = receipts, held, afterTheResume = await HealthPartyReceiptsAsync() },
                card = cardLate,
                end = new { record = await StatusAsync(record.Value), saga = await SagaAsync(record.Value) }
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await EndAsync(s.Recorder, created, copy.EmployeeId);
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }
}
