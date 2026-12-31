using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// DEMO-PAY: prepares the demo server (<c>hr.161-97-185-71.sslip.io</c>, synthetic data only) to show a full payroll cycle, and the next
/// month for the next demo. <b>Opt-in, never in CI:</b> every step skips unless <c>DEMO_PAY_PREP=run</c>, <c>DEMO_PAY_STEP</c> names that
/// very step, and <c>VPS_SSH_HOST=hrm-vps</c> (with <c>VPS_APP_DOMAIN</c>, <c>VPS_SSO_DOMAIN</c> and <c>VPS_TARGET_IP</c>, as for the server
/// checks). It is a class of its own, not a
/// part of <see cref="AcOps36VpsBootTests"/>, and its name holds no «Vps», so a sweep of the server checks never runs it;
/// <c>tests/acceptance/ci-scope.json</c> lists it in <c>excluded[]</c>.
/// <para>
/// Every act is the product's, by the person who owns it, through the gateway: screens with the token each renders, APIs with their
/// antiforgery token (<see cref="DemoSession"/>). psql only reads (the lists to act on, and the counts after). Each step is idempotent:
/// it does what is left and reports what it found done. Run one step at a time, in order, the variables given to that command only:
/// <c>DEMO_PAY_STEP=B_regimes … dotnet test --filter "FullyQualifiedName~DemoPayrollPreparation.B_regimes"</c>, and so on. Evidence goes to
/// <c>artifacts/demo-pay/</c> (never committed): answers as the API gives them (numbers masked), no account number, no password.
/// </para>
/// <para>
/// The people (D-2): <c>e2e-payroll-processor</c>, <c>e2e-payroll-approver</c> and <c>e2e-payroll-approver-2</c>, <c>e2e-payroll-poster</c>,
/// <c>e2e-auditor</c> and <c>e2e-auditor-2</c>, <c>e2e-delegate-hr</c> (central HR), and <c>e2e-checker-mgmt</c>, who approves the regimes
/// central HR proposed (PLAN-82) — one person per role. The months: M1
/// (<c>DEMO_PAY_M1</c>, 2026-10) rehearsed to <c>Settled</c>; M2 (<c>DEMO_PAY_M2</c>, 2026-11) closed and left with no run for a live demo.
/// X (<c>DEMO_PAY_X</c>, or the payable employee with the lowest id) keeps an account waiting for verification; Y (<c>DEMO_PAY_Y</c>, or
/// the lowest id after X with exactly two absent days in M1) shows the absence deduction.
/// </para>
/// </summary>
[Trait("Plan", "DEMO-PAY")]
public class DemoPayrollPreparation(ITestOutputHelper output)
{
    private const string Processor = "e2e-payroll-processor";
    private const string Approver = "e2e-payroll-approver";
    private const string Approver2 = "e2e-payroll-approver-2";
    private const string Poster = "e2e-payroll-poster";
    private const string Auditor = "e2e-auditor";
    private const string Auditor2 = "e2e-auditor-2";
    private const string Central = "e2e-delegate-hr";

    /// <summary>PLAN-82 (P-10): a regime is approved by another person than the one who proposed it.</summary>
    private const string RegimeApprover = "e2e-checker-mgmt";

    private const string PayrollUi = "/ui/payroll/";
    private const string CoreUi = "/ui/hr-core/";
    private const string PayrollAntiforgery = "api/payroll/run-lifecycle/antiforgery";
    private const string PeriodsAntiforgery = "api/attendance/periods/antiforgery";
    private const string RegimeRequests = "/ui/hr-core/ServiceRegimeRequests";
    private const string Attendance = "/ui/hr-core/DailyAttendanceRecords";
    private const string Adjustments = "/ui/payroll/PayrollAdjustments";
    private const string Law50 = "law50";
    private const decimal AdjustmentAmount = 25_000m;

    /// <summary>D-2: the four people a posting needs beside the processor and the approver; one payroll role each.</summary>
    private static readonly (string User, string Email, string LastName, string[] Roles)[] NewUsers =
    [
        (Approver2, "e2e-payroll-appr2@hrm.local", "PayrollApproverTwo", ["payroll-approver", "payroll", "offline_access"]),
        (Poster, "e2e-payroll-poster@hrm.local", "PayrollPoster", ["payroll-poster", "payroll", "offline_access"]),
        (Auditor, "e2e-auditor@hrm.local", "Auditor", ["auditor", "offline_access"]),
        (Auditor2, "e2e-auditor2@hrm.local", "AuditorTwo", ["auditor", "offline_access"]),
    ];

    /// <summary>The screens each new person opens after signing in: (page, reached). An auditor reaches the review screens only.</summary>
    private static readonly (string User, string Start, (string Page, bool Reached)[] Pages)[] Screens =
    [
        (Approver2, "/ui/payroll/", [("/ui/payroll/PayrollRuns", true), ("/ui/payroll/DualControl/Inbox", true)]),
        (Poster, "/ui/payroll/", [("/ui/payroll/PayrollRuns", true), ("/ui/payroll/PaymentBatches", true)]),
        (Auditor, "/ui/payroll/PayrollAuditRecords", [("/ui/payroll/PayrollAuditRecords", true), ("/ui/payroll/PayrollRuns", false)]),
        (Auditor2, "/ui/payroll/PayrollAuditRecords", [("/ui/payroll/PayrollAuditRecords", true), ("/ui/payroll/PayrollRuns", false)]),
    ];

    private const string RegimeDecisionRef = "DEMO-PAY: تصنيف اصطناعي لبيئة العرض";
    private const string RegimeResolution = "DEMO-PAY: تصنيف اصطناعي لبيئة العرض — القانون الأساسي للعاملين في الدولة (القانون 50 لعام 2004). ليس قراراً لجهة.";

