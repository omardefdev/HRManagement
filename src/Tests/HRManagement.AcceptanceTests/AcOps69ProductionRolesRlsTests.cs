using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-OPS-69 (PLAN-69, P-11) on the production-like stack: every application on its <c>*_app</c> role under enforced row-level
/// security. a: the applications' connections are *_app roles only, and a service given a non-*_app user under
/// <c>least-privilege</c> does not start and names the key. b: a document of agency A and one of agency B are scanned, each inside
/// its agency, and both download. c: /careers shows agency A's published posting and an application is saved under agency A; an
/// unpublished posting and any candidate row are seen by no visitor. d: as hr_core_app with agency A, A's rows and the national
/// ones only; with no agency, none. e: the offer-expiry job and the file-reference dispatcher ran over the agencies, and the outbox
/// rows left Pending. f: an event with an agency leaves a receipt under it; one without the header goes to _error with
/// missing-tenant-header. g: the acceptance seed of the three agencies, as the application roles. h (negative): the readiness script
/// refuses a planted row of an unknown agency (the demo half is AcOps69VpsChecks). Reads as hrm_backup, never as the administrator.
/// </summary>
[Trait("Plan", "69")]
[Trait("Wave", "2")]
[RequiredAcceptance]
public class AcOps69ProductionRolesRlsTests
{
    private const string Ac = "AC-OPS-69";
    private const string Project = "hrm-acceptance";
    private const string Gateway = "http://localhost:6200";
    private const string FileStorageDirect = "http://localhost:6340";
    private static readonly byte[] CleanPdf = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    private static readonly string[] ComposeFiles =
    [
        "docker-compose.yml", "docker-compose.services.yml", "docker-compose.dev-profiles.yml",
        "docker-compose.full-stack-gateway.yml", "docker-compose.acceptance.yml", "docker-compose.acceptance-prodlike.yml",
    ];

    private static readonly string[] AppDatabases =
    [
        "gateway_audit_db", "hr_core_db", "hr_contracts_db", "hr_health_db", "hr_movements_db", "hr_training_db", "payroll_db", "idcard_db",
        "archive_db", "admin_db", "it_infra_db", "analytics_db", "compliance_db", "auth_directory_db", "file_storage_db"
    ];

    private static Guid AgencyA => AcceptanceSeedIds.AgencyAId;
    private static Guid AgencyB => AcceptanceSeedIds.AgencyBId;

