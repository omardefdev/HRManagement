using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.SeparationJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-SEP-62a..h (PLAN-62, P-12) on the production-like profile with the acceptance Keycloak (the directory sync enabled and required): a
/// leaver's access cut off in Keycloak itself and confirmed (a), the cut-off with Keycloak down (b) and with the sync off (c), a hire's
/// account provisioned and retried (d), the real clearance (e), the insurance closed (f), the compensation limited to what one separation
/// took (g), and the daily reconciliation on demand (h). Each scenario takes new copies of <c>a-leaver</c> (no persona is added: g's
/// «a-leaver-sec» is a second copy whose account is disabled for security on the directory's screen). The class stops Keycloak and
/// recreates or stops services, so it runs alone, in a stage job of its own (the <c>identity</c> group); every scenario leaves Keycloak running and every service as
/// its compose files define it, whatever happened, and no asset or device assigned to a copy. psql only reads.
/// </summary>
[Trait("Plan", "62")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcSep62AccessClearanceTests
{
    private const string Ac = "AC-SEP-62";
    private const string Template = AcceptanceLeaverFixture.TemplatePersona;
    private const string DirectoryMaker = "a-directory-maker";
    private const string DirectoryChecker = "a-directory-checker";
    private const string LogisticsMaker = "a-logistics-maker";
    private const string It = "a-it";
    private const string Health = "a-health";
    private const string AuthPrefix = "تعذّر تعطيل حساب الدخول في Keycloak";
    private const int RevokedCard = 4;

    /// <summary>A page an hr-employee's cookie session reaches through the gateway (the self-service portal; /ui/ess/ alone is not exposed).</summary>
    private const string EssPage = "/ui/ess/EssPortal";
    private static readonly TimeSpan CutOffWindow = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan JourneyWindow = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan SessionWindow = TimeSpan.FromMinutes(7);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [Template], key, scenario, personas);

    // ── Reads.

    /// <summary>The copy's login: IsActive|IdpDisabledAt set|IdpDisabledBySeparationId|IdpRemovedRolesJson.</summary>
    private static async Task<string[]> LoginAsync(Guid employee) =>
        (await ReadAsync(Sep62Db.Auth,
            "SELECT \"IsActive\"::text || '|' || (\"IdpDisabledAt\" IS NOT NULL)::text || '|' || COALESCE(\"IdpDisabledBySeparationId\"::text,'') || '|' || " +
            $"COALESCE(\"IdpRemovedRolesJson\",'') FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employee:D}' ORDER BY \"CreatedAt\" LIMIT 1;")).Split('|');

    /// <summary>A checklist item of the record: IsCompleted|EvidenceRef|Notes.</summary>
    private static Task<string> ChecklistAsync(Guid record, string step) =>
        ReadAsync(Contracts, "SELECT \"IsCompleted\"::text || '|' || COALESCE(\"EvidenceRef\",'') || '|' || COALESCE(\"Notes\",'') " +
                             $"FROM \"SeparationChecklists\" WHERE \"SeparationRecordId\"='{record:D}' AND \"Step\"='{step}';");

    private static Task<string> ClearanceStatusAsync(Guid record) =>
        ReadAsync(Contracts, $"SELECT \"ClearanceStatus\" FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';");

    /// <summary>The clearance's items: Service|ItemType|Status|EvidenceRef, one per line.</summary>
    private static async Task<string[]> ClearanceItemsAsync(Guid record) =>
        (await ReadAsync(Contracts,
            "SELECT COALESCE(string_agg(\"Service\" || '|' || COALESCE(\"ItemType\",'') || '|' || \"Status\" || '|' || COALESCE(\"EvidenceRef\",''), " +
            $"E'\\n' ORDER BY \"Service\"), '') FROM \"SeparationClearanceItems\" WHERE \"SeparationRecordId\"='{record:D}';"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The saga's row: CurrentState|PendingParties|CompletedParties|LastFaultParty|LastFaultReason.</summary>
    private static async Task<string[]> SagaAsync(Guid record) =>
        (await ReadAsync(Contracts,
            "SELECT \"CurrentState\" || '|' || \"PendingParties\" || '|' || \"CompletedParties\" || '|' || COALESCE(\"LastFaultParty\",'') || '|' || " +
            $"COALESCE(\"LastFaultReason\",'') FROM \"SeparationSagaStates\" WHERE \"SeparationRecordId\"='{record:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1;")).Split('|');

    private static Task<string> InterventionAsync(Guid intervention) =>
        ReadAsync(Contracts, "SELECT \"Status\" || '|' || COALESCE(\"FailedParty\",'') || '|' || \"Reason\" " +
                             $"FROM \"ProcessInterventions\" WHERE \"Id\"='{intervention:D}';");

    private static Task<string> EmployeeStatusAsync(Guid employee) =>
        ReadAsync(Core, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}';");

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

    private static bool OnlyDefaultRoles(IEnumerable<string> roles) => roles.All(r => r.StartsWith("default-roles-", StringComparison.Ordinal));

    // ── The separation, by the screens (PLAN-60's path): approved, the decision, the notification, then executed by the checker.

    private static async Task<Guid> ReadyToExecuteAsync(ScreenSession maker, ScreenSession checker, LeaverCopy copy, Sep60Scenario s, ICollection<Guid> created)
    {
        var today = TodayInDamascus();
        var (record, _) = await ApprovedAsync(maker, copy, today, s.Recorder, created, "Termination");
        await IssueDecisionAsync(checker, record);
        await CompleteItemAsync(checker, record, "EmployeeNotified", $"{Ac}-NOTICE-{copy.Label}");
        Assert.True(await checker.RendersAsync(Details(record), "execute"), $"The page of {copy.Label}'s record offers no execution.");
        return record;
    }

    private static async Task<(ScreenPage Page, DateTime ExecutedAt)> ExecuteNowAsync(ScreenSession checker, Guid record)
    {
        var executedAt = DateTime.UtcNow;
        var page = await ExecuteAsync(checker, record);
        var status = await StatusAsync(record);
        Assert.True(status is "Executing" or "AwaitingIntervention" or "Completed", $"After the execution: {status} {page.Alerts}");
        return (page, executedAt);
    }

    /// <summary>The gateway session of the copy: alive while the gateway serves its page; refused once it lands on Keycloak's sign-in form.</summary>
    private static async Task<bool> SessionRefusedAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(AcOps39KeycloakDataProtectionTests.Gateway + EssPage);
        var landed = response.RequestMessage?.RequestUri?.ToString() ?? "";
        var body = await response.Content.ReadAsStringAsync();
        return landed.StartsWith(Sep62Keycloak.BaseUrl, StringComparison.OrdinalIgnoreCase)
               || body.Contains("login-actions/authenticate", StringComparison.Ordinal);
    }

    /// <summary>Keycloak running and every service as its compose files define it, whatever a scenario did.</summary>
    private static async Task<List<string>> RestoreStackAsync()
    {
        var problems = new List<string>();
        try
        {
            if (!await Sep62Stack.RunningAsync(Sep62Keycloak.Service) || !await Sep62Keycloak.ReadyAsync())
                await Sep62Keycloak.StartAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add($"keycloak: {ex.Message}");
        }

        try
        {
            if (await Sep62Stack.EnvironmentAsync("auth-directory-web", "Keycloak__DirectorySync__Enabled") != "true")
            {
                await Sep62Stack.RecreateAsync("auth-directory-web");
                if (await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.AuthDirectoryDirect, 200) != 200)
                    problems.Add("auth-directory-web is not ready after its restore");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add($"auth-directory-web: {ex.Message}");
        }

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

        try
        {
            if (!await Sep62Stack.RunningAsync("hr-health-web"))
            {
                await Sep62Stack.StartServiceAsync("hr-health-web");
                if (await Sep62Stack.AwaitReadyStatusAsync("http://localhost:6230/", 200) != 200)
                    problems.Add("hr-health-web is not ready after its start");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add($"hr-health-web: {ex.Message}");
        }

        return problems;
    }

    /// <summary>
    /// The isolation rule on every path (P-11, P-12): a record of the scenario still waiting in its intervention is cancelled through it
    /// (its compensation runs, and is waited for), then every copy's Keycloak user ends disabled.
    /// </summary>
    private static async Task<List<string>> EndCopiesAsync(IEnumerable<Guid> records, params Guid[] employees)
    {
        var problems = new List<string>();
        try
        {
            foreach (var record in records.Distinct())
            {
                if (await Sep62Api.OpenInterventionAsync("Separation", record, TimeSpan.Zero) is not Guid open)
                    continue;
                var cancelled = await Sep62Api.InterventionAsync(Checker, open, "cancel", $"{Ac}: تنظيف بعد السيناريو — إلغاء التنفيذ عبر التدخل");
                if (cancelled != HttpStatusCode.OK)
                    problems.Add($"intervention {open:D}: cancel answered {(int)cancelled}");
                else if (!await PollAsync(async () => (await SagaAsync(record))[0] == "Cancelled", JourneyWindow))
                    problems.Add($"the saga of {record:D} did not end its compensation");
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

    /// <summary>62d's rule on a failure: a hire intervention the scenario opened is cancelled through the API (the hire saga compensates).</summary>
    private static async Task<List<string>> EndHireInterventionsAsync(DateTime since)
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
                var cancelled = await Sep62Api.InterventionAsync(Checker, Guid.Parse(id), "cancel", $"{Ac}: تنظيف بعد السيناريو — إلغاء التعيين عبر التدخل");
                if (cancelled != HttpStatusCode.OK)
                    problems.Add($"hire intervention {id}: cancel answered {(int)cancelled}");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    // ------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac62a_The_leavers_access_is_cut_off_in_Keycloak_itself_and_every_old_session_is_refused()
    {
        var s = await StartAsync("62a",
            "AC-SEP-62a: the execution disables the leaver's Keycloak user, takes his realm roles, ends his sessions online and offline, and " +
            "only then acknowledges; a password grant, an old refresh token and an old cookie session are refused",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy of a-leaver (Employees/Create → IEmployeeCreated → its Keycloak user provisioned, hr-employee); its password
               set in memory through the admin API (directory-sync).
            2. The copy signs in twice: a password grant (its refresh token kept) and a cookie session through the gateway (code flow).
            3. Its separation (Termination, today) is approved, decided, notified and executed by a-contracts-checker on PLAN-60's path.
            4. Within two minutes: the Keycloak user enabled=false, no realm role but default-roles-*, no session online or offline,
               IdpDisabledAt set and the login inactive, AccountDisabled completed with auth:idp-disabled:1.
            5. A new password grant is refused; the refresh token from before is refused at its first use; the cookie session is refused at
               its first token refresh (the time from the cut-off recorded).
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var account = await AcceptanceLeaverFixture.AccountAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        HttpClient? browser = null;
        List<string> leftovers;
        object checks;
        try
        {
            using var admin = await Sep62Keycloak.AdminAsync();
            var rolesBefore = await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId);
            Assert.Contains("hr-employee", rolesBefore);

            var grant = await Sep62Keycloak.PasswordGrantAsync(account.Username, account.Password);
            Assert.True(grant.Status == HttpStatusCode.OK, $"The copy's password grant before the cut-off: {(int)grant.Status} {grant.Error}");
            (browser, _) = await AcOps39KeycloakDataProtectionTests.BrowserSignInAsync(account.Username, account.Password, copy.Label, EssPage);
            Assert.False(await SessionRefusedAsync(browser), "The copy's cookie session is refused before the cut-off.");
            var sessionsBefore = await Sep62Keycloak.SessionsAsync(admin, account.KeycloakUserId);
            s.Before(new { copy = copy.Label, account = account.ToString(), rolesBefore, sessionsBefore, enabled = true });

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            var (_, executedAt) = await ExecuteNowAsync(checker, record.Value);

            Assert.True(await PollAsync(async () => !await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId), CutOffWindow),
                $"The Keycloak user of {copy.Label} is still enabled {CutOffWindow.TotalSeconds:0}s after the execution.");
            var cutOffAt = DateTime.UtcNow;
            Assert.True(await PollAsync(async () => (await LoginAsync(copy.EmployeeId))[1] == "true", CutOffWindow),
                "IdpDisabledAt is not set after the cut-off.");
            var login = await LoginAsync(copy.EmployeeId);
            var rolesAfter = await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId);
            var sessionsAfter = await Sep62Keycloak.SessionsAsync(admin, account.KeycloakUserId);
            var offlineAfter = await Sep62Keycloak.OfflineGrantsAsync(admin, account.KeycloakUserId);
            Assert.True(OnlyDefaultRoles(rolesAfter), $"Realm roles left: {string.Join(',', rolesAfter)}");
            Assert.Equal(0, sessionsAfter);
            Assert.Equal(0, offlineAfter);
            Assert.Equal(("false", "true", record.Value.ToString("D")), (login[0], login[1], login[2]));
            Assert.True(await PollAsync(async () => (await ChecklistAsync(record.Value, "AccountDisabled")).StartsWith("true|auth:idp-disabled:1", StringComparison.Ordinal),
                CutOffWindow), $"AccountDisabled: {await ChecklistAsync(record.Value, "AccountDisabled")}");

            var refusedGrant = await Sep62Keycloak.PasswordGrantAsync(account.Username, account.Password);
            Assert.NotEqual(HttpStatusCode.OK, refusedGrant.Status);
            var refusedRefresh = await Sep62Keycloak.RefreshAsync(grant.RefreshToken!);
            Assert.NotEqual(HttpStatusCode.OK, refusedRefresh.Status);

            var watch = Stopwatch.StartNew();
            var cookieRefused = await PollAsync(() => SessionRefusedAsync(browser), SessionWindow, TimeSpan.FromSeconds(10));
            Assert.True(cookieRefused, $"The copy's cookie session is still served {SessionWindow.TotalMinutes:0} minutes after the cut-off.");
            var cookieRefusedAfter = (DateTime.UtcNow - cutOffAt).TotalSeconds;

            var end = await PollStatusAsync(record.Value, JourneyWindow, "Completed", "AwaitingIntervention");
            Assert.Equal("Completed", end);
            checks = new
            {
                copy = copy.Label,
                record,
                executedAt,
                cutOffSecondsAfterTheExecution = (cutOffAt - executedAt).TotalSeconds,
                keycloak = new { enabled = false, rolesBefore, rolesAfter, sessionsBefore, sessionsAfter, offlineAfter },
                login = new { isActive = login[0], idpDisabledAt = login[1], idpDisabledBySeparation = login[2], snapshot = login[3] },
                accountDisabled = await ChecklistAsync(record.Value, "AccountDisabled"),
                refusals = new
                {
                    passwordGrant = new { status = (int)refusedGrant.Status, refusedGrant.Error },
                    refreshToken = new { status = (int)refusedRefresh.Status, refusedRefresh.Error },
                    cookieSession = new { refused = true, secondsAfterTheCutOff = cookieRefusedAfter, polledFor = watch.Elapsed.TotalSeconds }
                },
                recordStatus = end,
                clearance = await ClearanceStatusAsync(record.Value)
            };
        }
        finally
        {
            browser?.Dispose();
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac62b_With_Keycloak_down_the_Auth_party_faults_into_an_intervention_and_completes_once_resumed()
    {
        var s = await StartAsync("62b",
            "AC-SEP-62b: Keycloak stopped right before the execution → the Auth.Directory party faults with its cause, the record waits in " +
            "AwaitingIntervention, no ISeparationCompleted; Keycloak back, the intervention resumed → the party completes, the record Completed",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy with its account. Its separation approved, decided and notified (Keycloak up; the services' tokens cached).
            2. The acceptance stack's Keycloak stopped (its compose project's container); a-contracts-checker executes.
            3. → the Auth.Directory party faults after its retries (Keycloak did not answer), the record AwaitingIntervention, the intervention
               opened by the saga naming the party and the cause; no ISeparationCompleted: HR.Core's status of the copy unchanged (Active).
            4. Keycloak started and ready; a-contracts-checker resumes the intervention (POST api/process-interventions/{id}/resume) → the
               party completes (auth:idp-disabled:1), the record Completed, the Keycloak user disabled.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var account = await AcceptanceLeaverFixture.AccountAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            Guid ready;
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
            using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            {
                ready = await ReadyToExecuteAsync(maker, checker, copy, s, created);
                record = ready;
                s.Before(new { copy = copy.Label, record, keycloak = "running" });
                var stoppedIn = await Sep62Keycloak.StopAsync();
                var (page, executedAt) = await ExecuteNowAsync(checker, ready);
                var waiting = await PollStatusAsync(ready, JourneyWindow, "AwaitingIntervention", "Completed");
                Assert.True(waiting == "AwaitingIntervention", $"With Keycloak down the record is {waiting} ({page.Alerts}).");
                var intervention = await Sep62Api.OpenInterventionAsync("Separation", ready, TimeSpan.FromSeconds(30));
                Assert.True(intervention is not null, "No open intervention for the separation.");
                var opened = await InterventionAsync(intervention!.Value);
                var saga = await SagaAsync(ready);
                Assert.Equal("Auth.Directory", opened.Split('|')[1]);
                Assert.Contains(AuthPrefix, opened, StringComparison.Ordinal);
                Assert.DoesNotContain("Auth.Directory", saga[2].Split(','));
                Assert.Equal("0", await EmployeeStatusAsync(copy.EmployeeId));

                var startedIn = await Sep62Keycloak.StartAsync();
                var resumed = await Sep62Api.InterventionAsync(Checker, intervention.Value, "resume");
                Assert.Equal(HttpStatusCode.OK, resumed);
                var end = await PollStatusAsync(ready, JourneyWindow, "Completed");
                Assert.Equal("Completed", end);
                using var admin = await Sep62Keycloak.AdminAsync();
                Assert.False(await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId));
                Assert.True(await PollAsync(async () => (await ChecklistAsync(ready, "AccountDisabled")).StartsWith("true|auth:idp-disabled:1", StringComparison.Ordinal),
                    CutOffWindow), $"AccountDisabled after the resume: {await ChecklistAsync(ready, "AccountDisabled")}");
                checks = new
                {
                    copy = copy.Label,
                    record,
                    executedAt,
                    keycloak = new { stoppedSeconds = stoppedIn.TotalSeconds, startedAndReadySeconds = startedIn.TotalSeconds },
                    whileDown = new { recordStatus = waiting, intervention = opened, saga, employeeStatus = "Active (0)" },
                    afterResume = new
                    {
                        resume = (int)resumed,
                        recordStatus = end,
                        accountDisabled = await ChecklistAsync(ready, "AccountDisabled"),
                        intervention = await InterventionAsync(intervention.Value),
                        keycloakEnabled = false
                    }
                };
            }
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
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
    public async Task Ac62c_The_sync_off_while_required_makes_readiness_red_and_faults_the_party()
    {
        var s = await StartAsync("62c",
            "AC-SEP-62c: auth-directory-web recreated with Keycloak__DirectorySync__Enabled=false (Required=true from the prod-like file) → " +
            "/health/ready not ready with the sync's reason, the Auth.Directory party faults naming the disabled sync; restored, resumed → Completed",
            Checker, Maker, CoreStep, Management);
        s.Steps("""
            1. Fixture: a copy with its account; its separation approved, decided and notified.
            2. auth-directory-web recreated with the overlay docker-compose.acceptance-sep062-sync-off.yml → /health/ready 503, and the
               service logs the readiness check's reason (the sync required but disabled).
            3. a-contracts-checker executes → the Auth.Directory party faults at once (not transient) naming the disabled sync; the record
               AwaitingIntervention.
            4. auth-directory-web recreated as the compose files define it, ready; the intervention resumed → the record Completed.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var account = await AcceptanceLeaverFixture.AccountAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            var ready = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            record = ready;
            s.Before(new { copy = copy.Label, record, readiness = await Sep62Stack.ReadyStatusAsync(Sep62Stack.AuthDirectoryDirect) });

            var since = DateTime.UtcNow.AddSeconds(-5);
            await Sep62Stack.RecreateAsync("auth-directory-web", Sep62Stack.SyncOffOverlay);
            var readiness = await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.AuthDirectoryDirect, 503);
            Assert.Equal(503, readiness);
            var reasonLogged = false;
            Assert.True(await PollAsync(async () => reasonLogged = (await Sep62Stack.LogsAsync("auth-directory-web", since))
                    .Contains("directory sync required (Keycloak:DirectorySync:Required) but disabled", StringComparison.Ordinal),
                TimeSpan.FromSeconds(30)), "auth-directory-web does not log the readiness check's reason.");

            var (page, executedAt) = await ExecuteNowAsync(checker, ready);
            var waiting = await PollStatusAsync(ready, JourneyWindow, "AwaitingIntervention", "Completed");
            Assert.True(waiting == "AwaitingIntervention", $"With the sync off the record is {waiting} ({page.Alerts}).");
            var intervention = await Sep62Api.OpenInterventionAsync("Separation", ready, TimeSpan.FromSeconds(30));
            Assert.True(intervention is not null, "No open intervention for the separation.");
            var opened = await InterventionAsync(intervention!.Value);
            Assert.Equal("Auth.Directory", opened.Split('|')[1]);
            Assert.Contains("المزامنة مع Keycloak معطّلة", opened, StringComparison.Ordinal);

            await Sep62Stack.RecreateAsync("auth-directory-web");
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.AuthDirectoryDirect, 200));
            var resumed = await Sep62Api.InterventionAsync(Checker, intervention.Value, "resume");
            Assert.Equal(HttpStatusCode.OK, resumed);
            var end = await PollStatusAsync(ready, JourneyWindow, "Completed");
            Assert.Equal("Completed", end);
            using var admin = await Sep62Keycloak.AdminAsync();
            Assert.False(await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId));
            Assert.True(await PollAsync(async () => (await ChecklistAsync(ready, "AccountDisabled")).StartsWith("true|auth:idp-disabled:1", StringComparison.Ordinal),
                CutOffWindow), $"AccountDisabled after the resume: {await ChecklistAsync(ready, "AccountDisabled")}");
            checks = new
            {
                copy = copy.Label,
                record,
                executedAt,
                syncOff = new { readiness, reasonLogged, intervention = opened, recordStatus = waiting },
                restored = new { readiness = 200, resume = (int)resumed, recordStatus = end, accountDisabled = await ChecklistAsync(ready, "AccountDisabled") }
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    /// <summary>The hired employee's login: Id|Username|KeycloakUserId|IdpProvisioningStatus|IdpProvisioningError.</summary>
    private static async Task<string[]> HiredLoginAsync(string employee) =>
        (await ReadAsync(Sep62Db.Auth,
            "SELECT \"Id\" || '|' || \"Username\" || '|' || COALESCE(\"KeycloakUserId\",'') || '|' || COALESCE(\"IdpProvisioningStatus\",'') || '|' || " +
            $"COALESCE(\"IdpProvisioningError\",'') FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employee}' LIMIT 1;")).Split('|');

    private static Task<string> TransactionStateAsync(string transaction) =>
        ReadAsync(Contracts, $"SELECT \"State\" FROM \"ServiceTransactions\" WHERE \"Id\"='{transaction}';");

    private static Task<string> HireEvidenceAsync(string login) =>
        ReadAsync(Sep62Db.Auth, $"SELECT COALESCE(string_agg(\"Details\", ' ; '), '') FROM \"AuthAuditLogs\" WHERE \"EntityId\"='{login}' AND \"Action\"='HirePartyAcknowledged';");

    [SkippableFact]
    public async Task Ac62d_A_hire_gets_a_linked_Keycloak_user_with_hr_employee_only_and_a_failed_provisioning_is_retried_for_real()
    {
        var s = await StartAsync("62d",
            "AC-SEP-62d: a hire through the hire saga → its Keycloak user linked, hr-employee only, its three attributes, the hire party " +
            "auth:kc:<id>; negative: Keycloak stopped at the hire → Failed in «فشل التزويد», the hire saga in its intervention; Keycloak back, " +
            "RetryProvision → Succeeded, the intervention resumed → the hire completes",
            DirectoryMaker, Checker, "central-a");
        s.Steps("""
            1. A hire as AC-HCM-29 hires (requisition, offer approved and accepted, Hire, contract activated, decision, Step4Complete) → the hire
               saga. Auth.Directory provisions the hired employee's Keycloak user (create or link, hr-employee, read back): linked by
               KeycloakUserId, realm roles default-roles-* and hr-employee only, employee_id, tenant_id and scope_org_unit_id carried;
               the hire party acknowledges auth:kc:<id> (kept in the audit log); the transaction Archived.
            2. Negative: Keycloak stopped right before the Hire (after the steps before it) → the provisioning fails after its retries and is
               saved Failed with its cause; «فشل التزويد» lists it for a-directory-maker. Keycloak started; the rest of the hire → the hire
               saga's Auth.Directory party faults (Failed) → its intervention.
            3. a-directory-maker retries (AuthUsers/RetryProvision) → Succeeded and linked; a-contracts-checker resumes the hire intervention →
               the hire completes (Archived), the party auth:kc:<id>.
            """);
        List<string> restored;
        object checks;
        var startedAt = DateTime.UtcNow.AddSeconds(-5);
        try
        {
            // Positive.
            var (employee, transaction) = await AcHcm29HireContractTests.HireThroughTheSagaAsync("62d-hire");
            var login = await HiredLoginAsync(employee);
            Assert.Equal("Succeeded", login[3]);
            Assert.False(string.IsNullOrEmpty(login[2]), "The hired employee's login is not linked to a Keycloak user.");
            using var admin = await Sep62Keycloak.AdminAsync();
            var roles = await Sep62Keycloak.RealmRolesAsync(admin, login[2]);
            Assert.Equal(["hr-employee"], roles.Where(r => !r.StartsWith("default-roles-", StringComparison.Ordinal)));
            var attributes = new
            {
                employeeId = await Sep62Keycloak.AttributeAsync(admin, login[2], "employee_id"),
                tenantId = await Sep62Keycloak.AttributeAsync(admin, login[2], "tenant_id"),
                scope = await Sep62Keycloak.AttributeAsync(admin, login[2], "scope_org_unit_id")
            };
            Assert.Equal(employee, attributes.employeeId);
            Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), attributes.tenantId);
            Assert.False(string.IsNullOrEmpty(attributes.scope));
            Assert.True(await PollAsync(async () => await TransactionStateAsync(transaction) == "Archived", JourneyWindow),
                $"The hire transaction is {await TransactionStateAsync(transaction)}.");
            var evidence = await HireEvidenceAsync(login[0]);
            Assert.Contains($"auth:kc:{login[2]}", evidence, StringComparison.Ordinal);
            s.Before(new { positive = new { employee, transaction, login = login.Take(4) } });

            // Negative: Keycloak stopped at the hire.
            TimeSpan stoppedIn = default, startedIn = default;
            string[] failed = [];
            var (failedEmployee, failedTransaction) = await AcHcm29HireContractTests.HireThroughTheSagaAsync("62d-down",
                beforeHire: async () => stoppedIn = await Sep62Keycloak.StopAsync(),
                afterHire: async employeeId =>
                {
                    Assert.True(await PollAsync(async () => (failed = await HiredLoginAsync(employeeId)).Length >= 4 && failed[3] == "Failed",
                        TimeSpan.FromMinutes(3)), $"The provisioning with Keycloak down is {string.Join('|', failed.Skip(3))}.");
                    startedIn = await Sep62Keycloak.StartAsync();
                });
            Assert.Contains("لم يُجب Keycloak", failed[4], StringComparison.Ordinal);
            using (var directory = await ScreenSession.OpenAsync(DirectoryMaker, s.Recorder))
            {
                var list = await directory.GetAsync("62d-failed-list", "ui/auth-directory/AuthUsers");
                Assert.True(list.Says("فشل التزويد") && list.Says(failed[1]), "«فشل التزويد» does not list the failed provisioning.");
            }

            var intervention = await Sep62Api.OpenInterventionAsync("Hire", Guid.Parse(failedTransaction), JourneyWindow);
            Assert.True(intervention is not null, "The hire saga is not waiting in an intervention.");
            var opened = await InterventionAsync(intervention!.Value);
            Assert.Equal("Auth.Directory", opened.Split('|')[1]);

            ScreenPage retried;
            using (var directory = await ScreenSession.OpenAsync(DirectoryMaker, s.Recorder))
                retried = await directory.PostAsync("62d-retry", $"ui/auth-directory/AuthUsers/Details/{failed[0]}", $"ui/auth-directory/AuthUsers/RetryProvision/{failed[0]}");
            var afterRetry = await HiredLoginAsync(failedEmployee);
            Assert.True(afterRetry[3] == "Succeeded" && afterRetry[2].Length > 0, $"RetryProvision: {afterRetry[3]} {retried.Alerts}");
            var resumed = await Sep62Api.InterventionAsync(Checker, intervention.Value, "resume");
            Assert.Equal(HttpStatusCode.OK, resumed);
            Assert.True(await PollAsync(async () => await TransactionStateAsync(failedTransaction) == "Archived", JourneyWindow),
                $"The resumed hire is {await TransactionStateAsync(failedTransaction)}.");
            Assert.Contains($"auth:kc:{afterRetry[2]}", await HireEvidenceAsync(afterRetry[0]), StringComparison.Ordinal);

            checks = new
            {
                positive = new { employee, transaction, keycloakUserId = login[2], roles, attributes, hireParty = evidence, transactionState = "Archived" },
                negative = new
                {
                    employee = failedEmployee,
                    transaction = failedTransaction,
                    keycloak = new { stoppedSeconds = stoppedIn.TotalSeconds, startedAndReadySeconds = startedIn.TotalSeconds },
                    failed = new { status = failed[3], error = failed[4] },
                    intervention = opened,
                    retry = new { status = afterRetry[3], keycloakUserId = afterRetry[2], alerts = retried.Alerts },
                    resume = (int)resumed,
                    transactionState = "Archived",
                    hireParty = await HireEvidenceAsync(afterRetry[0])
                }
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            restored.AddRange(await EndHireInterventionsAsync(startedAt));
        }

        Assert.Empty(restored);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    private static async Task<long> OutboxSequenceAsync() =>
        await CountAsync(Contracts, "SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM \"OutboxMessage_SequenceNumber_seq\";");

    /// <summary>The isolation rule: the copy's custody returned and its device received, by their owners' paths, if the scenario left them.</summary>
    private static async Task<List<string>> ReturnLeftoversAsync(EvidenceRecorder recorder, LeaverCustody? custody, Guid? device)
    {
        var problems = new List<string>();
        try
        {
            if (custody is not null && await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId) == CustodyJourney.Active)
            {
                using var maker = await ScreenSession.OpenAsync(LogisticsMaker, recorder);
                await maker.PostAsync("cleanup-return", CustodyJourney.AssetPage(custody.AssetId), "ui/admin-logistics/Assets/ReturnAssignment",
                    new Dictionary<string, string>
                    {
                        ["assignmentId"] = custody.AssignmentId.ToString("D"),
                        ["assetId"] = custody.AssetId.ToString("D"),
                        ["evidenceRef"] = $"{Ac}-CLEANUP"
                    });
                if (await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId) == CustodyJourney.Active)
                    problems.Add($"assignment {custody.AssignmentId:D} is still active");
            }

            if (device is Guid d && !string.IsNullOrEmpty(await ReadAsync(Sep62Db.It, $"SELECT COALESCE(\"AssignedTo\"::text,'') FROM \"UserDevices\" WHERE \"Id\"='{d:D}';")))
            {
                // AssetTag|SerialNumber|DeviceType|Status|PendingSeparationRecordId
                var row = (await ReadAsync(Sep62Db.It,
                    "SELECT \"AssetTag\" || '|' || COALESCE(\"SerialNumber\",'') || '|' || \"DeviceType\"::text || '|' || \"Status\"::text || '|' || " +
                    $"COALESCE(\"PendingSeparationRecordId\"::text,'') FROM \"UserDevices\" WHERE \"Id\"='{d:D}';")).Split('|');
                using var it = await ScreenSession.OpenAsync(It, recorder);
                if (row.Length == 5 && row[4].Length > 0)
                    await it.PostAsync("cleanup-device", $"ui/it-infra/UserDevices/Details/{d:D}", $"ui/it-infra/UserDevices/ReturnFromLeaver/{d:D}",
                        new Dictionary<string, string> { ["returnEvidenceRef"] = $"{Ac}-CLEANUP" });
                else if (row.Length == 5)
                    // No separation marked it (the scenario stopped before its execution): IT unassigns it on its own edit screen.
                    await it.PostAsync("cleanup-device-edit", $"ui/it-infra/UserDevices/Edit/{d:D}", $"ui/it-infra/UserDevices/Edit/{d:D}",
                        new Dictionary<string, string>
                        {
                            ["Id"] = d.ToString("D"),
                            ["AssetTag"] = row[0],
                            ["SerialNumber"] = row[1],
                            ["DeviceType"] = row[2],
                            ["Status"] = row[3],
                            ["AssignedTo"] = ""
                        });
                if (!string.IsNullOrEmpty(await ReadAsync(Sep62Db.It, $"SELECT COALESCE(\"AssignedTo\"::text,'') FROM \"UserDevices\" WHERE \"Id\"='{d:D}';")))
                    problems.Add($"device {d:D} is still assigned");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    [SkippableFact]
    public async Task Ac62e_The_clearance_is_reported_and_closed_by_its_owners_with_evidence_while_the_separation_completes()
    {
        var s = await StartAsync("62e",
            "AC-SEP-62e: no consumer returns custody or detaches a device; the record completes with its clearance Open (two items); HR has no " +
            "action on them; a privileged return without evidence is refused; the owners close them with evidence → Closed",
            Checker, Maker, CoreStep, Management, LogisticsMaker, It);
        s.Steps("""
            1. Fixture: a copy with a privileged asset in its custody (Assets/CreateLegacy, handed over, approved through both steps) and a
               device (UserDevices/Create, a-it).
            2. Its separation executed → the record Completed on its date (D-SEP-5); the clearance Open with two items (the asset, the
               device); the asset still InUse with its assignment open; the device still assigned; AssetsReturned and ItAccessRevoked open
               («بنود مفتوحة: 1»).
            3. a-contracts-checker: the record's page shows «براءة الذمة» with no action on it; a POST to a guessed close path is refused.
            4. a-logistics-maker's return without evidence → refused («دليل»), the item still open; with evidence → the item Closed.
            5. a-it's ReturnFromLeaver with its reference → the device detached, its item Closed.
            6. → the clearance Closed; AssetsReturned and ItAccessRevoked completed; HR.Contracts' outbox wrote the status change.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var custody = await AcceptanceLeaverFixture.CustodyAsync(copy, s.Recorder);
        var device = await AcceptanceLeaverFixture.DeviceAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        List<string> returned;
        object checks;
        try
        {
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            s.Before(new { copy = copy.Label, record, custody, device, assignment = CustodyJourney.Active });
            await ExecuteNowAsync(checker, record.Value);
            var end = await PollStatusAsync(record.Value, JourneyWindow, "Completed", "AwaitingIntervention");
            Assert.Equal("Completed", end);
            Assert.True(await PollAsync(async () => (await ClearanceItemsAsync(record.Value)).Length == 2 && await ClearanceStatusAsync(record.Value) == "Open",
                TimeSpan.FromSeconds(60)), $"Clearance: {await ClearanceStatusAsync(record.Value)} {string.Join(" / ", await ClearanceItemsAsync(record.Value))}");
            var itemsOpen = await ClearanceItemsAsync(record.Value);
            Assert.All(itemsOpen, i => Assert.Contains("|Open|", i, StringComparison.Ordinal));
            Assert.Equal(CustodyJourney.AssetInUse, await CustodyJourney.AssetStatusAsync(custody.AssetId));
            Assert.Equal(CustodyJourney.Active, await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId));
            Assert.Equal(copy.EmployeeId.ToString("D"), await ReadAsync(Sep62Db.It, $"SELECT COALESCE(\"AssignedTo\"::text,'') FROM \"UserDevices\" WHERE \"Id\"='{device:D}';"));
            // The party's own evidence (it replaces the finalize's saga:{Party} if the finalize was consumed first).
            Assert.True(await PollAsync(async () => (await ChecklistAsync(record.Value, "AssetsReturned")).StartsWith("false|admin-logistics:open=1", StringComparison.Ordinal)
                                                    && (await ChecklistAsync(record.Value, "ItAccessRevoked")).StartsWith("false|it-infra:", StringComparison.Ordinal),
                TimeSpan.FromSeconds(60)), $"AssetsReturned: {await ChecklistAsync(record.Value, "AssetsReturned")}; ItAccessRevoked: {await ChecklistAsync(record.Value, "ItAccessRevoked")}");
            var assetsItem = await ChecklistAsync(record.Value, "AssetsReturned");
            var itItem = await ChecklistAsync(record.Value, "ItAccessRevoked");

            // HR reads the clearance and has no action on it.
            var page = await checker.GetAsync("62e-record", Details(record.Value));
            var table = Regex.Match(page.Html, "id=\"separation-clearance\".*?</table>", RegexOptions.Singleline).Value;
            Assert.False(string.IsNullOrEmpty(table), "The record's page shows no «براءة الذمة».");
            Assert.DoesNotContain("<form", table, StringComparison.OrdinalIgnoreCase);
            var guessed = await checker.PostAsync("62e-guessed-close", Details(record.Value), ActionPath("CloseClearanceItem", record.Value));
            Assert.True((int)guessed.Status is 400 or 403 or 404 or 405, $"A guessed close path answered {(int)guessed.Status}.");
            Assert.Equal("Open", await ClearanceStatusAsync(record.Value));

            // The owners close their items, with evidence.
            using var logistics = await ScreenSession.OpenAsync(LogisticsMaker, s.Recorder);
            var refused = await logistics.PostAsync("62e-return-no-evidence", CustodyJourney.AssetPage(custody.AssetId), "ui/admin-logistics/Assets/ReturnAssignment",
                new Dictionary<string, string> { ["assignmentId"] = custody.AssignmentId.ToString("D"), ["assetId"] = custody.AssetId.ToString("D") });
            Assert.Equal(CustodyJourney.Active, await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId));
            await logistics.PostAsync("62e-return", CustodyJourney.AssetPage(custody.AssetId), "ui/admin-logistics/Assets/ReturnAssignment",
                new Dictionary<string, string>
                {
                    ["assignmentId"] = custody.AssignmentId.ToString("D"),
                    ["assetId"] = custody.AssetId.ToString("D"),
                    ["evidenceRef"] = $"{Ac}-RETURN-{copy.Label}"
                });
            Assert.True(await PollAsync(async () => (await ClearanceItemsAsync(record.Value)).Any(i => i.StartsWith("Admin.Logistics|Asset|Closed|", StringComparison.Ordinal)),
                TimeSpan.FromSeconds(60)), $"The asset's item: {string.Join(" / ", await ClearanceItemsAsync(record.Value))}");

            var sequenceBefore = await OutboxSequenceAsync();
            using (var it = await ScreenSession.OpenAsync(It, s.Recorder))
                await it.PostAsync("62e-device", $"ui/it-infra/UserDevices/Details/{device:D}", $"ui/it-infra/UserDevices/ReturnFromLeaver/{device:D}",
                    new Dictionary<string, string> { ["returnEvidenceRef"] = $"{Ac}-DEVICE-{copy.Label}" });
            Assert.True(await PollAsync(async () => await ClearanceStatusAsync(record.Value) == "Closed", TimeSpan.FromSeconds(60)),
                $"Clearance: {await ClearanceStatusAsync(record.Value)} {string.Join(" / ", await ClearanceItemsAsync(record.Value))}");
            Assert.True(await PollAsync(async () => (await ChecklistAsync(record.Value, "AssetsReturned")).StartsWith("true|", StringComparison.Ordinal)
                                                    && (await ChecklistAsync(record.Value, "ItAccessRevoked")).StartsWith("true|", StringComparison.Ordinal),
                TimeSpan.FromSeconds(60)), "AssetsReturned and ItAccessRevoked are not completed after the clearance closed.");
            var sequenceAfter = await OutboxSequenceAsync();
            Assert.True(sequenceAfter > sequenceBefore, "HR.Contracts' outbox wrote no message for the clearance's change.");

            checks = new
            {
                copy = copy.Label,
                record,
                recordStatus = end,
                afterTheExecution = new
                {
                    clearance = "Open",
                    items = itemsOpen,
                    asset = "InUse",
                    assignment = "Active",
                    device = "assigned",
                    assetsReturned = assetsItem,
                    itAccessRevoked = itItem
                },
                hr = new { clearanceTableHasNoForm = true, guessedClose = (int)guessed.Status },
                returnWithoutEvidence = refused.Alerts,
                afterTheOwners = new
                {
                    clearance = "Closed",
                    items = await ClearanceItemsAsync(record.Value),
                    assetsReturned = await ChecklistAsync(record.Value, "AssetsReturned"),
                    itAccessRevoked = await ChecklistAsync(record.Value, "ItAccessRevoked"),
                    outbox = new { before = sequenceBefore, after = sequenceAfter }
                }
            };
        }
        finally
        {
            returned = await ReturnLeftoversAsync(s.Recorder, custody, device);
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
        }

        Assert.Empty(returned);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac62f_The_leavers_insurance_is_cancelled_with_the_separations_marker()
    {
        var s = await StartAsync("62f",
            "AC-SEP-62f: HR.Health is a mandatory party: the copy's active insurance card cancelled with the marker separation-saga:{id:N}, " +
            "InsuranceClosed completed with the party's evidence",
            Checker, Maker, CoreStep, Management, Health);
        s.Steps("""
            1. Fixture: a copy with an active insurance card (InsuranceCards/Create, then Activate, a-health).
            2. Its separation executed → the record Completed; the card cancelled (IsCancelled, status Revoked) with the reason
               separation-saga:<record:N>; InsuranceClosed completed with health:insurance-cancelled:1.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var card = await AcceptanceLeaverFixture.InsuranceAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        object checks;
        try
        {
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
            s.Before(new { copy = copy.Label, record, card, status = "Active" });
            await ExecuteNowAsync(checker, record.Value);
            var end = await PollStatusAsync(record.Value, JourneyWindow, "Completed", "AwaitingIntervention");
            Assert.Equal("Completed", end);
            var cardRow = await ReadAsync(Sep62Db.Health,
                $"SELECT \"IsCancelled\"::text || '|' || \"Status\"::text || '|' || COALESCE(\"CancellationReason\",'') FROM \"InsuranceCards\" WHERE \"Id\"='{card:D}';");
            Assert.Equal($"true|{RevokedCard}|separation-saga:{record.Value:N}", cardRow);
            Assert.True(await PollAsync(async () => (await ChecklistAsync(record.Value, "InsuranceClosed")).StartsWith("true|health:insurance-cancelled:1", StringComparison.Ordinal),
                TimeSpan.FromSeconds(60)), $"InsuranceClosed: {await ChecklistAsync(record.Value, "InsuranceClosed")}");
            var item = await ChecklistAsync(record.Value, "InsuranceClosed");
            checks = new { copy = copy.Label, record, recordStatus = end, card = cardRow, insuranceClosed = item, saga = await SagaAsync(record.Value) };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task Ac62g_A_cancelled_execution_gives_back_only_what_its_separation_took()
    {
        var s = await StartAsync("62g",
            "AC-SEP-62g: the saga times out into its intervention (HR.Health held back, a one-minute timeout); both executions cancelled " +
            "through it → the first copy's account enabled again with its roles exactly and its attributes; the second («a-leaver-sec», " +
            "disabled for security beforehand) stays disabled",
            Checker, Maker, CoreStep, Management, DirectoryChecker);
        s.Steps("""
            1. Fixture: two copies with their accounts. The second («a-leaver-sec») is disabled for security on AuthUsers/Edit by
               a-directory-checker (hr-admin): its Keycloak user disabled by the directory's own screen.
            2. hr-contracts-web recreated with docker-compose.acceptance-sep062-timeout.yml (Sagas__Separation__PartyTimeoutMinutes=1);
               hr-health-web stopped.
            3. Both separations approved, decided, notified and executed. The Auth.Directory party completes for both (the first cut off; the
               second already disabled, not taken); HR.Health does not answer → the saga times out into its intervention.
            4. Both cancelled through their interventions (POST api/process-interventions/{id}/cancel, with a reason) → the saga compensates:
               the first account enabled again, its realm roles exactly the snapshot's, its attributes kept (a new token carries
               employee_id); the second stays disabled.
            5. PLAN-63: the cancel is the record's (through Compensating to Cancelled, with its transaction); hr-health-web started → its held
               command executes and is answered with its compensation (the saga stays Cancelled, InsuranceClosed completes nothing);
               hr-contracts-web recreated as its files define it.
            6. At the end, as in every scenario, each copy's Keycloak user is left disabled (the isolation rule of P-11).
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var first = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var firstAccount = await AcceptanceLeaverFixture.AccountAsync(first, s.Recorder);
        var second = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var secondAccount = await AcceptanceLeaverFixture.AccountAsync(second, s.Recorder);
        var created = new List<Guid>();
        Guid? firstRecord = null, secondRecord = null;
        List<string> leftovers;
        List<string> restored;
        object checks;
        try
        {
            using var admin = await Sep62Keycloak.AdminAsync();
            var firstRoles = await Sep62Keycloak.RealmRolesAsync(admin, firstAccount.KeycloakUserId);
            var secondRoles = await Sep62Keycloak.RealmRolesAsync(admin, secondAccount.KeycloakUserId);

            // «a-leaver-sec»: disabled for security on the directory's screen, before its separation.
            using (var directory = await ScreenSession.OpenAsync(DirectoryChecker, s.Recorder))
            {
                var edit = $"ui/auth-directory/AuthUsers/Edit/{secondAccount.LoginId:D}";
                var disabled = await directory.PostAsync("62g-disable-for-security", edit, edit, new Dictionary<string, string> { ["isActive"] = "false" });
                Assert.True((int)disabled.Status < 400, $"AuthUsers/Edit: {(int)disabled.Status} {disabled.Alerts}");
            }

            Assert.True(await PollAsync(async () => !await Sep62Keycloak.EnabledAsync(admin, secondAccount.KeycloakUserId), TimeSpan.FromSeconds(30)),
                "The second copy's Keycloak user is not disabled by the directory's screen.");
            s.Before(new { first = first.Label, second = second.Label, firstRoles, secondRoles, secondDisabledForSecurity = true });

            await Sep62Stack.RecreateAsync("hr-contracts-web", Sep62Stack.TimeoutOverlay);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(Sep62Stack.HrContractsDirect, 200));
            await Sep62Stack.StopServiceAsync("hr-health-web");

            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
            firstRecord = await ReadyToExecuteAsync(maker, checker, first, s, created);
            secondRecord = await ReadyToExecuteAsync(maker, checker, second, s, created);
            await ExecuteNowAsync(checker, firstRecord.Value);
            await ExecuteNowAsync(checker, secondRecord.Value);

            var interventions = new Dictionary<Guid, Guid>();
            foreach (var record in new[] { firstRecord.Value, secondRecord.Value })
            {
                var waiting = await PollStatusAsync(record, JourneyWindow, "AwaitingIntervention", "Completed");
                Assert.True(waiting == "AwaitingIntervention", $"The saga of {record:D} is {waiting}, not waiting for HR.Health.");
                var intervention = await Sep62Api.OpenInterventionAsync("Separation", record, TimeSpan.FromSeconds(60));
                Assert.True(intervention is not null, $"No intervention for {record:D}.");
                Assert.Contains("Auth.Directory", (await SagaAsync(record))[2].Split(','));
                interventions[record] = intervention!.Value;
            }

            Assert.False(await Sep62Keycloak.EnabledAsync(admin, firstAccount.KeycloakUserId));
            var firstLoginCut = await LoginAsync(first.EmployeeId);
            var secondLoginCut = await LoginAsync(second.EmployeeId);
            Assert.Equal(firstRecord.Value.ToString("D"), firstLoginCut[2]);
            Assert.Equal("", secondLoginCut[2]);

            foreach (var (record, intervention) in interventions)
                Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention, "cancel", $"{Ac}: إلغاء التنفيذ عبر التدخل لاختبار التعويض"));

            // The compensation enables the user, gives the snapshot's roles back, reads both back, and only then restores the local login:
            // the login's restoration is the end of the give-back (PR #65's second run read the roles between the enable and the roles).
            Assert.True(await PollAsync(async () => (await LoginAsync(first.EmployeeId)) is ["true", "false", "", ..], JourneyWindow),
                $"The first copy's login is not restored after the compensation: {string.Join('|', await LoginAsync(first.EmployeeId))}");
            Assert.True(await Sep62Keycloak.EnabledAsync(admin, firstAccount.KeycloakUserId), "The first copy's account is not enabled again after the compensation.");
            var firstRolesBack = await Sep62Keycloak.RealmRolesAsync(admin, firstAccount.KeycloakUserId);
            Assert.Equal(firstRoles, firstRolesBack);
            var token = await Sep62Keycloak.PasswordGrantAsync(firstAccount.Username, firstAccount.Password);
            Assert.True(token.Status == HttpStatusCode.OK, $"The restored account's sign-in: {(int)token.Status} {token.Error}");
            var claims = Sep62Keycloak.Claims(token.AccessToken!);
            Assert.Equal(first.EmployeeId.ToString("D"), claims.GetProperty("employee_id").GetString());
            Assert.False(await Sep62Keycloak.EnabledAsync(admin, secondAccount.KeycloakUserId));
            Assert.Equal(secondRoles, await Sep62Keycloak.RealmRolesAsync(admin, secondAccount.KeycloakUserId));
            var firstLogin = await LoginAsync(first.EmployeeId);
            var secondLogin = await LoginAsync(second.EmployeeId);
            Assert.Equal(("true", "false", ""), (firstLogin[0], firstLogin[1], firstLogin[2]));
            Assert.Equal("false", secondLogin[0]);

            // PLAN-63 (P-12): the premise flipped — the record's own end follows its compensation (Cancelled, its transaction too).
            foreach (var record in new[] { firstRecord.Value, secondRecord.Value })
            {
                Assert.Equal("Cancelled", await PollStatusAsync(record, JourneyWindow, "Cancelled"));
                Assert.Equal("Cancelled", await ReadAsync(Contracts, $"SELECT \"State\" FROM \"ServiceTransactions\" WHERE \"SeparationRecordId\"='{record:D}';"));
            }

            // HR.Health back: its held command executes after the end and is answered with its compensation (AC-SEP-62g's finding,
            // PLAN-63 P-5): one execution and one compensation received per record, the saga still Cancelled, no item completed.
            var heldBefore = new { first = await SagaAsync(firstRecord.Value), second = await SagaAsync(secondRecord.Value) };
            var receiptsBefore = await CountAsync(Sep62Db.Health, "SELECT count(*) FROM \"IntegrationMessageReceipts\";");
            await Sep62Stack.StartServiceAsync("hr-health-web");
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync("http://localhost:6230/", 200));
            Assert.True(await PollAsync(async () => await CountAsync(Sep62Db.Health, "SELECT count(*) FROM \"IntegrationMessageReceipts\";") >= receiptsBefore + 4,
                JourneyWindow), "HR.Health did not receive its held executions and their compensations.");
            foreach (var record in new[] { firstRecord.Value, secondRecord.Value })
            {
                Assert.Equal("Cancelled", (await SagaAsync(record))[0]);
                Assert.Equal("Cancelled", await StatusAsync(record));
                Assert.StartsWith("false|", await ChecklistAsync(record, "InsuranceClosed"), StringComparison.Ordinal);
            }

            var heldAfter = new
            {
                first = await SagaAsync(firstRecord.Value),
                second = await SagaAsync(secondRecord.Value),
                firstRecordStatus = await StatusAsync(firstRecord.Value),
                firstInsuranceClosed = await ChecklistAsync(firstRecord.Value, "InsuranceClosed"),
                healthReceipts = await CountAsync(Sep62Db.Health, "SELECT count(*) FROM \"IntegrationMessageReceipts\";"),
                healthReceiptsBefore = receiptsBefore
            };
            checks = new
            {
                first = new { copy = first.Label, record = firstRecord, rolesBefore = firstRoles, rolesAfter = firstRolesBack, cut = firstLoginCut, restored = firstLogin, employeeIdClaim = true },
                second = new { copy = second.Label, record = secondRecord, roles = secondRoles, cut = secondLoginCut, after = secondLogin, stillDisabled = true },
                interventions = interventions.ToDictionary(kv => kv.Key.ToString("D"), kv => kv.Value),
                healthHeldCommand = new { before = heldBefore, after = heldAfter }
            };
        }
        finally
        {
            restored = await RestoreStackAsync();
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, first.EmployeeId, second.EmployeeId));
        }

        Assert.Empty(restored);
        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(firstRecord, secondRecord, first.ContractId, second.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ h

    private const string ReconcileAntiforgery = "ui/auth-directory/api/auth-directory/admin/antiforgery";
    private const string ReconcilePath = "ui/auth-directory/api/auth-directory/admin/leaver-reconcile";

    [SkippableFact]
    public async Task Ac62h_The_reconciliation_disables_a_leaver_enabled_again_by_hand_and_counts_it()
    {
        var s = await StartAsync("62h",
            "AC-SEP-62h: after a cut-off the Keycloak user is enabled again by hand; POST api/auth-directory/admin/leaver-reconcile " +
            "(a-directory-maker) disables it again and identity_leaver_drift_total rises by one; a-contracts-maker's call is refused (403)",
            Checker, Maker, CoreStep, Management, DirectoryMaker);
        s.Steps("""
            1. Fixture: a copy with its account; its separation executed → its Keycloak user disabled (IdpDisabledAt set).
            2. a-directory-maker runs the reconciliation once (it settles any older drift of the stack); then the user is enabled again by
               hand through the admin API (as an administrator's console would).
            3. identity_leaver_drift_total read inside auth-directory-web; a-directory-maker posts the reconciliation (with its antiforgery
               token) → the user disabled again, no realm role but default-roles-*; the counter one higher.
            4. Negative: a-contracts-maker's call → 403.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, Sep62Db.Marker);
        var account = await AcceptanceLeaverFixture.AccountAsync(copy, s.Recorder);
        var created = new List<Guid>();
        Guid? record = null;
        List<string> leftovers;
        object checks;
        try
        {
            using var admin = await Sep62Keycloak.AdminAsync();
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
            using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            {
                record = await ReadyToExecuteAsync(maker, checker, copy, s, created);
                await ExecuteNowAsync(checker, record.Value);
            }

            Assert.True(await PollAsync(async () => (await LoginAsync(copy.EmployeeId))[1] == "true", CutOffWindow), "The cut-off is not confirmed.");

            // A first run settles whatever drift the stack already had (an older leaver of the agency), so the counter's rise is this copy's.
            using var directory = await Sep62Api.AntiforgeryClientAsync(DirectoryMaker, ReconcileAntiforgery);
            using (var settle = await directory.PostAsync(ReconcilePath, null))
                Assert.True(settle.StatusCode == HttpStatusCode.OK, $"The settling leaver-reconcile: {(int)settle.StatusCode}");
            await Sep62Keycloak.SetEnabledAsync(admin, account.KeycloakUserId, true);
            Assert.True(await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId));
            var before = await Sep62Stack.CounterAsync("auth-directory-web", "identity_leaver_drift_total");
            s.Before(new { copy = copy.Label, record, enabledByHand = true, counter = before });

            using var reconciled = await directory.PostAsync(ReconcilePath, null);
            var body = await reconciled.Content.ReadAsStringAsync();
            Assert.True(reconciled.StatusCode == HttpStatusCode.OK, $"leaver-reconcile: {(int)reconciled.StatusCode} {body}");
            using var summary = JsonDocument.Parse(body);
            Assert.True(summary.RootElement.GetProperty("drift").GetInt32() >= 1, $"leaver-reconcile found no drift: {body}");
            Assert.False(await Sep62Keycloak.EnabledAsync(admin, account.KeycloakUserId));
            Assert.True(OnlyDefaultRoles(await Sep62Keycloak.RealmRolesAsync(admin, account.KeycloakUserId)));
            // The exporter caches a scrape briefly (300 ms by default): on a fast runner the next read can still be the one before the
            // reconciliation, so the rise is waited for (PR #65's first run read 0 → 0 within that window).
            var after = before;
            Assert.True(await PollAsync(async () => (after = await Sep62Stack.CounterAsync("auth-directory-web", "identity_leaver_drift_total")) >= before + 1,
                TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(1)), $"identity_leaver_drift_total stayed at {after} (before: {before}).");
            Assert.Equal(before + 1, after);

            using var contracts = await Sep62Api.AntiforgeryClientAsync(Maker, ReconcileAntiforgery);
            using var forbidden = await contracts.PostAsync(ReconcilePath, null);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            using var drift = await directory.GetAsync("ui/auth-directory/api/auth-directory/admin/identity-drift");
            checks = new
            {
                copy = copy.Label,
                record,
                counter = new { before, after },
                summary = summary.RootElement.Clone(),
                keycloakEnabledAfter = false,
                negative = (int)forbidden.StatusCode,
                identityDrift = (int)drift.StatusCode
            };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
            leftovers.AddRange(await EndCopiesAsync(created, copy.EmployeeId));
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record, copy.ContractId);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }
}