    private static string Root => Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "demo-pay");

    private static DateOnly M1 => MonthOf("DEMO_PAY_M1", "2026-10");

    private static DateOnly M2 => MonthOf("DEMO_PAY_M2", "2026-11");

    /// <summary>Damascus is UTC+3 all year.</summary>
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ================================================================ the steps

    [SkippableFact]
    public async Task A_users()
    {
        var recorder = Start("a-users", "D-2: the four new demo users in the live realm (add-demo-user.sh, idempotent), each signed in, and the screens each reaches");
        var clock = Stopwatch.StartNew();
        var script = Path.Combine(AcceptanceHarness.RepoRoot, "scripts", "vps", "add-demo-user.sh");
        var added = new List<object>();
        // The script's kcadm is a JVM: inside the Keycloak container (1 GiB, about 850 MiB in use) a few of them pushed it over its limit and
        // it restarted (2026-12-02 23:17Z). So the script runs in a one-off container of the same image that shares Keycloak's network
        // (localhost:8080 is Keycloak) and has its own memory. The three secrets are read from Keycloak's container configuration with docker inspect
        // (PLAN-68: nothing runs inside the Keycloak container) and go into that container's by name only: never printed, never on a command line.
        const string sibling =
            "KEYCLOAK_ADMIN=$(docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' hrm-keycloak | sed -n 's/^KEYCLOAK_ADMIN=//p') KEYCLOAK_ADMIN_PASSWORD=$(docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' hrm-keycloak | sed -n 's/^KEYCLOAK_ADMIN_PASSWORD=//p') " +
            "DEMO_USERS_PASSWORD=$(docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' hrm-keycloak | sed -n 's/^DEMO_USERS_PASSWORD=//p') docker run --rm -i --network container:hrm-keycloak " +
            "-e KEYCLOAK_ADMIN -e KEYCLOAK_ADMIN_PASSWORD -e DEMO_USERS_PASSWORD --entrypoint bash $(docker inspect -f '{{.Config.Image}}' hrm-keycloak) -s --";
        foreach (var (user, email, lastName, roles) in NewUsers)
        {
            var (code, text) = SshScript(script, $"{sibling} {user} {email} {lastName} {DemoPayData.TenantId} {string.Join(' ', roles)}");
            Assert.True(code == 0, $"add-demo-user.sh for {user} ended with {code}: {text}");
            added.Add(new { user, roles, answer = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) });
        }

        var password = AcOps36VpsBootTests.DemoPassword();
        var reached = new List<object>();
        var wrong = new List<string>();
        foreach (var (user, start, pages) in Screens)
        {
            using var session = await DemoSession.SignInAsync(user, password, start);
            foreach (var (page, expected) in pages)
            {
                var (status, where, _) = await session.PageAsync(page);
                var isReached = status == 200 && where.StartsWith(page, StringComparison.OrdinalIgnoreCase);
                reached.Add(new { user, page, status, finalPath = where, reached = isReached, expected });
                if (isReached != expected)
                    wrong.Add($"{user} {page}: {status} at {where}");
            }
        }

        var after = new { added, screens = reached, seconds = (int)clock.Elapsed.TotalSeconds };
        Finish(recorder, after);
        Assert.Empty(wrong);
    }

    [SkippableFact]
    public async Task B_regimes()
    {
        var recorder = Start("b-regimes", "D-4: every open «unclassified» service regime exception resolved as law50 by e2e-delegate-hr through HR.Core's screen (Resolve), with the demo's synthetic classification as its text");
        Finish(recorder, await ClassifyAsync(recorder));
    }

    [SkippableFact]
    public async Task C_accounts()
    {
        var recorder = Start("c-accounts", "D-4: every payable employee but X has an account in force (registered by the processor, verified by the approver with the demo's reference); X has one waiting");
        Finish(recorder, await AccountsAsync(recorder, "c"));
    }

    [SkippableFact]
    public async Task D_attendance_m1()
    {
        var recorder = Start("d-attendance-m1", "D-5: M1's attendance closed for the whole agency by e2e-delegate-hr (Y's two absent days, the bulk entry from the root unit, the close), and its receipts in payroll");
        Finish(recorder, await AttendanceAsync(recorder, M1, "d"));
    }

    [SkippableFact]
    public async Task E_attendance_m2()
    {
        var recorder = Start("e-attendance-m2", "D-5: M2's attendance closed for the whole agency (Y's two absent days entered one day at a time, the bulk entry, the close) and its receipts; M2 keeps no run");
        Finish(recorder, await AttendanceAsync(recorder, M2, "e"));
        Assert.Equal("0", LiveRuns(M2));
    }

    [SkippableFact]
    public async Task F_rehearsal_m1()
    {
        var recorder = Start("f-rehearsal-m1", "D-5: one complete rehearsal of the runbook's fifteen steps on M1 but the third, with one person per role, from the calculation to Settled");
        var checks = new Dictionary<string, object?>();
        var timing = new Dictionary<string, long>();
        object? figures = null;
        try
        {
            figures = await RehearsalAsync(recorder, M1, checks, timing);
        }
        finally
        {
            recorder.WriteDbChecks(checks);
            recorder.WriteText("rehearsal-timing.json", JsonSerializer.Serialize(timing, Indented));
        }

        Finish(recorder, figures!);
    }

    [SkippableFact]
    public async Task G_hold_x_for_the_live_demo()
    {
        var recorder = Start("g-hold-x", "After M1: X's account in force retired and a new one registered and left waiting, so that the live demo of M2 shows the hold and its release; M2 closed with its receipts and no run");
        var password = AcOps36VpsBootTests.DemoPassword();
        using var processorSession = await DemoSession.SignInAsync(Processor, password, PayrollUi);
        using var approverSession = await DemoSession.SignInAsync(Approver, password, PayrollUi);
        using var processor = await processorSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, "g");
        using var approver = await approverSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, "g");
        var payable = Payable();
        var x = X(payable);
        var held = await EnsureXWaitingAsync(processor, approver, x, "g");
        var m2 = MonthState(M2);
        Finish(recorder, new { x, held, m2 });
        Assert.Equal("0", LiveRuns(M2));
    }

    [SkippableFact]
    public async Task PrepareNextMonth()
    {
        var recorder = Start("next-month", "The next demo: a later ended month (DEMO_PAY_MONTH, or the first after the last closed one) — its new employees' regimes and accounts, X waiting again, its attendance closed for the whole agency, and no run");
        var month = NextMonth();
        Skip.If(month is null, "No later month has ended yet (the last closed attendance month is the latest one ended); name one with DEMO_PAY_MONTH=yyyy-MM.");
        var regimes = await ClassifyAsync(recorder);
        var accounts = await AccountsAsync(recorder, "next");
        var attendance = await AttendanceAsync(recorder, month!.Value, "next");
        Finish(recorder, new { month = Ym(month.Value), regimes, accounts, attendance });
        Assert.Equal("0", LiveRuns(month.Value));
    }

    [SkippableFact]
    public void Z_status()
    {
        var recorder = Start("z-status", "Read only: what the demo holds for a payroll demo — regimes, accounts, the months' attendance and runs");
        var payable = Payable();
        var x = X(payable);
        var status = new
        {
            payable = payable.Count,
            openUnclassifiedExceptions = One(Core("select count(*) from \"ServiceRegimeExceptions\" where \"Status\" = 0 and \"ExceptionType\" = 0")),
            currentRecordsWithoutRegime = One(Core("select count(*) from \"EmploymentRecords\" where \"EndDate\" is null and \"LegalRegimeId\" is null")),
            accounts = Pay($"select \"Status\" || ':' || ({DemoPayData.Mine})::text || ':' || count(*) from \"EmployeeBankAccounts\" group by \"Status\", {DemoPayData.Mine} order by 1"),
            payableWithoutAccountInForce = One(Pay("select count(*) from \"EmployeePayProfiles\" p where p.\"IsActive\" and not exists (select 1 from \"EmployeeBankAccounts\" a where a.\"EmployeeId\" = p.\"EmployeeId\" and a.\"Status\" = 1)")),
            x,
            xAccounts = Pay($"select \"Status\" from \"EmployeeBankAccounts\" where \"EmployeeId\" = '{x}' order by \"CreatedAt\""),
            m1 = MonthState(M1),
            m2 = MonthState(M2),
            next = NextMonth() is { } next ? Ym(next) : "none ended yet",
        };
        Finish(recorder, status);
    }

    // ================================================================ regimes

    private async Task<object> ClassifyAsync(EvidenceRecorder recorder)
    {
        var clock = Stopwatch.StartNew();
        // D-3: a current record without a regime must have an open «unclassified» exception; otherwise the product has no path for it.
        var noPath = One(Core(
            "select count(*) from \"EmploymentRecords\" r where r.\"EndDate\" is null and r.\"LegalRegimeId\" is null and not exists " +
            "(select 1 from \"ServiceRegimeExceptions\" e where e.\"EmployeeId\" = r.\"EmployeeId\" and e.\"Status\" = 0 and e.\"ExceptionType\" = 0)"));
        Assert.True(noPath == "0", $"D-3: {noPath} current employment record(s) have no regime and no open exception to resolve: the product has no path for them (Stop).");
        var otherOpen = One(Core("select count(*) from \"ServiceRegimeExceptions\" where \"Status\" = 0 and \"ExceptionType\" <> 0"));
        var open = Core("select \"Id\" from \"ServiceRegimeExceptions\" where \"Status\" = 0 and \"ExceptionType\" = 0 order by \"Id\"").ToList();
        var transitionsBefore = One(Core("select count(*) from \"EmploymentRegimeTransitions\""));
        string firstFlash = "";
        string leftFlash = "";
        var refused = new System.Collections.Concurrent.ConcurrentBag<string>();
        List<string> left = open;
        if (open.Count > 0)
        {
            // One proposes them all, a hundred at a time (the screen's limit), leaving out whoever already has a request.
            var employees = Core("select distinct e.\"EmployeeId\" from \"ServiceRegimeExceptions\" e where e.\"Status\" = 0 and e.\"ExceptionType\" = 0 and not exists " +
                "(select 1 from \"EmployeeRegimeClassificationRequests\" r where r.\"EmployeeId\" = e.\"EmployeeId\" and r.\"Status\" = 0) order by 1").ToList();
            using (var central = await DemoSession.SignInAsync(Central, AcOps36VpsBootTests.DemoPassword(), CoreUi))
            {
                foreach (var page in employees.Chunk(100))
                {
                    var token = await central.TokenOfAsync($"{RegimeRequests}/Create?employeeIds={page[0]}");
                    var (status, location, body) = await central.PostFormAsync($"{RegimeRequests}/Create",
                    [
                        .. page.Select(id => new KeyValuePair<string, string>("EmployeeIds", id)),
                        new("Choice", Law50),
                        new("DecisionReference", RegimeDecisionRef),
                        new("Reason", RegimeResolution),
                        new("__RequestVerificationToken", token),
                    ]);
                    firstFlash = status == 302 ? await central.FlashAfterAsync(location) : DemoSession.Alerts(body);
                    Assert.True(status == 302, $"The proposal answered {status}: {firstFlash}");
                }
            }

            // Another approves each of them; a refusal redirects too, so what stays open is what tells.
            const string mine = "\"EmployeeRegimeClassificationRequests\" where \"Status\" = 0 and \"DecisionReference\" like 'DEMO-PAY:%'";
            var waiting = Core($"select \"Id\" from {mine} order by \"Id\"").ToList();
            using var approver = await DemoSession.SignInAsync(RegimeApprover, AcOps36VpsBootTests.DemoPassword(), CoreUi);
            var approvalToken = await approver.TokenOfAsync(RegimeRequests);
            Task<(int Status, string? Location, string Body)> ApproveAsync(string id) =>
                approver.PostFormAsync($"{RegimeRequests}/Approve/{id}", [new("__RequestVerificationToken", approvalToken)]);
            await Parallel.ForEachAsync(waiting, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (id, _) =>
            {
                var (status, _, _) = await ApproveAsync(id);
                if (status != 302)
                    refused.Add($"{id}:{status}");
            });

            // One still waiting is posted again, and the screen's message read: the reason, if any is left.
            if (Core($"select \"Id\" from {mine} order by \"Id\" limit 1").FirstOrDefault() is { Length: > 0 } still)
                leftFlash = await approver.FlashAfterAsync((await ApproveAsync(still)).Location);
            left = Core("select \"Id\" from \"ServiceRegimeExceptions\" where \"Status\" = 0 and \"ExceptionType\" = 0 order by \"Id\"").ToList();
        }

        var result = new
        {
            openBefore = open.Count,
            otherTypesOpen = otherOpen,
            firstFlash,
            refused = refused.Count,
            stillOpen = left.Count,
            leftFlash,
            resolvedByThePreparation = One(Core("select count(*) from \"ServiceRegimeExceptions\" where \"Status\" = 1 and \"Resolution\" like '%DEMO-PAY:%' and \"ResolvedRegimeId\" = 'law50'")),
            currentRecordsWithoutRegime = One(Core("select count(*) from \"EmploymentRecords\" where \"EndDate\" is null and \"LegalRegimeId\" is null")),
            transitions = $"{transitionsBefore} -> {One(Core("select count(*) from \"EmploymentRegimeTransitions\""))}",
            seconds = (int)clock.Elapsed.TotalSeconds,
        };
        Say($"regimes: {JsonSerializer.Serialize(result, Indented)}");
        Assert.True(left.Count == 0, $"{left.Count} exception(s) still open after the approvals: {leftFlash} (refused: {string.Join(", ", refused.Take(5))}).");
        return result;
    }

    // ================================================================ accounts

    private async Task<object> AccountsAsync(EvidenceRecorder recorder, string tag)
    {
        var clock = Stopwatch.StartNew();
        var payable = Payable();
        var x = X(payable);
        // employee|account|status|the preparation's, for the accounts in force or waiting.
        var open = Pay($"select \"EmployeeId\" || '|' || \"Id\" || '|' || \"Status\" || '|' || ({DemoPayData.Mine})::text from \"EmployeeBankAccounts\" where \"Status\" in (0, 1)")
            .Select(r => r.Split('|')).GroupBy(r => r[0]).ToDictionary(g => g.Key, g => g.ToList());
        var password = AcOps36VpsBootTests.DemoPassword();
        using var processorSession = await DemoSession.SignInAsync(Processor, password, PayrollUi);
        using var approverSession = await DemoSession.SignInAsync(Approver, password, PayrollUi);
        using var processor = await processorSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        using var approver = await approverSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);

        var alreadyInForce = 0;
        var registered = 0;
        var verified = 0;
        var notOurs = new System.Collections.Concurrent.ConcurrentBag<string>();
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var first = 1;
        await Parallel.ForEachAsync(payable.Where(e => e != x), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (employee, _) =>
        {
            var rows = open.GetValueOrDefault(employee) ?? [];
            if (rows.Any(r => r[2] == "1"))
            {
                Interlocked.Increment(ref alreadyInForce);
                return;
            }

            var capture = Interlocked.Exchange(ref first, 0) == 1;
            var path = $"api/payroll/employees/{employee}/bank-accounts";
            var waiting = rows.FirstOrDefault(r => r[2] == "0");
            string accountId;
            if (waiting is not null)
            {
                if (waiting[3] != "true")
                {
                    notOurs.Add(employee);
                    return;
                }

                accountId = waiting[1];
            }
            else
            {
                var (status, body, _) = await processor.PostAsync("register", path, Registration(DemoPayData.Iban(employee)), capture);
                if (status != HttpStatusCode.Created)
                {
                    failures.Add($"register {employee}: {(int)status} {PayrollApi.Error(body)}");
                    return;
                }

                Interlocked.Increment(ref registered);
                accountId = body.GetProperty("accountId").GetGuid().ToString("D");
            }

            var (verifiedStatus, verifiedBody, _) = await approver.PostAsync("verify", $"{path}/{accountId}/verify",
                new { verificationReference = DemoPayData.VerificationReference }, capture);
            if (verifiedStatus != HttpStatusCode.OK)
                failures.Add($"verify {employee}: {(int)verifiedStatus} {PayrollApi.Error(verifiedBody)}");
            else
                Interlocked.Increment(ref verified);
        });

        var xState = await EnsureXWaitingAsync(processor, approver, x, tag);
        var result = new
        {
            payable = payable.Count,
            x,
            xState,
            alreadyInForce,
            registered,
            verified,
            waitingNotThePreparations = notOurs.Count,
            failures = failures.Take(10).ToList(),
            failureCount = failures.Count,
            accountsNow = Pay($"select \"Status\" || ':' || ({DemoPayData.Mine})::text || ':' || count(*) from \"EmployeeBankAccounts\" group by \"Status\", {DemoPayData.Mine} order by 1"),
            payableWithoutAccountInForce = One(Pay("select count(*) from \"EmployeePayProfiles\" p where p.\"IsActive\" and not exists (select 1 from \"EmployeeBankAccounts\" a where a.\"EmployeeId\" = p.\"EmployeeId\" and a.\"Status\" = 1)")),
            seconds = (int)clock.Elapsed.TotalSeconds,
        };
        Say($"accounts: {JsonSerializer.Serialize(result, Indented)}");
        Assert.True(failures.IsEmpty, $"{failures.Count} account act(s) refused: {string.Join(" | ", failures.Take(5))}");
        return result;
    }

    private static object Registration(string number) => new
    {
        accountKind = "Iban",
        accountNumber = number,
        bankNameAr = DemoPayData.BankNameAr,
        holderNameAr = DemoPayData.HolderNameAr,
    };

    /// <summary>
    /// X keeps an account waiting and none in force: nothing to do when one waits; an account in force (verified in a rehearsal or a
    /// demo) is retired by the approver and a new number registered by the processor; with none at all, his first is registered.
    /// </summary>
    private static async Task<string> EnsureXWaitingAsync(PayrollApi processor, PayrollApi approver, string x, string tag)
    {
        var path = $"api/payroll/employees/{x}/bank-accounts";
        var accounts = await processor.ReadAsync($"{tag}-x-accounts", path);
        var states = accounts.EnumerateArray().Select(a => (Id: a.GetProperty("id").GetGuid().ToString("D"), Status: a.GetProperty("status").GetString())).ToList();
        if (states.Any(a => a.Status == "PendingVerification"))
            return "waiting already";

        var number = DemoPayData.Iban(x);
        var how = "registered (first account)";
        if (states.FirstOrDefault(a => a.Status == "Active") is { Id: not null } inForce)
        {
            var (retired, retiredBody, _) = await approver.PostAsync($"{tag}-x-retire", $"{path}/{inForce.Id}/retire",
                new { reason = "DEMO-PAY: تمرين العرض — أغلق الموظف حسابه، ويُسجَّل حساب جديد ينتظر التحقق ليُعرض الحجز ورفعه" });
            Assert.True(retired == HttpStatusCode.OK, $"Retiring X's account answered {(int)retired}: {PayrollApi.Error(retiredBody)}");
            number = DemoPayData.HeldIban(x, Today);
            how = "account in force retired, a new one registered";
        }

        var (registered, registeredBody, _) = await processor.PostAsync($"{tag}-x-register", path, Registration(number));
        Assert.True(registered == HttpStatusCode.Created, $"Registering X's account answered {(int)registered}: {PayrollApi.Error(registeredBody)}");
        return how;
    }

    // ================================================================ attendance

    private async Task<object> AttendanceAsync(EvidenceRecorder recorder, DateOnly month, string tag)
    {
        var clock = Stopwatch.StartNew();
        var ym = Ym(month);
        var (start, end) = Bounds(month);
        var closedAlready = One(Core($"select count(*) from \"AttendancePeriods\" where \"PeriodStart\" = '{start}' and \"Status\" = 2")) == "1";
        if (!closedAlready)
            RequireFreeMonth(month);
        var payable = Payable();
        var x = X(payable);
        var y = Y(payable, x);
        var root = One(Core("select \"Id\" from \"OrgUnits\" where \"ParentId\" is null order by \"Id\" limit 1"));
        var password = AcOps36VpsBootTests.DemoPassword();
        using var central = await DemoSession.SignInAsync(Central, password, Attendance);

        // Y: two absent days in the month, entered one day at a time on working days that have no record yet.
        var yAbsent = int.Parse(One(Core($"select count(*) from \"DailyAttendanceRecords\" where \"EmployeeId\" = '{y}' and \"Status\" = 1 and \"AttendanceDate\" between '{start}' and '{end}'")), CultureInfo.InvariantCulture);
        var yRecorded = Core($"select to_char(\"AttendanceDate\", 'YYYY-MM-DD') from \"DailyAttendanceRecords\" where \"EmployeeId\" = '{y}' and \"AttendanceDate\" between '{start}' and '{end}'").ToHashSet();
        var entered = new List<string>();
        foreach (var day in WorkingDays(month).Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Where(d => !yRecorded.Contains(d)).Take(Math.Max(0, 2 - yAbsent)))
        {
            if (closedAlready)
                break;
            var token = await central.TokenOfAsync($"{Attendance}/Create");
            var (status, location, body) = await central.PostFormAsync($"{Attendance}/Create",
            [
                new("EmployeeId", y), new("AttendanceDate", day), new("Status", "Absent"),
                new("Notes", $"DEMO-PAY {ym}: غياب (بيانات اصطناعية لبيئة العرض)"), new("__RequestVerificationToken", token),
            ]);
            Assert.True(status == 302, $"Y's absence on {day} answered {status}: {DemoSession.Alerts(body)}");
            _ = location;
            entered.Add(day);
        }

        // The bulk entry from the agency's root unit: working days without a record, «present».
        var bulkFlash = "";
        if (!closedAlready)
        {
            var bulkToken = await central.TokenOfAsync($"{Attendance}/BulkEntry");
            var (bulk, bulkLocation, bulkBody) = await central.PostFormAsync($"{Attendance}/BulkEntry",
                [new("orgUnitId", root), new("month", ym), new("defaultStatus", "Present"), new("__RequestVerificationToken", bulkToken)]);
            bulkFlash = await central.FlashAfterAsync(bulkLocation);
            Assert.True(bulk == 302 && bulkFlash.Contains("الإدخال الجماعي", StringComparison.Ordinal),
                $"The bulk entry of {ym} answered {bulk}: {bulkFlash} {DemoSession.Alerts(bulkBody)}");
        }

        // The close for the whole agency (no unit), by a central HR user.
        using var api = await central.ApiAsync(recorder, CoreUi, PeriodsAntiforgery, tag);
        var (closed, closedBody, closedText) = await api.PostAsync($"{ym}-close", $"api/attendance/periods/{ym}/close");
        Assert.True(closed == HttpStatusCode.OK,
            $"Closing {ym} for the whole agency answered {(int)closed}: {PayrollApi.Error(closedBody)} {PayrollApi.Snip(closedText)}");
        var period = await api.ReadAsync($"{ym}-period", $"api/attendance/periods/{ym}");
        var closedEmployees = period.GetProperty("closedEmployees").GetInt32();
        var ySummary = period.GetProperty("summaries").EnumerateArray().Single(s => s.GetProperty("employeeId").GetGuid().ToString("D") == y);

        // Payroll receives one summary per closed employee.
        using var processorSession = await DemoSession.SignInAsync(Processor, password, PayrollUi);
        using var processor = await processorSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        var receiptsPath = $"api/payroll/attendance/receipts?periodStart={start}";
        var waited = Stopwatch.StartNew();
        JsonElement receipts = default;
        while (waited.Elapsed < TimeSpan.FromMinutes(15))
        {
            receipts = await processor.ReadAsync($"{ym}-receipts", receiptsPath, capture: false);
            if (receipts.GetProperty("count").GetInt32() >= closedEmployees)
                break;
            await Task.Delay(TimeSpan.FromSeconds(5));
        }

        receipts = await processor.ReadAsync($"{ym}-receipts-final", receiptsPath, capture: false);
        var yReceipt = receipts.GetProperty("receipts").EnumerateArray().SingleOrDefault(r => r.GetProperty("employeeId").GetGuid().ToString("D") == y);
        var result = new
        {
            month = ym,
            y,
            yAbsentBefore = yAbsent,
            yAbsentEntered = entered,
            bulkFlash,
            closeAnswer = new
            {
                status = closedBody.GetProperty("status").GetString(),
                closedNow = closedBody.GetProperty("closedEmployees").GetInt32(),
                skippedAlreadyClosed = closedBody.GetProperty("skippedAlreadyClosed").GetInt32(),
            },
            periodStatus = period.GetProperty("status").GetString(),
            closedEmployees,
            remainingEmployees = period.GetProperty("remainingEmployees").GetInt32(),
            ySummaryAbsentDays = ySummary.GetProperty("absentDays").GetInt32(),
            receipts = receipts.GetProperty("count").GetInt32(),
            yReceiptAbsentDays = yReceipt.ValueKind == JsonValueKind.Object ? yReceipt.GetProperty("latestAbsentDays").GetInt32() : -1,
            receiptsWaitedSeconds = (int)waited.Elapsed.TotalSeconds,
            month_ = MonthState(month),
            seconds = (int)clock.Elapsed.TotalSeconds,
        };
        Say($"attendance {ym}: {JsonSerializer.Serialize(result, Indented)}");
        Assert.Equal("Closed", result.periodStatus);
        Assert.Equal(closedEmployees, result.receipts);
        Assert.Equal(2, result.ySummaryAbsentDays);
        Assert.Equal(2, result.yReceiptAbsentDays);
        return result;
    }

    // ================================================================ the rehearsal

    private async Task<object> RehearsalAsync(EvidenceRecorder recorder, DateOnly month, Dictionary<string, object?> checks, Dictionary<string, long> timing)
    {
        var clock = Stopwatch.StartNew();
        var total = Stopwatch.StartNew();
        void Lap(string step)
        {
            timing[step] = clock.ElapsedMilliseconds;
            Say($"{step}: {clock.ElapsedMilliseconds / 1000.0:0.0} s");
            clock.Restart();
        }

        var ym = Ym(month);
        var (start, end) = Bounds(month);
        var tag = "m1";
        var payable = Payable();
        var x = X(payable);
        var y = Y(payable, x);
        var password = AcOps36VpsBootTests.DemoPassword();
        using var processorSession = await DemoSession.SignInAsync(Processor, password, PayrollUi);
        using var approverSession = await DemoSession.SignInAsync(Approver, password, PayrollUi);
        using var approver2Session = await DemoSession.SignInAsync(Approver2, password, PayrollUi);
        using var posterSession = await DemoSession.SignInAsync(Poster, password, PayrollUi);
        using var auditorSession = await DemoSession.SignInAsync(Auditor, password, "/ui/payroll/PayrollAuditRecords");
        using var auditor2Session = await DemoSession.SignInAsync(Auditor2, password, "/ui/payroll/PayrollAuditRecords");
        using var processor = await processorSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        using var approver = await approverSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        using var approver2 = await approver2Session.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        using var poster = await posterSession.ApiAsync(recorder, PayrollUi, PayrollAntiforgery, tag);
        Lap("0-sign-in");

        // ------------------------------------------------------------ the run of M1: resumed when posted, created otherwise
        var existing = One(Pay($"select \"Id\" || '|' || \"Status\" from \"PayrollRuns\" where \"RunType\" = 'Regular' and \"Status\" not in (5, 8) and \"PeriodStart\"::date = '{start}'"));
        string runId;
        var resumed = false;
        var approvedAlready = false;
        if (existing.Length > 0 && existing.Split('|')[1] == "2")
        {
            runId = existing.Split('|')[0];
            resumed = true;
            checks["0-run"] = new { runId, resumed = "posted already: the money steps continue from the batch's state" };
        }
        else if (existing.Length > 0 && existing.Split('|')[1] == "4")
        {
            // Approved by an earlier attempt (steps 5–8 done by their people): the review and the posting go on from there.
            runId = existing.Split('|')[0];
            approvedAlready = true;
            checks["0-run"] = new { runId, resumed = "approved already: the review and the posting go on" };
        }
        else if (existing.Length > 0 && existing.Split('|')[1] is "0" or "1")
        {
            // A draft or calculated run of an earlier rehearsal that stopped before its review: calculated again from step 1, not cancelled.
            RequireReadyForTheRehearsal(month, x);
            runId = existing.Split('|')[0];
            checks["0-run"] = new { runId, reused = $"status {existing.Split('|')[1]}: calculated again from step 1" };
        }
        else
        {
            RequireReadyForTheRehearsal(month, x);
            if (existing.Length > 0)
                checks["0-earlier-run"] = await PayrollCycleDriver.CancelUnlessPostedAsync(processor, approver, "0-earlier", existing.Split('|')[0], $"DEMO-PAY {ym}: يُعاد تمرين العرض من أوله");
            else
                RequireFreeMonth(month);
            var monthStart = month.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var monthEnd = month.AddMonths(1).AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var (created, createdBody, createdText) = await processor.PostAsync("0-create", "api/payroll/runs", new { periodStart = monthStart, periodEnd = monthEnd, runDate = monthEnd });
            Assert.True(created is HttpStatusCode.Created or HttpStatusCode.OK, $"0: creating the run of {ym} answered {(int)created}: {PayrollApi.Snip(createdText)}");
            runId = createdBody.GetProperty("id").GetGuid().ToString("D");
            checks["0-run"] = new { runId, created = (int)created };
        }

        Lap("0-run");

        if (!resumed && !approvedAlready)
            await BeforeThePostingAsync(processor, approver, approver2, processorSession, approverSession, runId, month, x, y, checks, Lap);
        if (!resumed)
            await ReviewAndPostAsync(processor, poster, auditorSession, auditor2Session, runId, month, x, checks, Lap);

        var figures = await TheMoneyAsync(processor, approver, approver2, poster, runId, month, x, checks, Lap);
        timing["total"] = total.ElapsedMilliseconds;
        Say($"rehearsal {ym}: {total.Elapsed.TotalMinutes:0.0} min");
        return figures;
    }

    /// <summary>Steps 1, 2, 4 (reads: done by the earlier steps), 5–8: from the calculation to the approvals.</summary>
    private async Task BeforeThePostingAsync(
        PayrollApi processor, PayrollApi approver, PayrollApi approver2,
        DemoSession processorUi, DemoSession approverUi, string runId, DateOnly month, string x, string y, Dictionary<string, object?> checks, Action<string> lap)
    {
        var ym = Ym(month);
        var (start, _) = Bounds(month);

        // 1. the framework in force in M
        var frameworks = await processor.ReadAsync("1-frameworks", $"api/payroll/frameworks?code={PayrollCycleDriver.Law50Code}");
        var inForce = frameworks.EnumerateArray()
            .Where(f => f.GetProperty("status").GetString() is "Published" or "Superseded"
                        && DateOnly.Parse(f.GetProperty("effectiveFrom").GetString()!, CultureInfo.InvariantCulture) <= month
                        && (f.GetProperty("effectiveTo").ValueKind != JsonValueKind.String
                            || DateOnly.Parse(f.GetProperty("effectiveTo").GetString()!, CultureInfo.InvariantCulture) >= month))
            .OrderByDescending(f => f.GetProperty("effectiveFrom").GetString())
            .ThenByDescending(f => f.GetProperty("versionNumber").GetInt32())
            .FirstOrDefault();
        Assert.True(inForce.ValueKind == JsonValueKind.Object, $"1: no {PayrollCycleDriver.Law50Code} version is in force on {start}.");
        var frameworkId = inForce.GetProperty("id").GetGuid().ToString("D");
        checks["1-framework"] = new { frameworkId, version = inForce.GetProperty("versionNumber").GetInt32(), effectiveFrom = inForce.GetProperty("effectiveFrom").GetString() };
        lap("1-framework");

        // 2 and 4: the accounts and the attendance were prepared by their steps; read here.
        var xAccounts = (await processor.ReadAsync("2-x-accounts", $"api/payroll/employees/{x}/bank-accounts")).EnumerateArray()
            .Select(a => a.GetProperty("status").GetString()).Where(s => s is "Active" or "PendingVerification").ToList();
        Assert.Equal(["PendingVerification"], xAccounts);
        var receipts = await processor.ReadAsync("4-receipts", $"api/payroll/attendance/receipts?periodStart={start}", capture: false);
        var yReceipt = receipts.GetProperty("receipts").EnumerateArray().Single(r => r.GetProperty("employeeId").GetGuid().ToString("D") == y);
        Assert.Equal(2, yReceipt.GetProperty("latestAbsentDays").GetInt32());
        checks["2-4-prepared"] = new { x, xAccounts, receipts = receipts.GetProperty("count").GetInt32(), y, yAbsentDays = 2 };
        lap("2-4-read");

        // 5. calculate and validate
        async Task CalculateAndValidateAsync(string step)
        {
            var (calc, calcBody, calcText) = await processor.PostAsync($"{step}-calculate", $"api/payroll/runs/{runId}/calculate");
            Assert.True(calc == HttpStatusCode.OK, $"{step}: calculate answered {(int)calc}: {PayrollApi.Error(calcBody)} {PayrollApi.Snip(calcText)}");
            var (valid, validBody, validText) = await processor.PostAsync($"{step}-validate", $"api/payroll/runs/{runId}/validate");
            Assert.True(valid == HttpStatusCode.OK, $"{step}: validate answered {(int)valid}: {PayrollApi.Error(validBody)} {PayrollApi.Snip(validText)}");
        }

        // A run an earlier attempt calculated and validated has its results frozen (the product refuses a second calculation until a
        // rejection reopens it): its calculation stands, and the rehearsal goes on from the reads.
        var calcClock = Stopwatch.StartNew();
        var frozen = One(Pay($"select (\"Status\" = 1 and \"ResultsFrozen\" and \"ValidatedAtCalculate\")::text from \"PayrollRuns\" where \"Id\" = '{runId}'")) == "true";
        if (!frozen)
            await CalculateAndValidateAsync("5");
        var calculationSeconds = calcClock.Elapsed.TotalSeconds;
        checks["5-earlier-calculation-kept"] = frozen;
        var status5 = await processor.ReadAsync("5-attendance-status", $"api/payroll/runs/{runId}/attendance-status");
        var missing = status5.GetProperty("missingAttendance").GetArrayLength();
        Assert.Equal(0, missing);
        var run5 = await processor.ReadAsync("5-run", $"api/payroll/runs/{runId}");
        var yPayslip = await processor.ReadAsync("5-payslip-y", $"api/payroll/payslips/{LineOf(run5, y).GetProperty("id").GetGuid():D}");
        var absenceName = $"خصم غياب — فترة الحضور {ym}";
        var absence = yPayslip.GetProperty("components").EnumerateArray()
            .Where(c => ComponentType(c) == "Deduction" && c.GetProperty("componentName").GetString() == absenceName).ToList();
        Assert.True(absence.Count == 1 && Dec(absence[0], "amount") < 0, $"5: Y's line carries no absence deduction «{absenceName}».");
        var yBase = Dec(yPayslip.GetProperty("components").EnumerateArray().Single(c => ComponentType(c) == "BaseSalary"), "amount");
        var yDeduction = -Dec(absence[0], "amount");
        var weekdays = WorkingDays(month).Count();
        // Two days' worth: the engine prices a day at the monthly base over 30 (Calendar30) or over the period's working days on payroll's
        // own calendar, whose official holidays the attendance week does not know (October 2026 has 20 there: base × 2 / 20) — PLAN-59's rule.
        Assert.True(new[] { yBase * 2m / 30m, yBase * 2m / weekdays, yBase * 2m / (weekdays - 1), yBase * 2m / (weekdays - 2) }.Any(e => Math.Abs(e - yDeduction) <= 1m),
            $"5: Y's absence deduction is not two days of his base (by 30 or by about {weekdays} working days).");
        var provenance = await processor.ReadAsync("5-provenance", $"api/payroll/runs/{runId}/provenance");
        Assert.Equal(frameworkId, provenance.GetProperty("payrollConfigurationId").GetGuid().ToString("D"));
        var readiness = await processor.ReadAsync("5-bank-readiness", $"api/payroll/runs/{runId}/bank-readiness");
        var withoutAccount = readiness.GetProperty("employeesWithoutAccount").EnumerateArray().Select(e => e.GetGuid().ToString("D")).ToList();
        Assert.Equal([x], withoutAccount);
        checks["5-calculated"] = new
        {
            lines = run5.GetProperty("salaryLines").GetArrayLength(),
            totalNetPay = Dec(run5, "totalNetPay"),
            calculationAndValidationSeconds = Math.Round(calculationSeconds, 1),
            missingAttendance = missing,
            yAbsenceDeduction = -yDeduction,
            yAbsenceIsTwoDays = true,
            provenanceFramework = frameworkId,
            bankReadinessWithoutAccount = withoutAccount,
            linesWithAccount = readiness.GetProperty("linesWithAccount").GetInt32(),
        };
        lap("5-calculate");

        // 6. submit; the approver rejects with a note: the run is a draft again, at revision 2
        var (submitted6, submitted6Body, _) = await processor.PostAsync("6-submit", $"api/payroll/runs/{runId}/submit-for-review");
        Assert.True(submitted6 == HttpStatusCode.OK, $"6: submit answered {(int)submitted6}: {PayrollApi.Error(submitted6Body)}");
        var (rejected, rejectedBody, _) = await approver.PostAsync("6-reject", $"api/payroll/runs/{runId}/reject",
            new { notes = $"DEMO-PAY {ym}: تمرين العرض — تُضاف تسوية الموظف Y قبل الاعتماد" });
        Assert.True(rejected == HttpStatusCode.OK, $"6: reject answered {(int)rejected}: {PayrollApi.Error(rejectedBody)}");
        var run6 = await processor.ReadAsync("6-run", $"api/payroll/runs/{runId}");
        Assert.Equal(("Draft", 2), (AcceptancePayrollMonths.RunStatus(run6), run6.GetProperty("revision").GetInt32()));
        checks["6-rejected"] = new { status = "Draft", revision = 2 };
        lap("6-reject");

        // 7. an adjustment for Y entered by the processor and approved by the approver (screens), then calculated again
        var adjustmentsBefore = Dec(LineOf(run5, y), "totalAdjustments");
        var listPath = $"{Adjustments}?employeeId={y}";
        var pendingBefore = ApproveLinks((await approverUi.PageAsync(listPath)).Body);
        var createToken = await processorUi.TokenOfAsync($"{Adjustments}/Create");
        var (entered, _, enteredBody) = await processorUi.PostFormAsync($"{Adjustments}/Create",
        [
            new("EmployeeId", y), new("Amount", AdjustmentAmount.ToString("0.00", CultureInfo.InvariantCulture)),
            new("AdjustmentReason", $"DEMO-PAY {ym}: تسوية يدوية للموظف Y (تمرين العرض)"), new("TargetSourceRunId", ""),
            new("__RequestVerificationToken", createToken),
        ]);
        Assert.True(entered == 302, $"7: entering the adjustment answered {entered}: {DemoSession.Alerts(enteredBody)}");
        var pendingIds = ApproveLinks((await approverUi.PageAsync(listPath)).Body).Except(pendingBefore, StringComparer.OrdinalIgnoreCase).ToList();
        Assert.True(pendingIds.Count == 1, $"7: {pendingIds.Count} new adjustment(s) of Y to approve on the approver's page.");
        var approveToken = await approverUi.TokenOfAsync(listPath);
        var (decided, _, decidedBody) = await approverUi.PostFormAsync($"{Adjustments}/Approve/{pendingIds[0]}", [new("__RequestVerificationToken", approveToken)]);
        Assert.True(decided == 302, $"7: approving the adjustment answered {decided}: {DemoSession.Alerts(decidedBody)}");
        await CalculateAndValidateAsync("7");
        var (submitted7, submitted7Body, _) = await processor.PostAsync("7-submit", $"api/payroll/runs/{runId}/submit-for-review");
        Assert.True(submitted7 == HttpStatusCode.OK, $"7: submit answered {(int)submitted7}: {PayrollApi.Error(submitted7Body)}");
        var run7 = await processor.ReadAsync("7-run", $"api/payroll/runs/{runId}");
        var yLine = LineOf(run7, y);
        Assert.Equal(AdjustmentAmount, Dec(yLine, "totalAdjustments") - adjustmentsBefore);
        Assert.Equal(Dec(yLine, "grossPay") - Dec(yLine, "totalDeductions") + Dec(yLine, "totalAdjustments"), Dec(yLine, "netPay"));
        checks["7-adjusted"] = new
        {
            adjustmentId = pendingIds[0],
            enteredBy = Processor,
            approvedBy = Approver,
            y = new { gross = Dec(yLine, "grossPay"), deductions = Dec(yLine, "totalDeductions"), adjustmentsBefore, adjustments = Dec(yLine, "totalAdjustments"), net = Dec(yLine, "netPay") },
            status = AcceptancePayrollMonths.RunStatus(run7),
            revision = run7.GetProperty("revision").GetInt32(),
        };
        lap("7-adjust");

        // 8. the approvals the amount asks for: the approver, and the second approver above the threshold
        var (approved8, approved8Body, _) = await approver.PostAsync("8-approve", $"api/payroll/runs/{runId}/approve");
        Assert.True(approved8 == HttpStatusCode.OK, $"8: approve answered {(int)approved8}: {PayrollApi.Error(approved8Body)}");
        var run8a = await processor.ReadAsync("8-run-first", $"api/payroll/runs/{runId}");
        var required = run8a.GetProperty("approvalsRequired").GetInt32();
        if (required == 2)
        {
            Assert.Equal(("UnderReview", 1), (AcceptancePayrollMonths.RunStatus(run8a), run8a.GetProperty("approvalsGiven").GetInt32()));
            var (second, secondBody, _) = await approver2.PostAsync("8-approve-second", $"api/payroll/runs/{runId}/approve");
            Assert.True(second == HttpStatusCode.OK, $"8: the second approval answered {(int)second}: {PayrollApi.Error(secondBody)}");
        }

        var run8 = await processor.ReadAsync("8-run", $"api/payroll/runs/{runId}");
        Assert.Equal("Approved", AcceptancePayrollMonths.RunStatus(run8));
        checks["8-approved"] = new { approvalsRequired = required, approvalsGiven = run8.GetProperty("approvalsGiven").GetInt32(), totalNetPay = Dec(run8, "totalNetPay") };
        lap("8-approve");
    }

    /// <summary>
    /// Steps 9 and 10: the independent review on its screens («مراجعة الرواتب»: e2e-auditor opens a record, e2e-auditor-2 closes it — the
    /// review API through <c>/api/payroll</c> answered a cookie session 400 on the demo, 2026-12-03), then the posting by the poster.
    /// </summary>
    private static async Task ReviewAndPostAsync(
        PayrollApi processor, PayrollApi poster, DemoSession auditorUi, DemoSession auditor2Ui, string runId, DateOnly month, string x,
        Dictionary<string, object?> checks, Action<string> lap)
    {
        var ym = Ym(month);
        var listPath = $"/ui/payroll/PayrollAuditRecords?payrollRunId={runId}";
        static List<string> OpenRecords(string html) =>
            Regex.Matches(html, @"PayrollAuditRecords/CloseAudit/([0-9a-fA-F-]{36})").Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var openFlash = "an open record of this run was there already";
        if (OpenRecords((await auditor2Ui.PageAsync(listPath)).Body).Count == 0)
        {
            var createToken = await auditorUi.TokenOfAsync("/ui/payroll/PayrollAuditRecords/Create");
            var (opened, openedLocation, openedBody) = await auditorUi.PostFormAsync("/ui/payroll/PayrollAuditRecords/Create",
            [
                new("PayrollRunId", runId),
                new("Findings", $"DEMO-PAY {ym}: مراجعة مستقلة (تمرين العرض) — طابقت الأسطر الإجمالي ولا ملاحظة"),
                new("__RequestVerificationToken", createToken),
            ]);
            openFlash = await auditorUi.FlashAfterAsync(openedLocation);
            Assert.True(opened == 302 && openFlash.Contains("تم فتح سجل المراجعة", StringComparison.Ordinal),
                $"9: opening the review answered {opened}: {openFlash} {DemoSession.Alerts(openedBody)}");
        }

        var records = OpenRecords((await auditor2Ui.PageAsync(listPath)).Body);
        Assert.True(records.Count == 1, $"9: {records.Count} open review record(s) of the run on the second auditor's page.");
        var closeToken = await auditor2Ui.TokenOfAsync(listPath);
        var (closed, closedLocation, closedBody) = await auditor2Ui.PostFormAsync($"/ui/payroll/PayrollAuditRecords/CloseAudit/{records[0]}",
            [new("__RequestVerificationToken", closeToken)]);
        var closeFlash = await auditor2Ui.FlashAfterAsync(closedLocation);
        Assert.True(closed == 302 && closeFlash.Contains("تم إغلاق سجل المراجعة", StringComparison.Ordinal),
            $"9: closing the review answered {closed}: {closeFlash} {DemoSession.Alerts(closedBody)}");
        checks["9-review"] = new { recordId = records[0], openedBy = Auditor, closedBy = Auditor2, openFlash, closeFlash };
        lap("9-review");

        // 10. the posting, by the poster: one batch, X held NO-ACCOUNT
        var run8 = await processor.ReadAsync("10-run-before", $"api/payroll/runs/{runId}");
        var (postedStatus, postedBody, postedText) = await poster.PostAsync("10-post", $"api/payroll/runs/{runId}/post");
        Assert.True(postedStatus == HttpStatusCode.OK, $"10: post answered {(int)postedStatus}: {PayrollApi.Error(postedBody)} {PayrollApi.Snip(postedText)}");
        var run10 = await processor.ReadAsync("10-run", $"api/payroll/runs/{runId}");
        Assert.Equal("Posted", AcceptancePayrollMonths.RunStatus(run10));
        Assert.Equal(Dec(run8, "totalNetPay"), Dec(run10, "totalNetPay"));
        var batchId = run10.GetProperty("paymentBatchId").GetGuid().ToString("D");
        var orders10 = await PayrollCycleDriver.OrdersAsync(processor, "10-orders", batchId);
        var positive = run10.GetProperty("salaryLines").EnumerateArray().Count(l => Dec(l, "netPay") > 0);
        Assert.Equal(positive, orders10.Count);
        var x10 = orders10.Single(o => o.EmployeeId.ToString("D") == x);
        Assert.Equal(("Held", "NO-ACCOUNT"), (x10.Status, x10.HoldReason));
        checks["10-posted"] = new
        {
            batchId,
            orders = orders10.Count,
            byStatus = orders10.GroupBy(o => $"{o.Status}:{o.HoldReason}").ToDictionary(g => g.Key, g => g.Count()),
            totalNetPay = Dec(run10, "totalNetPay"),
        };
        lap("10-post");
    }

    /// <summary>Steps 11–15, each from the batch's state (a rehearsal stopped after its posting goes on from there).</summary>
    private async Task<object> TheMoneyAsync(
        PayrollApi processor, PayrollApi approver, PayrollApi approver2, PayrollApi poster, string runId, DateOnly month, string x, Dictionary<string, object?> checks, Action<string> lap)
    {
        var ym = Ym(month);
        var run = await processor.ReadAsync("11-run", $"api/payroll/runs/{runId}");
        var batchId = run.GetProperty("paymentBatchId").GetGuid().ToString("D");
        string BatchStatus(JsonElement b) => b.GetProperty("status").GetString() ?? "";
        var batch = await processor.ReadAsync("11-batch", $"api/payroll/payment-batches/{batchId}");

        // 11. processing: the fraud scan and the gate, then one Initial file of the orders sent
        if (BatchStatus(batch) == "Pending")
        {
            var (processed, processedBody, processedText) = await poster.PostAsync("11-process", $"api/payroll/payment-batches/{batchId}/process");
            Assert.True(processed == HttpStatusCode.OK, $"11: process answered {(int)processed}: {PayrollApi.Error(processedBody)} {PayrollApi.Snip(processedText)}");
        }

        var orders11 = await PayrollCycleDriver.OrdersAsync(processor, "11-orders", batchId);
        var files11 = await PayrollCycleDriver.FilesAsync(poster, "11-files", batchId);
        var initial = files11.Single(f => f.Kind == "Initial");
        var held11 = await processor.ReadAsync("11-held", $"api/payroll/payment-batches/{batchId}/held");
        var heldRows = held11.EnumerateArray().Select(h => new
        {
            employee = h.GetProperty("employeeId").GetGuid().ToString("D"),
            reason = h.GetProperty("reason").GetString(),
            holdId = h.GetProperty("holdId").ValueKind == JsonValueKind.String ? h.GetProperty("holdId").GetGuid().ToString("D") : null,
            pending = h.GetProperty("pendingRequestId").ValueKind == JsonValueKind.String,
        }).ToList();
        var initialOrders = await FileOrderIdsAsync(poster, batchId, initial.Id);
        Assert.Equal(orders11.Where(o => o.FileSequence == initial.Sequence).Select(o => o.Id).Order(), initialOrders.Order());
        Assert.DoesNotContain(orders11.Single(o => o.EmployeeId.ToString("D") == x).Id, initialOrders);
        checks["11-processed"] = new
        {
            initialFile = new { initial.Sequence, initial.Kind, initial.ControlCount, initial.ControlTotal, orderRows = initialOrders.Count },
            controlTotalIsTheSumOfItsOrders = orders11.Where(o => o.FileSequence == initial.Sequence).Sum(o => o.Amount) == initial.ControlTotal,
            held = heldRows.GroupBy(h => h.reason).ToDictionary(g => g.Key ?? "", g => g.Count()),
        };
        lap("11-process");

        // 12. X's account verified by the approver (NO-ACCOUNT lifted); any other hold released by two people (approver asks,
        //     the second approver decides), as the runbook's «what the operator does when» says.
        var xAccounts = await processor.ReadAsync("12-x-accounts", $"api/payroll/employees/{x}/bank-accounts");
        var xPending = xAccounts.EnumerateArray().FirstOrDefault(a => a.GetProperty("status").GetString() == "PendingVerification");
        if (xPending.ValueKind == JsonValueKind.Object && heldRows.Any(h => h.employee == x && h.reason == "NO-ACCOUNT"))
        {
            var (verified, verifiedBody, _) = await approver.PostAsync("12-verify-x",
                $"api/payroll/employees/{x}/bank-accounts/{xPending.GetProperty("id").GetGuid():D}/verify", new { verificationReference = DemoPayData.VerificationReference });
            Assert.True(verified == HttpStatusCode.OK, $"12: verifying X's account answered {(int)verified}: {PayrollApi.Error(verifiedBody)}");
        }

        // D-4: only the holds this run's own processing placed (its fraud scan and proof of life) are released here; a hold of no run (an
        // agency-wide PAY029 review hold, say) or of another kind stays as it is, and is recorded.
        var ownKinds = Pay($"select \"Id\" from \"PaymentHolds\" where \"PayrollRunId\" = '{runId}' and \"Status\" = 'Active' and \"HoldType\" in ('ProofOfLife', 'Fraud')").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var releases = new List<object>();
        foreach (var hold in heldRows.Where(h => h.reason != "NO-ACCOUNT" && h.holdId is not null && !h.pending && !ownKinds.Contains(h.holdId)))
            releases.Add(new { hold.reason, outcome = "left as it is (not a hold of this run's processing)" });
        foreach (var hold in heldRows.Where(h => h.reason != "NO-ACCOUNT" && h.holdId is not null && !h.pending && ownKinds.Contains(h.holdId)))
        {
            var (asked, askedBody, _) = await approver.PostAsync("12-release-request", $"api/payroll/payment-holds/{hold.holdId}/release",
                new { releaseReason = $"DEMO-PAY {ym}: تمرين العرض — تحقق المعالج من السبب يدوياً (بيانات اصطناعية)" }, capture: releases.Count == 0);
            string outcome;
            if (asked == HttpStatusCode.Accepted)
            {
                var requestId = askedBody.GetProperty("requestId").GetGuid().ToString("D");
                var (decided, decidedBody, _) = await approver2.PostAsync("12-release-decide", $"api/payroll/dual-control/{requestId}/decide",
                    new { approve = true, notes = $"DEMO-PAY {ym}: تمرين العرض — يُرفع الحجز" }, capture: releases.Count == 0);
                outcome = decided == HttpStatusCode.OK ? "released" : $"decision {(int)decided}: {PayrollApi.Error(decidedBody)}";
            }
            else
            {
                outcome = $"request {(int)asked}: {PayrollApi.Error(askedBody)}";
            }

            releases.Add(new { hold.reason, outcome });
        }

        var orders12 = await PayrollCycleDriver.OrdersAsync(processor, "12-orders", batchId);
        var x12 = orders12.Single(o => o.EmployeeId.ToString("D") == x);
        checks["12-released"] = new
        {
            xOrder = new { x12.Status, x12.HoldReason, x12.DestinationPinned },
            otherHolds = releases.GroupBy(r => JsonSerializer.Serialize(r)).ToDictionary(g => g.Key, g => g.Count()),
        };
        lap("12-release");

        // 13. the supplementary file: the orders whose holds were lifted
        var unsent = orders12.Where(o => o.FileSequence is null && o.Status != "Settled").ToList();
        if (unsent.Count > 0)
        {
            var (released, releasedBody, releasedText) = await poster.PostAsync("13-submit-held", $"api/payroll/payment-batches/{batchId}/submit-held");
            Assert.True(released == HttpStatusCode.OK, $"13: submit-held answered {(int)released}: {PayrollApi.Error(releasedBody)} {PayrollApi.Snip(releasedText)}");
        }

        var files13 = await PayrollCycleDriver.FilesAsync(poster, "13-files", batchId);
        var orders13 = await PayrollCycleDriver.OrdersAsync(processor, "13-orders", batchId);
        var heldRelease = files13.Where(f => f.Kind == "HeldRelease").OrderBy(f => f.Sequence).ToList();
        Assert.NotEmpty(heldRelease);
        var x13 = orders13.Single(o => o.EmployeeId.ToString("D") == x);
        Assert.Contains(x13.FileSequence, heldRelease.Select(f => (int?)f.Sequence));
        checks["13-held-release"] = new
        {
            files = heldRelease.Select(f => new { f.Sequence, f.Kind, f.ControlCount, f.ControlTotal }),
            stillHeld = orders13.Count(o => o.Status == "Held"),
        };
        lap("13-submit-held");

        // 14. every payslip's net equals its order; the orders add up to the run's net
        var run14 = await processor.ReadAsync("14-run", $"api/payroll/runs/{runId}");
        var byLine = orders13.ToDictionary(o => o.SalaryLineId);
        var lines = run14.GetProperty("salaryLines").EnumerateArray().ToList();
        var mismatches = new System.Collections.Concurrent.ConcurrentBag<string>();
        await Parallel.ForEachAsync(lines, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (line, _) =>
        {
            var lineId = line.GetProperty("id").GetGuid();
            var payslip = await processor.ReadAsync("14-payslip", $"api/payroll/payslips/{lineId:D}", capture: false);
            var net = Dec(payslip.GetProperty("line"), "netPay");
            var expected = byLine.TryGetValue(lineId, out var order) ? order.Amount : 0m;
            if (net != expected)
                mismatches.Add($"{lineId:D}");
        });
        Assert.Empty(mismatches);
        Assert.Equal(Dec(run14, "totalNetPay"), orders13.Sum(o => o.Amount));
        checks["14-payslips"] = new { payslips = lines.Count, orders = orders13.Count, sumOfOrders = orders13.Sum(o => o.Amount), totalNetPay = Dec(run14, "totalNetPay"), mismatches = mismatches.Count };
        lap("14-payslips");

        // 15. the bank's confirmation, by two people: the poster records it and asks; the approver decides
        var batch15 = await processor.ReadAsync("15-batch-before", $"api/payroll/payment-batches/{batchId}");
        var channelReference = $"DEMO-ACK-{ym}";
        var statementReference = $"DEMO-STMT-{ym}";
        if (BatchStatus(batch15) != "Settled")
        {
            if (BatchStatus(batch15) != "Acked")
            {
                var (acked, ackedBody, _) = await poster.PostAsync("15-ack", $"api/payroll/payment-batches/{batchId}/ack", new { channelReference });
                Assert.True(acked == HttpStatusCode.OK, $"15: ack answered {(int)acked}: {PayrollApi.Error(ackedBody)}");
            }

            var acknowledged = (await PayrollCycleDriver.OrdersAsync(processor, "15-orders-acked", batchId)).Where(o => o.Status == "Acknowledged").Sum(o => o.Amount);
            var (asked, askedBody, askedText) = await poster.PostAsync("15-settlement-request", $"api/payroll/payment-batches/{batchId}/settlement-requests",
                new { statementReference, settledAmount = acknowledged, reason = $"DEMO-PAY {ym}: كشف مصرف تجريبي لبيئة العرض، ليس كشفاً حقيقياً" });
            Assert.True(asked == HttpStatusCode.Accepted, $"15: the settlement request answered {(int)asked}: {PayrollApi.Snip(askedText)}");
            var requestId = askedBody.GetProperty("requestId").GetGuid().ToString("D");
            var (selfDecided, _, _) = await poster.PostAsync("15-decide-requester-negative", $"api/payroll/dual-control/{requestId}/decide", new { approve = true });
            Assert.Equal(HttpStatusCode.Forbidden, selfDecided);
            var (decided15, decided15Body, _) = await approver.PostAsync("15-decide", $"api/payroll/dual-control/{requestId}/decide",
                new { approve = true, notes = $"DEMO-PAY {ym}: مطابق للكشف التجريبي" });
            Assert.True(decided15 == HttpStatusCode.OK, $"15: the decision answered {(int)decided15}: {PayrollApi.Error(decided15Body)}");
        }

        var settled = await processor.ReadAsync("15-batch", $"api/payroll/payment-batches/{batchId}");
        var orders15 = await PayrollCycleDriver.OrdersAsync(processor, "15-orders", batchId);
        Assert.Equal("Settled", BatchStatus(settled));
        checks["15-settled"] = new
        {
            channelReference,
            statementReference,
            batchStatus = BatchStatus(settled),
            ordersByStatus = orders15.GroupBy(o => o.Status).ToDictionary(g => g.Key, g => g.Count()),
            settledAmount = orders15.Where(o => o.Status == "Settled").Sum(o => o.Amount),
        };
        lap("15-settle");

        var files = await PayrollCycleDriver.FilesAsync(poster, "end-files", batchId);
        return new
        {
            month = ym,
            runId,
            batchId,
            lines = lines.Count,
            orders = orders15.Count,
            totalNetPay = Dec(run14, "totalNetPay"),
            x,
            files = files.Select(f => new { f.Sequence, f.Kind, f.ControlCount, f.ControlTotal }),
            batchStatus = BatchStatus(settled),
            ordersSettled = orders15.Count(o => o.Status == "Settled"),
        };
    }

    // ================================================================ reads and rules

    private static string[] Pay(string sql) => AcOps36VpsBootTests.Sql("payroll_db", sql);

    private static string[] Core(string sql) => AcOps36VpsBootTests.Sql("hr_core_db", sql);

    private static string One(string[] rows) => rows.SingleOrDefault() ?? "";

    /// <summary>The payable employees: an active pay profile, in the order of their ids.</summary>
    private static List<string> Payable() =>
        Pay("select distinct \"EmployeeId\" from \"EmployeePayProfiles\" where \"IsActive\" order by \"EmployeeId\"").ToList();

    private static string X(IReadOnlyList<string> payable) =>
        Environment.GetEnvironmentVariable("DEMO_PAY_X") is { Length: 36 } x ? x : payable[0];

    /// <summary>Y: the lowest id after X among the payable employees with exactly two absent days in M1.</summary>
    private static string Y(IReadOnlyList<string> payable, string x)
    {
        if (Environment.GetEnvironmentVariable("DEMO_PAY_Y") is { Length: 36 } named)
            return named;
        var (start, end) = Bounds(M1);
        var two = Core($"select \"EmployeeId\" from \"DailyAttendanceRecords\" where \"Status\" = 1 and \"AttendanceDate\" between '{start}' and '{end}' group by 1 having count(*) = 2 order by 1").ToHashSet();
        var y = payable.FirstOrDefault(e => e != x && two.Contains(e));
        Assert.True(y is not null, $"No payable employee has exactly two absent days in {Ym(M1)}: name Y with DEMO_PAY_Y.");
        return y!;
    }

    private static string LiveRuns(DateOnly month) =>
        One(Pay($"select count(*) from \"PayrollRuns\" where \"Status\" not in (5, 8) and \"PeriodStart\"::date <= '{Bounds(month).End}' and \"PeriodEnd\"::date >= '{Bounds(month).Start}'"));

    /// <summary>A month's attendance period, its summaries, payroll's receipts and its runs, as counts.</summary>
    private static object MonthState(DateOnly month)
    {
        var (start, end) = Bounds(month);
        return new
        {
            month = Ym(month),
            period = One(Core($"select \"Status\" || ':' || (select count(*) from \"AttendanceEmployeeSummaries\" s where s.\"AttendancePeriodId\" = p.\"Id\") from \"AttendancePeriods\" p where p.\"PeriodStart\" = '{start}'")),
            receipts = One(Pay($"select count(*) from \"AttendanceSummaryReceipts\" where \"PeriodStart\" = '{start}'")),
            runs = Pay($"select \"RunType\" || ':' || \"Status\" || ':' || \"Revision\" from \"PayrollRuns\" where \"PeriodStart\"::date between '{start}' and '{end}' order by \"CreatedAt\""),
        };
    }

    /// <summary>
    /// D-5: a month the preparation may close: ended (Damascus), with no live regular run, none of the months the older server checks
    /// keep (AC-LVA-57's, <c>LVA057_VPS_MONTH</c> or 2026-08; AC-PAY-56's from 2028-09; AC-IAM-53's next month, which has not ended), and
    /// leaving AC-LVA-57's screens check an open record outside its month.
    /// </summary>
    private static void RequireFreeMonth(DateOnly month)
    {
        var (start, end) = Bounds(month);
        var lva = MonthOf("LVA057_VPS_MONTH", "2026-08");
        Assert.True(month.AddMonths(1) <= new DateOnly(Today.Year, Today.Month, 1), $"{Ym(month)} has not ended (D-5).");
        Assert.True(month != lva, $"{Ym(month)} is AC-LVA-57's month (D-5).");
        Assert.True(month < new DateOnly(2028, 9, 1), $"{Ym(month)} is AC-PAY-56's (from 2028-09, D-5).");
        Assert.True(LiveRuns(month) == "0", $"{Ym(month)} already has a live run (D-5).");
        var (lvaStart, lvaEnd) = Bounds(lva);
        var open = One(Core(
            "select count(*) from \"DailyAttendanceRecords\" d where d.\"Source\" <> 2 " +
            $"and d.\"AttendanceDate\" not between '{lvaStart}' and '{lvaEnd}' and d.\"AttendanceDate\" not between '{start}' and '{end}' " +
            "and not exists (select 1 from \"AttendancePeriods\" p where p.\"Status\" = 2 and d.\"AttendanceDate\" between p.\"PeriodStart\" and p.\"PeriodEnd\")"));
        Assert.True(open != "0", $"Closing {Ym(month)} would leave AC-LVA-57's screens check no open attendance record outside its month (D-5).");
    }

    /// <summary>
    /// What the rehearsal needs before it creates M1's run, the earlier steps' work (read only): no open «unclassified» exception and no
    /// current record without a regime; every payable employee but X with an account in force, and X with one waiting; M1's attendance
    /// closed with as many receipts as summaries. Otherwise nothing is created.
    /// </summary>
    private static void RequireReadyForTheRehearsal(DateOnly month, string x)
    {
        var (start, _) = Bounds(month);
        var open = One(Core("select count(*) from \"ServiceRegimeExceptions\" where \"Status\" = 0 and \"ExceptionType\" = 0"));
        var withoutRegime = One(Core("select count(*) from \"EmploymentRecords\" where \"EndDate\" is null and \"LegalRegimeId\" is null"));
        var withoutAccount = Pay("select p.\"EmployeeId\" from \"EmployeePayProfiles\" p where p.\"IsActive\" and not exists " +
            "(select 1 from \"EmployeeBankAccounts\" a where a.\"EmployeeId\" = p.\"EmployeeId\" and a.\"Status\" = 1)");
        var xWaiting = One(Pay($"select count(*) from \"EmployeeBankAccounts\" where \"EmployeeId\" = '{x}' and \"Status\" = 0"));
        var period = One(Core($"select \"Status\" || '|' || (select count(*) from \"AttendanceEmployeeSummaries\" s where s.\"AttendancePeriodId\" = p.\"Id\") from \"AttendancePeriods\" p where p.\"PeriodStart\" = '{start}'"));
        var receipts = One(Pay($"select count(*) from \"AttendanceSummaryReceipts\" where \"PeriodStart\" = '{start}'"));
        var ready = open == "0" && withoutRegime == "0" && withoutAccount.SequenceEqual([x]) && xWaiting == "1" && period == $"2|{receipts}";
        Assert.True(ready,
            $"The rehearsal of {Ym(month)} needs B_regimes, C_accounts and D_attendance_m1 first: open exceptions {open}, records without a regime " +
            $"{withoutRegime}, payable without an account in force {withoutAccount.Length} (X waiting: {xWaiting}), period {period}, receipts {receipts}. Nothing was created.");
    }

    /// <summary>The next demo's month: DEMO_PAY_MONTH, or the first month after the last closed one, when it has ended.</summary>
    private static DateOnly? NextMonth()
    {
        if (Environment.GetEnvironmentVariable("DEMO_PAY_MONTH") is { Length: 7 })
            return MonthOf("DEMO_PAY_MONTH", "");
        var last = One(Core("select to_char(max(\"PeriodStart\"), 'YYYY-MM') from \"AttendancePeriods\" where \"Status\" = 2"));
        var next = last.Length == 7 ? DateOnly.ParseExact(last + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).AddMonths(1) : M2;
        return next.AddMonths(1) <= new DateOnly(Today.Year, Today.Month, 1) ? next : null;
    }

    private static DateOnly MonthOf(string variable, string fallback) =>
        DateOnly.ParseExact((Environment.GetEnvironmentVariable(variable) is { Length: 7 } m ? m : fallback) + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Ym(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static (string Start, string End) Bounds(DateOnly month) =>
        (month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), month.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>The working days of a month on the attendance calendar's week (Friday and Saturday off, no holiday configured).</summary>
    private static IEnumerable<DateOnly> WorkingDays(DateOnly month)
    {
        for (var d = month; d < month.AddMonths(1); d = d.AddDays(1))
        {
            if (d.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday))
                yield return d;
        }
    }

    private static decimal Dec(JsonElement e, string property) => e.GetProperty(property).GetDecimal();

    private static JsonElement LineOf(JsonElement run, string employee) =>
        run.GetProperty("salaryLines").EnumerateArray().Single(l => l.GetProperty("employeeId").GetGuid().ToString("D") == employee);

    private static string ComponentType(JsonElement c) =>
        c.GetProperty("componentType").ValueKind == JsonValueKind.String
            ? c.GetProperty("componentType").GetString() ?? ""
            : ((string[])["BaseSalary", "Allowance", "Deduction", "Adjustment", "Tax"])[c.GetProperty("componentType").GetInt32()];

    private static HashSet<string> ApproveLinks(string html) =>
        Regex.Matches(html, @"PayrollAdjustments/Approve/([0-9a-fA-F-]{36})").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The order ids a stored bank file carries, read in memory and never kept (the evidence holds the count only).</summary>
    private static async Task<IReadOnlyList<Guid>> FileOrderIdsAsync(PayrollApi poster, string batchId, Guid fileId)
    {
        using var response = await poster.Http.GetAsync($"api/payroll/payment-batches/{batchId}/files/{fileId:D}");
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"The bank file answered {(int)response.StatusCode}.");
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Skip(1)
            .Where(row => !row.StartsWith("CONTROL,", StringComparison.Ordinal))
            .Select(row => Guid.Parse(row.Split(',')[^2]))
            .ToList();
    }

    // ================================================================ evidence, opt-in, ssh

    /// <summary>
    /// The opt-in, per step: <c>DEMO_PAY_PREP=run</c>, <c>DEMO_PAY_STEP</c> naming this very step, <c>VPS_SSH_HOST=hrm-vps</c>, and the
    /// demo's domains and address. A shell where the variables stay exported therefore never runs the other steps (an unfiltered run, or a
    /// filter on the class, skips every step but the one named).
    /// </summary>
    private EvidenceRecorder Start(string step, string scenario, [System.Runtime.CompilerServices.CallerMemberName] string method = "")
    {
        static bool Set(string variable) => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable));
        Skip.IfNot(
            Environment.GetEnvironmentVariable("DEMO_PAY_PREP") == "run" && Environment.GetEnvironmentVariable("DEMO_PAY_STEP") == method
            && Environment.GetEnvironmentVariable("VPS_SSH_HOST") == "hrm-vps" && Set("VPS_APP_DOMAIN") && Set("VPS_SSO_DOMAIN") && Set("VPS_TARGET_IP"),
            $"DemoPayrollPreparation runs one step when asked: DEMO_PAY_PREP=run, DEMO_PAY_STEP={method}, VPS_SSH_HOST=hrm-vps, VPS_APP_DOMAIN, VPS_SSO_DOMAIN and VPS_TARGET_IP.");
        var recorder = new EvidenceRecorder(step, Guid.NewGuid().ToString("N"), Root);
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        Say($"{step} started {DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}");
        return recorder;
    }

    private void Finish(EvidenceRecorder recorder, object after)
    {
        recorder.WriteAfter(after);
        recorder.RecordTiming("finishedUtc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        recorder.FlushTiming();
        Say($"finished {DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}: {JsonSerializer.Serialize(after, Indented)}");
    }

    private void Say(string line) => output.WriteLine(line);

    /// <summary>Runs a script of the repository on the server through ssh, the script on stdin (as its own header says). No secret is passed.</summary>
    private static (int Code, string Output) SshScript(string scriptPath, string remoteCommand)
    {
        var psi = new ProcessStartInfo("ssh")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add("BatchMode=yes");
        psi.ArgumentList.Add(Environment.GetEnvironmentVariable("VPS_SSH_HOST")!);
        psi.ArgumentList.Add(remoteCommand);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        p.StandardInput.Write(File.ReadAllText(scriptPath));
        p.StandardInput.Close();
        if (!p.WaitForExit(180_000))
        {
            p.Kill(entireProcessTree: true);
            return (-1, "timeout");
        }

        return (p.ExitCode, stdout.Result + stderr.Result);
    }
}