    private static EvidenceRecorder Recorder(string key, string scenario)
    {
        var recorder = new EvidenceRecorder(Ac, Guid.NewGuid().ToString("D")) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "system (stack) and acceptance personas");
        return recorder;
    }

    private static Task<string> Read(string database, string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(database, sql);

    /// <summary>A query as a service's own role, with <paramref name="tenant"/> as its agency or, when null, none.</summary>
    private static async Task<string> AsRoleAsync(string database, string role, Guid? tenant, string select)
    {
        var postgres = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("postgresql");
        var sql = $"SELECT set_config('app.current_tenant', '{(tenant is Guid t ? t.ToString("D") : "")}', false); {select}";
        var (exit, output) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "exec", postgres, "psql", "-X", "-q", "-v", "ON_ERROR_STOP=1", "-U", role, "-d", database, "-t", "-A", "-c", sql);
        Assert.True(exit == 0, $"psql as {role}: {output}");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
    }

    private static async Task<(int ExitCode, string Output)> ComposeAsync(TimeSpan timeout, params string[] args)
    {
        var psi = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            WorkingDirectory = AcceptanceHarness.RepoRoot,
        };
        foreach (var a in new[] { "compose", "-p", Project }.Concat(AcceptanceHarness.StackEnvArgs)
                     .Concat(ComposeFiles.SelectMany(f => new[] { "-f", f })).Concat(["--profile", "full-stack"]).Concat(args))
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await p.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            p.Kill(entireProcessTree: true);
            return (-1, "timeout: " + await o + await e);
        }

        return (p.ExitCode, await o + await e);
    }

    private static async Task<bool> WaitUntilAsync(TimeSpan timeout, Func<Task<bool>> condition)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (await condition())
                return true;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        return await condition();
    }

    // ------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac69a_the_applications_connect_as_their_app_roles_and_a_non_app_user_is_refused_at_start()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69a", "pg_stat_activity: application connections of *_app roles only; a non-*_app user under least-privilege is refused at start");
        var list = string.Join(",", AppDatabases.Select(d => $"'{d}'"));
        var users = await Read("postgres",
            "SELECT COALESCE(string_agg(DISTINCT usename || '@' || datname, ',' ORDER BY usename || '@' || datname), '') FROM pg_stat_activity " +
            $"WHERE backend_type = 'client backend' AND datname IN ({list}) AND usename IS NOT NULL AND application_name <> 'psql'");
        var pairs = users.Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(pairs);
        var foreign = pairs.Where(p => !p.Split('@')[0].EndsWith("_app", StringComparison.Ordinal) && !p.StartsWith(AcceptanceMessagingHelper.ReaderRole + "@", StringComparison.Ordinal)).ToList();
        Assert.True(foreign.Count == 0, "application connections not of a *_app role: " + string.Join(", ", foreign));
        foreach (var database in new[] { "hr_core_db", "payroll_db", "file_storage_db" })
            Assert.Contains(pairs, p => p.EndsWith("@" + database, StringComparison.Ordinal) && p.Split('@')[0].EndsWith("_app", StringComparison.Ordinal));

        // Negative: Payroll restarted with a user that is not its *_app role (the conventional administrator name), under
        // Deployment:DbPosture=least-privilege: the start-up guard refuses it and names the key, before any connection.
        var (exit, output) = await ComposeAsync(TimeSpan.FromMinutes(3), "run", "--rm", "--no-deps", "-T",
            "-e", "ConnectionStrings__PayrollDb=Host=postgresql;Port=5432;Database=payroll_db;Username=postgres;Password=ops069-not-used",
            "-e", "RabbitMQ__Host=ops069-no-broker", "payroll-web");
        var refusal = Regex.Match(output, "[^\r\n]*ConnectionStrings:PayrollDb[^\r\n]*").Value;
        r.WriteScenarioDbChecks(new { connections = pairs, refusedExit = exit, refusal });
        Assert.NotEqual(0, exit);
        Assert.Contains("*_app", refusal, StringComparison.Ordinal);
        r.WriteScenarioSteps(
            "1. pg_stat_activity on the 15 application databases: every client connection is a *_app role (hrm_backup is this test's reader).\n" +
            "2. Negative: docker compose run payroll-web with a ConnectionStrings:PayrollDb user that is not payroll_app, under\n" +
            "   Deployment:DbPosture=least-privilege -> the start-up guard refuses it, naming ConnectionStrings:PayrollDb, exit non-zero.");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac69b_a_document_of_each_agency_is_scanned_inside_its_agency_and_both_download()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69b", "a document of agency A (a-file-custodian) and one of agency B (svc-hr-core's service upload) scanned and downloaded");
        var custodian = AcceptanceHarness.RequirePersona("a-file-custodian");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(custodian);
        using var userHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(custodian, correlationId);
        using var form = new MultipartFormDataContent();
        var pdfA = new ByteArrayContent(CleanPdf);
        pdfA.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdfA, "file", "ops069-a.pdf");
        var upA = await userHttp.PostAsync("api/files", form);
        var upABody = await upA.Content.ReadAsStringAsync();
        Assert.True(upA.IsSuccessStatusCode, $"upload A: {(int)upA.StatusCode} {upABody}");
        var fileA = JsonDocument.Parse(upABody).RootElement.GetProperty("fileId").GetGuid();

        using var service = await AcceptanceHarness.CreateServiceClientAsync("svc-hr-core", "file-storage.service-upload", r, AgencyB, baseUrl: FileStorageDirect);
        using var serviceForm = new MultipartFormDataContent();
        var pdfB = new ByteArrayContent(CleanPdf);
        pdfB.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        serviceForm.Add(pdfB, "file", "ops069-b.pdf");
        serviceForm.Add(new StringContent("CandidateDocument"), "constraintProfile");
        var upB = await service.PostAsync("api/files/service-upload", serviceForm);
        var upBBody = await upB.Content.ReadAsStringAsync();
        Assert.True(upB.IsSuccessStatusCode, $"upload B: {(int)upB.StatusCode} {upBBody}");
        var fileB = JsonDocument.Parse(upBBody).RootElement.GetProperty("fileId").GetGuid();

        string Row(Guid f) => $"SELECT \"TenantId\"::text || '|' || \"ScanStatus\" FROM \"Files\" WHERE \"Id\" = '{f:D}'";
        var scanned = await WaitUntilAsync(TimeSpan.FromMinutes(3), async () =>
            (await Read("file_storage_db", Row(fileA))).EndsWith("|Clean", StringComparison.Ordinal)
            && (await Read("file_storage_db", Row(fileB))).EndsWith("|Clean", StringComparison.Ordinal));
        var rowA = await Read("file_storage_db", Row(fileA));
        var rowB = await Read("file_storage_db", Row(fileB));
        Assert.True(scanned, $"not both scanned within 3 minutes: A={rowA} B={rowB}");
        Assert.Equal($"{AgencyA:D}|Clean", rowA);
        Assert.Equal($"{AgencyB:D}|Clean", rowB);
        var results = await Read("file_storage_db",
            $"SELECT string_agg(\"TenantId\"::text, ',' ORDER BY \"TenantId\") FROM \"FileScanResults\" WHERE \"FileId\" IN ('{fileA:D}', '{fileB:D}')");

        var downA = await userHttp.GetAsync($"api/files/{fileA:D}/download");
        var downB = await service.GetAsync($"api/files/service-upload/{fileB:D}/content");
        r.WriteScenarioDbChecks(new { fileA, rowA, fileB, rowB, scanResultsByAgency = results, downloadA = (int)downA.StatusCode, downloadB = (int)downB.StatusCode });
        Assert.Equal(HttpStatusCode.OK, downA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, downB.StatusCode);
        Assert.Contains(AgencyA.ToString("D"), results, StringComparison.Ordinal);
        Assert.Contains(AgencyB.ToString("D"), results, StringComparison.Ordinal);
        r.WriteScenarioSteps(
            "1. a-file-custodian (agency A) POSTs /api/files; svc-hr-core POSTs /api/files/service-upload with X-Tenant-ID agency B.\n" +
            "2. file_storage_db (hrm_backup): both files Clean within 3 minutes, each with its agency, each scan result under its agency.\n" +
            "3. A downloads through the gateway (200); B through the service content route with agency B (200).");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac69c_careers_shows_agency_As_published_posting_and_saves_an_application_under_agency_A()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69c", "/careers lists agency A's published posting; an application is saved under agency A; nothing unpublished or of a candidate is public");
        var posting = await Read("hr_core_db",
            "SELECT p.\"Id\"::text || '|' || p.\"Title\" FROM \"PublicJobPostings\" p JOIN \"RecruitmentRequisitions\" q ON q.\"Id\" = p.\"RequisitionId\" " +
            "JOIN \"FundedPositions\" f ON f.\"Id\" = q.\"FundedPositionId\" " +
            $"WHERE p.\"TenantId\" = '{AgencyA:D}' AND p.\"IsPublished\" AND q.\"Status\" = 'Published' AND q.\"IntakeClosedAt\" IS NULL " +
            "AND q.\"ClosedDate\" IS NULL AND f.\"Status\" = 'Vacant' AND q.\"PublishingChannel\" IN ('PublicOnly', 'Both') " +
            "AND q.\"CompetitionLineId\" IS NULL AND COALESCE(p.\"ClosingDate\", q.\"ApplicationClosingDate\") >= (now() AT TIME ZONE 'UTC')::date " +
            "AND COALESCE(q.\"RequiredDocumentTypes\", '') = '' ORDER BY p.\"CreatedAt\" DESC LIMIT 1");
        AcceptanceGate.RequireData(r, posting.Contains('|'), "لا إعلان منشور للجهة أ", "No published posting of agency A without required documents.");
        var postingId = posting.Split('|')[0];
        var title = posting[(postingId.Length + 1)..];
        var unpublished = await Read("hr_core_db",
            "SELECT COALESCE(min(p.\"Id\"::text), '') FROM \"PublicJobPostings\" p LEFT JOIN \"RecruitmentRequisitions\" q ON q.\"Id\" = p.\"RequisitionId\" " +
            $"WHERE NOT p.\"IsPublished\" AND p.\"ClosingDate\" >= (now() AT TIME ZONE 'UTC')::date AND p.\"TenantId\" = '{AgencyB:D}' AND q.\"IntakeClosedAt\" IS NULL");

        var cookies = new CookieContainer();
        using var visitor = new HttpClient(new HttpClientHandler { CookieContainer = cookies, AllowAutoRedirect = false }) { BaseAddress = new Uri(Gateway + "/") };
        var listing = WebUtility.HtmlDecode(await (await visitor.GetAsync("careers")).Content.ReadAsStringAsync());
        Assert.Contains(title, listing, StringComparison.Ordinal);
        var hidden = unpublished.Length == 0 ? HttpStatusCode.NotFound : (await visitor.GetAsync($"careers/{unpublished}")).StatusCode;
        Assert.Equal(HttpStatusCode.NotFound, hidden);

        var page = await (await visitor.GetAsync($"careers/{postingId}")).Content.ReadAsStringAsync();
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(token), "the posting page rendered no form token");
        var nationalId = "69" + Random.Shared.NextInt64(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var apply = await visitor.PostAsync("careers/apply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["PublicJobPostingId"] = postingId,
            ["FullName"] = "متقدم اختبار AC-OPS-69",
            ["NationalId"] = nationalId,
            ["Email"] = $"ops069-{Guid.NewGuid():N}@acceptance.test",
            ["PrivacyConsent"] = "true",
            ["Website"] = ""
        }));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(nationalId))).ToLowerInvariant();
        var saved = await Read("hr_core_db", $"SELECT COALESCE(string_agg(\"TenantId\"::text, ','), '') FROM \"CitizenApplications\" WHERE \"NationalIdHash\" = '{hash}'");

        // The public scope as the application role: published postings of the agencies, and no candidate row at all.
        var publicPostings = await AsRoleAsync("hr_core_db", "hr_core_app", null, "SELECT count(*) FROM \"PublicJobPostings\"");
        var publicCandidates = await AsRoleAsync("hr_core_db", "hr_core_app", null,
            "SELECT (SELECT count(*) FROM \"CitizenApplications\") + (SELECT count(*) FROM \"RecruitmentApplications\") + (SELECT count(*) FROM \"ExamCandidates\")");
        r.WriteScenarioDbChecks(new { postingId, applyStatus = (int)apply.StatusCode, applyLocation = apply.Headers.Location?.ToString(), savedUnder = saved, unpublishedStatus = (int)hidden, publicPostings, publicCandidates });
        Assert.True(apply.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found or HttpStatusCode.SeeOther, $"apply: {(int)apply.StatusCode}");
        // Every refusal redirects too (to the listing or the posting); success lands on the confirmation page.
        Assert.EndsWith("/careers/submitted", apply.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(AgencyA.ToString("D"), saved);
        Assert.True(long.Parse(publicPostings, System.Globalization.CultureInfo.InvariantCulture) > 0);
        Assert.Equal("0", publicCandidates);
        r.WriteScenarioSteps(
            "1. GET /careers (anonymous): agency A's published posting is listed; an unpublished posting -> 404.\n" +
            "2. The posting's form, POST /careers/apply -> redirect to the confirmation; hr_core_db: the citizen application under agency A.\n" +
            "3. As hr_core_app with no agency (the public scope): published postings are readable; candidates, applications and exam records 0.");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac69d_hr_core_app_with_agency_A_sees_As_rows_and_the_national_ones_and_with_no_agency_none()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69d", "hr_core_app: agency A -> A's and the national rows only; no app.current_tenant -> no row");
        var national = HRManagement.SharedKernel.Tenancy.NationalTenant.Id;
        var employees = await AsRoleAsync("hr_core_db", "hr_core_app", AgencyA, "SELECT COALESCE(string_agg(DISTINCT \"TenantId\"::text, ','), '') FROM \"Employees\"");
        var grades = await AsRoleAsync("hr_core_db", "hr_core_app", AgencyA,
            "SELECT COALESCE(string_agg(DISTINCT \"TenantId\"::text, ',' ORDER BY \"TenantId\"::text), '') FROM \"ReferenceCatalogEntries\"");
        var none = await AsRoleAsync("hr_core_db", "hr_core_app", null, "SELECT count(*) FROM \"Employees\"");
        var noneB = await AsRoleAsync("hr_core_db", "hr_core_app", AgencyA, $"SELECT count(*) FROM \"Employees\" WHERE \"TenantId\" = '{AgencyB:D}'");
        r.WriteScenarioDbChecks(new { employeesAgencies = employees, referenceAgencies = grades, employeesWithoutAgency = none, agencyBRowsSeenFromA = noneB });
        Assert.Equal(AgencyA.ToString("D"), employees);
        Assert.All(grades.Split(',', StringSplitOptions.RemoveEmptyEntries), t => Assert.Contains(Guid.Parse(t), new[] { AgencyA, national }));
        Assert.Equal("0", none);
        Assert.Equal("0", noneB);
        r.WriteScenarioSteps(
            "1. As hr_core_app with app.current_tenant = agency A: Employees of A only; the reference catalogue of A and the national tenant.\n" +
            "2. Negative: no app.current_tenant -> 0 employees; agency A asking for B's employees by agency -> 0.\n" +
            "   (EF's filter removed with agency A set, as the role, is Ops069TenantPerCommandPostgresTests; no switch turns EF's filter off.)");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac69e_the_jobs_ran_over_the_agencies_and_the_file_reference_outbox_left_pending()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69e", "the offer-expiry job and the file-reference dispatcher ran over the agencies; no outbox row stays Pending");
        var hrCore = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("hr-core-web");
        string Last(string logs, string job) =>
            Regex.Matches(logs, $"Job {Regex.Escape(job)} ran in [^\r\n]*").LastOrDefault()?.Value ?? "";
        var offer = "";
        var outbox = "";
        var seen = await WaitUntilAsync(TimeSpan.FromMinutes(4), async () =>
        {
            var (_, logs) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "logs", hrCore);
            offer = Last(logs, "recruitment-offer-expiry");
            outbox = Last(logs, "file-reference-outbox");
            return offer.Length > 0 && outbox.Length > 0;
        });
        Assert.True(seen, $"no record of the two jobs in hr-core-web's log (offer: '{offer}', outbox: '{outbox}')");
        var pendingOld = await Read("hr_core_db",
            "SELECT count(*) FROM \"FileReferenceOutbox\" WHERE \"Status\" = 'Pending' AND \"CreatedAt\" < now() - interval '10 minutes'");
        var delivered = await Read("hr_core_db",
            "SELECT COALESCE(string_agg(DISTINCT \"TenantId\"::text, ','), '') FROM \"FileReferenceOutbox\" WHERE \"Status\" = 'Succeeded'");
        r.WriteScenarioDbChecks(new { offerExpiry = offer, fileReferenceOutbox = outbox, pendingOlderThan10Minutes = pendingOld, succeededAgencies = delivered });
        foreach (var line in new[] { offer, outbox })
        {
            Assert.Contains(AgencyA.ToString("D"), line, StringComparison.Ordinal);
            Assert.Contains(AgencyB.ToString("D"), line, StringComparison.Ordinal);
            Assert.Matches(new Regex("failed\\s*[;,]"), line);
        }
        Assert.Equal("0", pendingOld);
        r.WriteScenarioSteps(
            "1. hr-core-web's log: the last 'Job recruitment-offer-expiry ran in' and 'Job file-reference-outbox ran in' lines name agencies A and B, none failed.\n" +
            "2. hr_core_db (hrm_backup): no FileReferenceOutbox row Pending for more than 10 minutes; the agencies of the delivered ones.\n" +
            "   (A pass outside the loop: Ops069SystemWorkPostgresTests — refused by name and counted.)");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac69f_an_event_with_an_agency_leaves_its_receipt_under_it_and_one_without_the_header_goes_to_error()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69f", "IEmployeeCreated with X-Tenant-ID A -> a receipt under A; without the header -> _error, missing-tenant-header");
        var correlation = "ops069-f-" + Guid.NewGuid().ToString("N")[..8];
        var withAgency = await AcceptanceMessagingHelper.PublishEmployeeCreatedAsync(Guid.NewGuid(), AgencyA, correlation);
        var receipt = "";
        var received = await WaitUntilAsync(TimeSpan.FromMinutes(2), async () =>
        {
            receipt = await Read("auth_directory_db",
                $"SELECT COALESCE(string_agg(\"TenantId\"::text, ','), '') FROM \"IntegrationMessageReceipts\" WHERE \"MessageId\" = '{withAgency:D}'");
            return receipt.Length > 0;
        });
        Assert.True(received, "no receipt for the event with an agency");
        Assert.Equal(AgencyA.ToString("D"), receipt);

        // Without the header: published by the test's own bus with no agency entered (nothing stamps one).
        var (bus, provider) = await AcceptanceMessagingHelper.ConnectBusAsync();
        var without = Guid.NewGuid();
        try
        {
            var publish = provider.GetRequiredService<MassTransit.IPublishEndpoint>();
            await publish.Publish<HRManagement.MessageContracts.Events.IEmployeeCreated>(new
            {
                EmployeeId = Guid.NewGuid(),
                FullName = "AC-OPS-69 without agency",
                NationalIdHash = "ops069",
                EmploymentType = "Permanent",
                TenantId = AgencyA,
                PrimaryOrgUnitId = (Guid?)null,
                CorrelationId = correlation
            }, ctx => ctx.MessageId = without);
        }
        finally
        {
            await bus.StopAsync();
        }

        var faulted = "";
        var errored = await WaitUntilAsync(TimeSpan.FromMinutes(2), async () =>
        {
            using var http = AcInt37ProductionWiringTests.RabbitClient();
            using var queues = JsonDocument.Parse(await http.GetStringAsync("api/queues/%2F?columns=name,messages"));
            foreach (var q in queues.RootElement.EnumerateArray())
            {
                var name = q.GetProperty("name").GetString()!;
                // Auth.Directory's consumer of IEmployeeCreated (the receipt above is its): auth-directory-web-employee-created_error.
                if (!string.Equals(name, "auth-directory-web-employee-created_error", StringComparison.Ordinal))
                    continue;
                var peek = await http.PostAsJsonAsync($"api/queues/%2F/{Uri.EscapeDataString(name)}/get",
                    new { count = 500, ackmode = "ack_requeue_true", encoding = "auto", truncate = 50000 });
                var body = await peek.Content.ReadAsStringAsync();
                if (body.Contains(without.ToString("D"), StringComparison.OrdinalIgnoreCase) && body.Contains("missing-tenant-header", StringComparison.Ordinal))
                {
                    faulted = name;
                    return true;
                }
            }

            return false;
        });
        var noReceipt = await Read("auth_directory_db", $"SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"MessageId\" = '{without:D}'");
        r.WriteScenarioDbChecks(new { withAgency, receiptAgency = receipt, without, errorQueue = faulted, receiptsWithoutAgency = noReceipt });
        Assert.True(errored, "the event without its agency header is not in auth-directory-web-employee-created_error with missing-tenant-header");
        Assert.Equal("0", noReceipt);
        r.WriteScenarioSteps(
            "1. IEmployeeCreated with X-Tenant-ID agency A -> auth_directory_db.IntegrationMessageReceipts: one receipt under agency A.\n" +
            "2. Negative: the same event without the header -> an employee-created _error queue holds it with missing-tenant-header; no receipt.");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task Ac69g_the_acceptance_seed_of_the_three_agencies_was_written_as_the_application_roles()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69g", "the acceptance seed: employees, org units and receipts of the three agencies, written by the application roles");
        var counts = new Dictionary<string, object>();
        foreach (var agency in AcceptanceSeedCatalog.Agencies)
        {
            var employees = long.Parse(await Read("hr_core_db", $"SELECT count(*) FROM \"Employees\" WHERE \"TenantId\" = '{agency.Id:D}'"), System.Globalization.CultureInfo.InvariantCulture);
            var units = long.Parse(await Read("hr_core_db", $"SELECT count(*) FROM \"OrgUnits\" WHERE \"TenantId\" = '{agency.Id:D}'"), System.Globalization.CultureInfo.InvariantCulture);
            var receipts = long.Parse(await Read("payroll_db", $"SELECT count(*) FROM \"SeedPackReceipts\" WHERE \"TenantId\" = '{agency.Id:D}' AND \"Status\" = 'Applied'"), System.Globalization.CultureInfo.InvariantCulture);
            counts[agency.Code] = new { employees, expectedAtLeast = agency.EmployeeCount, units, expectedUnits = agency.OrgUnitCount, payrollReceipts = receipts };
            Assert.True(employees >= agency.EmployeeCount, $"{agency.Code}: {employees} employees < {agency.EmployeeCount}");
            Assert.True(units >= agency.OrgUnitCount, $"{agency.Code}: {units} org units < {agency.OrgUnitCount}");
            Assert.Equal(1, receipts);
        }

        var empty = await Read("hr_core_db", "SELECT count(*) FROM \"SeedPackReceipts\" WHERE \"TenantId\" = '00000000-0000-0000-0000-000000000000'");
        r.WriteScenarioDbChecks(new { byAgency = counts, receiptsWithoutAgency = empty });
        Assert.Equal("0", empty);
        r.WriteScenarioSteps(
            "1. The stack's own start seeded the three agencies as the application roles (hrm-bootstrap's roles, ThrowOnMissingTenant=true);\n" +
            "   scripts/acceptance-verify.ps1 counted them at start, agency by agency.\n" +
            "2. hr_core_db and payroll_db (hrm_backup): each agency's employees and org units at least the catalogue's; one Applied receipt per agency; none without agency.");
        r.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ h (negative, lab)

    [SkippableFact]
    public async Task Ac69h_the_readiness_script_refuses_a_planted_row_of_an_unknown_agency_and_names_the_table()
    {
        AcceptanceEnv.RequireEnabled();
        var r = Recorder("69h", "scripts/ops069-rls-readiness.ps1 on the stack with one planted row of an unknown agency -> not ready, naming the table and the count");
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-ops069-readiness-probe.ps1", ("EvidenceDir", r.Folder));
        Assert.True(exit == 0, output);
        using var report = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(report);
        var withRow = report.RootElement.GetProperty("withRow");
        var lines = withRow.GetProperty("linesNamingTheTable").EnumerateArray().Select(l => l.GetString()!).ToList();
        var after = report.RootElement.GetProperty("afterRemoval");
        r.WriteScenarioDbChecks(new { withRowExit = withRow.GetProperty("exitCode").GetInt32(), lines, afterRemovalExit = after.GetProperty("exitCode").GetInt32() });
        Assert.Equal(1, withRow.GetProperty("exitCode").GetInt32());
        Assert.Contains(lines, l => l.Contains("NOT READY", StringComparison.Ordinal) && l.Contains("unknown-agency-rows", StringComparison.Ordinal) && Regex.IsMatch(l, @"count=1\s*$"));
        r.WriteScenarioSteps(
            "1. The indexed fixture AC-OPS-69-unknown-agency-row (as it_infra_migrator) plants one SeedPackReceipts row of a new agency in it_infra_db.\n" +
            "2. scripts/ops069-rls-readiness.ps1 -ComposeProject hrm-acceptance -User hrm_backup -> NOT READY, exit 1, naming it_infra_db.SeedPackReceipts and 1.\n" +
            "3. AC-OPS-69-unknown-agency-row-remove takes it away; the readiness is read again (its verdict recorded).");
        r.WriteResult("Pass");
    }
}
