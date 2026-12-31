using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-70 (AC-OPS-70b, c, e, f, and the two halves of AC-34's drill), on the acceptance production-like stack of the
/// prodlike-restore stage. scripts/ci/acceptance-job.ps1 runs the <c>Before_</c> methods, then the drill
/// (scripts/ci/acceptance-restore-drill.ps1: the real backup, every volume deleted, the restore from the off-site copy), then
/// the <c>After_</c> methods. No method deletes a volume of the stack under test: the negatives that need a backup use a
/// repository of their own, and those that need a restored project use a second project of their own, removed at their end.
/// <list type="bullet">
/// <item>Before: an employee with a national number in agency A and two agencies' documents, made through the product, and
/// what the After half will look for (before.json in ACCEPTANCE_RESTORE_DRILL_DIR); b: a wrong hrm_backup password is a
/// failed catalog line and an unhealthy backup; c: a byte flipped between the backup's two halves fails it at verify.</item>
/// <item>After: the employee's national number shown in full to the same user, still unreadable to agency B; each document
/// downloaded with its recorded SHA-256; e: a restore whose key ring is emptied at the operator's resume point never makes
/// HR.Core ready and names the key-ring canary; f: a restored project beside the running stack reaches nothing of it.</item>
/// </list>
/// </summary>
[Trait("Plan", "70")]
[RequiredAcceptance]
public class AcOps70BackupRestoreTests
{
    private const string Ac = "AC-OPS-70";
    private const string Project = "hrm-acceptance";
    private const string Gateway = AcOps39KeycloakDataProtectionTests.Gateway;
    private const string Employer = "central-a";
    private const string OtherAgency = "outsider-b";
    private const string FileUploaderA = "a-file-custodian";
    // No agency B persona holds file-storage: agency B's document goes in through svc-hr-core's service upload with agency B's
    // X-Tenant-ID and comes back through the service content route (as AC-OPS-69b), File.Storage's port being direct.
    private const string FileStorageDirect = "http://localhost:6340";
    // The key ring canary's refusal (EmployeePiiKeyRingCanary, PLAN-39): HR.Core's own words when its ring cannot read the data.
    private const string CanaryMessage = "حلقة مفاتيح حماية البيانات لا تطابق البيانات المخزنة";

    private static readonly string[] AcceptanceFiles =
    [
        "docker-compose.yml", "docker-compose.services.yml", "docker-compose.dev-profiles.yml",
        "docker-compose.full-stack-gateway.yml", "docker-compose.acceptance.yml", "docker-compose.acceptance-prodlike.yml",
    ];

    private static string Root => AcceptanceHarness.RepoRoot;
    private static string? DrillDir => Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_DIR");
    private static string BeforeFile => Path.Combine(DrillDir!, "before.json");

    private static EvidenceRecorder Recorder(string key, string scenario, string persona)
    {
        var recorder = new EvidenceRecorder(Ac, Guid.NewGuid().ToString("D")) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, persona);
        return recorder;
    }

    // ------------------------------------------------------------------------------------------------ helpers

    internal static async Task<(int ExitCode, string Output)> RunAsync(string exe, IDictionary<string, string>? env, TimeSpan timeout, params string[] args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Root,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        if (env is not null)
            foreach (var (k, v) in env)
                psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await p.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            p.Kill(entireProcessTree: true);
            return (-1, $"timed out after {timeout}: {await stdout}{await stderr}");
        }

        return (p.ExitCode, await stdout + await stderr);
    }

    /// <summary>The stack's compose chain, with the restore drill's backup service (its own repository folder).</summary>
    private static Task<(int ExitCode, string Output)> BackupComposeAsync(string drillDir, IDictionary<string, string> env, params string[] args)
    {
        var all = new List<string> { "compose", "-p", Project };
        all.AddRange(AcceptanceHarness.StackEnvArgs);
        foreach (var f in AcceptanceFiles.Append("docker-compose.acceptance-restore.yml"))
            all.AddRange(["-f", f]);
        all.AddRange(["--profile", "full-stack"]);
        all.AddRange(args);
        var withDir = new Dictionary<string, string>(env) { ["HRM_DRILL_DIR"] = drillDir };
        return RunAsync("docker", withDir, TimeSpan.FromMinutes(10), [.. all]);
    }

    /// <summary>A file of a folder Docker made as root, read through the backup image (never as the administrator of anything).</summary>
    private static async Task<string> ReadRootFileAsync(string folder, string path)
    {
        var (exit, output) = await RunAsync("docker", null, TimeSpan.FromMinutes(2), "run", "--rm", "--network", "none",
            "-v", $"{folder}:/d:ro", "--entrypoint", "cat", "hr-backup:local", "/d/" + path);
        Assert.True(exit == 0, $"cannot read {path}: {output}");
        return output;
    }

    private static string NewRestic() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string NewFolder(string name)
    {
        // Outside the repository: Docker makes these folders as root, and BuildKit cannot read root's folders in its context.
        var dir = Path.Combine(Path.GetTempPath(), $"hrm-ops070-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task RemoveRootFolderAsync(string folder)
    {
        // The repository folders are root's (Docker made them): the backup image removes their content, then the folder goes.
        await RunAsync("docker", null, TimeSpan.FromMinutes(2), "run", "--rm", "--network", "none", "-v", $"{folder}:/d",
            "--entrypoint", "find", "hr-backup:local", "/d", "-mindepth", "1", "-delete");
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string NewNationalId() => "70" + Random.Shared.NextInt64(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Token(string html) =>
        WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"(?<v>[^\"]+)\"").Groups["v"].Value);

    private static string FirstOption(string html, string name)
    {
        var select = Regex.Match(html, $"<select[^>]*name=\"{Regex.Escape(name)}\"[^>]*>(?<o>.*?)</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(select.Success, $"no select {name} on the form");
        return Regex.Matches(select.Groups["o"].Value, "<option[^>]*value=\"(?<v>[^\"]+)\"").Select(m => m.Groups["v"].Value).First(v => v.Length > 0);
    }

    private static Dictionary<string, string> EmployeeForm(string html, string nationalId) => new()
    {
        ["__RequestVerificationToken"] = Token(html),
        ["NationalId"] = nationalId,
        ["FirstName"] = "استعادة",
        ["MiddleName"] = "نسخة",
        ["LastName"] = "سبعون",
        ["BirthDate"] = "1991-03-01",
        ["Gender"] = FirstOption(html, "Gender"),
        ["MaritalStatus"] = FirstOption(html, "MaritalStatus"),
        ["PrimaryOrgUnitId"] = FirstOption(html, "PrimaryOrgUnitId"),
        ["HireDate"] = "2021-01-01",
        ["LegalRegimeId"] = FirstOption(html, "LegalRegimeId"),
        ["Cadre"] = Regex.IsMatch(html, "name=\"Cadre\"") ? FirstOption(html, "Cadre") : "Executive",
    };

    /// <summary>A document uploaded through the gateway by a persona, scanned Clean, its stored SHA-256 read back.</summary>
    private static async Task<(Guid Id, string Sha256, byte[] Bytes)> UploadAsync(EvidenceRecorder r, string personaId, string label)
    {
        var persona = AcceptanceHarness.RequirePersona(personaId);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, Guid.NewGuid().ToString("D"));
        var bytes = PdfBytes(label);
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", $"ops070-{label}.pdf");
        var upload = await http.PostAsync("api/files", form);
        var body = await upload.Content.ReadAsStringAsync();
        r.CaptureHttp($"upload-{label}", "POST", "/api/files", (int)upload.StatusCode, body);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Guid id;
        using (var doc = JsonDocument.Parse(body))
            id = doc.RootElement.GetProperty("fileId").GetGuid();
        var scanned = "";
        for (var i = 0; i < 90 && scanned != "Clean"; i++)
        {
            using var meta = JsonDocument.Parse(await http.GetStringAsync($"api/files/{id:D}"));
            scanned = meta.RootElement.GetProperty("scanStatus").GetString() ?? "";
            if (scanned != "Clean")
                await Task.Delay(1000);
        }

        Assert.Equal("Clean", scanned);
        var stored = await V1Evidence.TextAsync("file_storage_db", $"SELECT COALESCE(\"Sha256\", '') FROM \"Files\" WHERE \"Id\" = '{id:D}'");
        return (id, stored.Trim(), bytes);
    }

    private static byte[] PdfBytes(string label) =>
        System.Text.Encoding.UTF8.GetBytes($"%PDF-1.4\n% ops070 {label} {Guid.NewGuid():N}\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");

    private static Task<HttpClient> AgencyBServiceAsync(EvidenceRecorder r) =>
        AcceptanceHarness.CreateServiceClientAsync("svc-hr-core", "file-storage.service-upload", r, AcceptanceSeedIds.AgencyBId, baseUrl: FileStorageDirect);

    /// <summary>Agency B's document through svc-hr-core's service upload (X-Tenant-ID agency B), scanned Clean, its stored SHA-256.</summary>
    private static async Task<(Guid Id, string Sha256, byte[] Bytes)> ServiceUploadAgencyBAsync(EvidenceRecorder r, string label)
    {
        using var service = await AgencyBServiceAsync(r);
        var bytes = PdfBytes(label);
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", $"ops070-{label}.pdf");
        form.Add(new StringContent("CandidateDocument"), "constraintProfile");
        var upload = await service.PostAsync("api/files/service-upload", form);
        var body = await upload.Content.ReadAsStringAsync();
        r.CaptureHttp($"upload-{label}", "POST", "/api/files/service-upload", (int)upload.StatusCode, body);
        Assert.True(upload.IsSuccessStatusCode, $"agency B's upload: {(int)upload.StatusCode} {body}");
        Guid id;
        using (var doc = JsonDocument.Parse(body))
            id = doc.RootElement.GetProperty("fileId").GetGuid();
        var row = "";
        for (var i = 0; i < 180 && !row.EndsWith("|Clean", StringComparison.Ordinal); i++)
        {
            row = (await V1Evidence.TextAsync("file_storage_db", $"SELECT \"TenantId\"::text || '|' || \"ScanStatus\" FROM \"Files\" WHERE \"Id\" = '{id:D}'")).Trim();
            if (!row.EndsWith("|Clean", StringComparison.Ordinal))
                await Task.Delay(1000);
        }

        Assert.Equal($"{AcceptanceSeedIds.AgencyBId:D}|Clean", row);
        var stored = await V1Evidence.TextAsync("file_storage_db", $"SELECT COALESCE(\"Sha256\", '') FROM \"Files\" WHERE \"Id\" = '{id:D}'");
        return (id, stored.Trim(), bytes);
    }

    /// <summary>Agency B's document read back through the service content route with agency B's X-Tenant-ID.</summary>
    private static async Task<(int Status, string Sha256)> ServiceDownloadAgencyBAsync(EvidenceRecorder r, Guid id, string label)
    {
        using var service = await AgencyBServiceAsync(r);
        var got = await service.GetAsync($"api/files/service-upload/{id:D}/content");
        var bytes = await got.Content.ReadAsByteArrayAsync();
        r.CaptureHttp($"download-{label}", "GET", $"/api/files/service-upload/{id:D}/content", (int)got.StatusCode, new { bytes = bytes.Length });
        return ((int)got.StatusCode, got.IsSuccessStatusCode ? Sha256Hex(bytes) : "");
    }

    /// <summary>The document downloaded by its owner through a presigned link: the bytes and their SHA-256.</summary>
    private static async Task<(int Status, string Sha256)> DownloadAsync(EvidenceRecorder r, string personaId, Guid id, string label)
    {
        var persona = AcceptanceHarness.RequirePersona(personaId);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, Guid.NewGuid().ToString("D"));
        var presign = await http.GetAsync($"api/files/{id:D}/presigned-url?expiryMinutes=1");
        var body = await presign.Content.ReadAsStringAsync();
        r.CaptureHttp($"presign-{label}", "GET", $"/api/files/{id:D}/presigned-url", (int)presign.StatusCode, body);
        if (presign.StatusCode != HttpStatusCode.OK)
            return ((int)presign.StatusCode, "");
        string url;
        using (var doc = JsonDocument.Parse(body))
            url = doc.RootElement.GetProperty("url").GetString()!;
        var got = await http.GetAsync(url.TrimStart('/'));
        var bytes = await got.Content.ReadAsByteArrayAsync();
        r.CaptureHttp($"download-{label}", "GET", "/" + url.TrimStart('/').Split('?')[0], (int)got.StatusCode, new { bytes = bytes.Length });
        return ((int)got.StatusCode, got.IsSuccessStatusCode ? Sha256Hex(bytes) : "");
    }

    private static async Task<(int Status, string Html)> EmployeePageAsync(string personaId, string employeeId)
    {
        var (browser, _) = await AcOps39KeycloakDataProtectionTests.BrowserSignInAsync(AcceptanceHarness.RequirePersona(personaId), "/ui/hr-core/");
        var page = await browser.GetAsync($"{Gateway}/ui/hr-core/Employees/Details/{employeeId}");
        return ((int)page.StatusCode, await page.Content.ReadAsStringAsync());
    }

    private sealed record BeforeState(string RunId, string EmployeeId, string NationalId, string FileA, string FileASha256, string FileB, string FileBSha256,
        string ReadinessVerdict, DateTime WrittenUtc);

    private static async Task<string> ReadinessVerdictAsync()
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("ops069-rls-readiness.ps1", ("ComposeProject", Project), ("User", "hrm_backup"));
        var verdict = Regex.Match(output, @"\b(NOT READY|READY)\b").Value;
        return $"{verdict} (exit {exit})";
    }

    // ------------------------------------------------------------------------------------------------ Before

    [SkippableFact]
    public async Task Before_backup_an_employee_with_a_national_number_and_two_agencies_documents_are_made_through_the_product()
    {
        var r = Recorder("70-before", "AC-34 drill, before the backup: an employee with a national number (agency A) and two agencies' documents, made through the product", Employer);
        AcceptanceGate.RequireEnabled(r);
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(DrillDir), "لا يعمل تمرين الاستعادة", "Not in the restore drill's stage (ACCEPTANCE_RESTORE_DRILL_DIR is not set by scripts/ci/acceptance-job.ps1).");

        var (browser, createPage) = await AcOps39KeycloakDataProtectionTests.BrowserSignInAsync(AcceptanceHarness.RequirePersona(Employer), "/ui/hr-core/Employees/Create");
        var nationalId = NewNationalId();
        var created = await browser.PostAsync(Gateway + "/ui/hr-core/Employees/Create", new FormUrlEncodedContent(EmployeeForm(createPage, nationalId)));
        var createdUrl = created.RequestMessage!.RequestUri!.ToString();
        Assert.True(created.IsSuccessStatusCode && createdUrl.Contains("/Employees/Details/", StringComparison.Ordinal),
            $"employee not created ({(int)created.StatusCode} {createdUrl})");
        var employeeId = Regex.Match(createdUrl, "/Employees/Details/(?<id>[0-9a-fA-F-]{36})").Groups["id"].Value;
        var stored = await V1Evidence.TextAsync("hr_core_db", $"SELECT left(\"NationalId\", 5) FROM \"Employees\" WHERE \"Id\" = '{employeeId}'");
        Assert.Equal("CfDJ8", stored.Trim());
        var (status, html) = await EmployeePageAsync(Employer, employeeId);
        Assert.Equal(200, status);
        Assert.Contains(nationalId, html);

        var fileA = await UploadAsync(r, FileUploaderA, "agency-a");
        var fileB = await ServiceUploadAgencyBAsync(r, "agency-b");
        Assert.Equal(Sha256Hex(fileA.Bytes), fileA.Sha256);
        Assert.Equal(Sha256Hex(fileB.Bytes), fileB.Sha256);
        var readiness = await ReadinessVerdictAsync();

        var state = new BeforeState(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_RUN_ID") ?? "", employeeId, nationalId,
            fileA.Id.ToString("D"), fileA.Sha256, fileB.Id.ToString("D"), fileB.Sha256, readiness, DateTime.UtcNow);
        await global::System.IO.File.WriteAllTextAsync(BeforeFile, JsonSerializer.Serialize(state));
        r.WriteScenarioSteps("""
            1. central-a signs in through the gateway (code flow) and creates an employee with a national number: stored protected (CfDJ8...), shown in full on his page.
            2. a-file-custodian (agency A) uploads a document through the gateway; svc-hr-core uploads one for agency B (service upload, X-Tenant-ID agency B); each is scanned Clean inside its agency and its stored SHA-256 equals the bytes'.
            3. The readiness verdict (scripts/ops069-rls-readiness.ps1) is read; what the After half looks for goes to before.json.
            """);
        r.WriteScenarioDbChecks(new { employeeId, storedPrefix = stored.Trim(), fileA = new { id = fileA.Id, fileA.Sha256 }, fileB = new { id = fileB.Id, fileB.Sha256 }, readiness });
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task Before_backup_a_wrong_backup_password_is_a_failed_line_and_an_unhealthy_backup()
    {
        var r = Recorder("70b", "AC-OPS-70b: hrm_backup's password wrong -> a failed catalog line naming the authentication, the health rule and backup-nightly fail", "platform-operator (lab)");
        AcceptanceGate.RequireEnabled(r);
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(DrillDir), "لا يعمل تمرين الاستعادة", "Not in the restore drill's stage.");
        var dir = NewFolder("70b");
        try
        {
            var wrong = "wrong-" + Guid.NewGuid().ToString("N")[..10];
            var env = new Dictionary<string, string> { ["HRM_DRILL_RESTIC_PASSWORD"] = NewRestic() };
            var (exit, output) = await BackupComposeAsync(dir, env, "run", "--rm", "--no-deps", "-e", $"BACKUP_PGPASSWORD={wrong}",
                "--entrypoint", "/opt/hrm-backup/ops070-backup.sh", "hrm-backup");
            Assert.NotEqual(0, exit);
            var line = (await ReadRootFileAsync(dir + "/backup", "backup-catalog.jsonl")).Trim().Split('\n')[^1];
            using var doc = JsonDocument.Parse(line);
            Assert.Equal("failed", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal("stage", doc.RootElement.GetProperty("failedStep").GetString());
            var reason = doc.RootElement.GetProperty("reason").GetString()!;
            Assert.Contains("password authentication failed", reason);
            Assert.DoesNotContain(wrong, line);
            Assert.DoesNotContain(wrong, output);
            // The container's own health check, on that catalog.
            var (health, healthOutput) = await RunAsync("docker", null, TimeSpan.FromMinutes(2), "run", "--rm", "--network", "none",
                "-v", $"{dir}/backup:/backup:ro", "--entrypoint", "/opt/hrm-backup/verify-backup-catalog.sh", "hr-backup:local", "--health");
            Assert.Equal(1, health);
            Assert.StartsWith("backup-nightly: FAIL", healthOutput.Trim());
            r.WriteScenarioSteps("""
                1. hrm-backup (the real image and script) runs once against the stack with a wrong hrm_backup password, into a repository of this test.
                2. Its catalog line: status failed, step stage, the reason names the authentication; the password is in no line and no output.
                3. The container's health check (verify-backup-catalog.sh --health) on that catalog: exit 1, backup-nightly: FAIL.
                The smoke's mapping of that verdict to a failed backup-nightly is proved by Ops070BackupCatalogTests (the smoke's own code, run verbatim).
                """);
            r.WriteScenarioDbChecks(new { exit, catalogLine = JsonSerializer.Deserialize<JsonElement>(line), health, healthLine = healthOutput.Trim() });
            r.WriteResult("Pass");
        }
        finally
        {
            await RemoveRootFolderAsync(dir);
        }
    }

    [SkippableFact]
    public async Task Before_backup_a_byte_flipped_between_the_two_halves_fails_the_backup_at_verify()
    {
        var r = Recorder("70c", "AC-OPS-70c: --stage-only, one byte of a dump flipped, --verify-and-commit -> failed at verify naming the file; no verified snapshot added", "platform-operator (lab)");
        AcceptanceGate.RequireEnabled(r);
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(DrillDir), "لا يعمل تمرين الاستعادة", "Not in the restore drill's stage.");
        var dir = NewFolder("70c");
        try
        {
            var env = new Dictionary<string, string> { ["HRM_DRILL_RESTIC_PASSWORD"] = NewRestic() };
            // A first good run makes the repository (its one verified snapshot).
            var (first, firstOut) = await BackupComposeAsync(dir, env, "run", "--rm", "--no-deps", "--entrypoint", "/opt/hrm-backup/ops070-backup.sh", "hrm-backup");
            Assert.True(first == 0, firstOut);
            var (stage, stageOut) = await BackupComposeAsync(dir, env, "run", "--rm", "--no-deps", "--entrypoint", "/opt/hrm-backup/ops070-backup.sh", "hrm-backup", "--stage-only");
            Assert.True(stage == 0, stageOut);
            // The test flips one byte of hr_core_db's dump in the staging folder (no corruption hook lives in the script).
            var flip = await RunAsync("docker", null, TimeSpan.FromMinutes(2), "run", "--rm", "--network", "none", "-v", $"{dir}/backup:/b",
                "--entrypoint", "bash", "hr-backup:local", "-c",
                "f=/b/staging/set/databases/hr_core_db.dump; b=$(dd if=$f bs=1 skip=100 count=1 2>/dev/null | od -An -tu1 | tr -d ' '); printf \"\\\\$(printf %03o $(( (b + 1) % 256 )))\" | dd of=$f bs=1 seek=100 count=1 conv=notrunc 2>/dev/null; echo flipped");
            Assert.Contains("flipped", flip.Output);
            var (verify, verifyOut) = await BackupComposeAsync(dir, env, "run", "--rm", "--no-deps", "--entrypoint", "/opt/hrm-backup/ops070-backup.sh", "hrm-backup", "--verify-and-commit");
            Assert.NotEqual(0, verify);
            var lines = (await ReadRootFileAsync(dir + "/backup", "backup-catalog.jsonl")).Trim().Split('\n');
            using var last = JsonDocument.Parse(lines[^1]);
            Assert.Equal("failed", last.RootElement.GetProperty("status").GetString());
            Assert.Equal("verify", last.RootElement.GetProperty("failedStep").GetString());
            Assert.Contains("databases/hr_core_db.dump", last.RootElement.GetProperty("reason").GetString());
            var (snaps, snapsOut) = await RunAsync("docker", new Dictionary<string, string> { ["RESTIC_PASSWORD"] = env["HRM_DRILL_RESTIC_PASSWORD"] }, TimeSpan.FromMinutes(2),
                "run", "--rm", "--network", "none", "-e", "RESTIC_PASSWORD", "-v", $"{dir}/backup:/b:ro", "--entrypoint", "restic", "hr-backup:local",
                "-r", "/b/repository", "--no-cache", "--no-lock", "snapshots", "--json", "--tag", "verified");
            Assert.True(snaps == 0, snapsOut);
            var verified = JsonDocument.Parse(snapsOut.Trim()).RootElement.GetArrayLength();
            Assert.Equal(1, verified);
            r.WriteScenarioSteps("""
                1. A first good backup run makes the repository of this test: one verified snapshot.
                2. ops070-backup.sh --stage-only stages a new set; the test flips one byte of databases/hr_core_db.dump in the staging folder.
                3. ops070-backup.sh --verify-and-commit: exit non-zero; the catalog line is failed at verify and names the file.
                4. The repository still holds one verified snapshot: nothing was added.
                """);
            r.WriteScenarioDbChecks(new { verifyExit = verify, catalogLine = JsonSerializer.Deserialize<JsonElement>(lines[^1]), verifiedSnapshots = verified });
            r.WriteResult("Pass");
        }
        finally
        {
            await RemoveRootFolderAsync(dir);
        }
    }

    // ------------------------------------------------------------------------------------------------ After

    private static BeforeState ReadBefore(EvidenceRecorder r)
    {
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(DrillDir) && global::System.IO.File.Exists(BeforeFile),
            "لا توجد بيانات ما قبل النسخ", "before.json of this drill is missing (the Before half did not run in this stage).");
        var state = JsonSerializer.Deserialize<BeforeState>(global::System.IO.File.ReadAllText(BeforeFile))!;
        Assert.Equal(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_RUN_ID"), state.RunId);
        return state;
    }

    [SkippableFact]
    public async Task After_restore_the_employee_shows_its_national_number_in_full_and_stays_behind_its_agency()
    {
        var r = Recorder("70-after-national", "AC-34 drill, after the restore: the employee's national number in full for the same user, nothing for agency B", Employer);
        AcceptanceGate.RequireEnabled(r);
        var state = ReadBefore(r);
        var stored = await V1Evidence.TextAsync("hr_core_db", $"SELECT left(\"NationalId\", 5) FROM \"Employees\" WHERE \"Id\" = '{state.EmployeeId}'");
        var (status, html) = await EmployeePageAsync(Employer, state.EmployeeId);
        var (otherStatus, otherHtml) = await EmployeePageAsync(OtherAgency, state.EmployeeId);
        r.WriteScenarioSteps("""
            1. After every volume was deleted and the stack restored from the off-site copy: central-a signs in again (the restored realm).
            2. The employee made before the backup: still protected at rest (CfDJ8...), shown in full on his page (the restored key ring reads it).
            3. outsider-b (agency B) asks for the same page: not found (row security and the tenant filter survived the restore).
            """);
        r.WriteScenarioDbChecks(new { state.EmployeeId, storedPrefix = stored.Trim(), status, otherStatus });
        Assert.Equal("CfDJ8", stored.Trim());
        Assert.Equal(200, status);
        Assert.Contains(state.NationalId, html);
        Assert.NotEqual(200, otherStatus);
        Assert.DoesNotContain(state.NationalId, otherHtml);
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task After_restore_each_agencys_document_downloads_with_its_recorded_hash()
    {
        var r = Recorder("70-after-documents", "AC-34 drill, after the restore: each agency's document downloaded by its owner with File.Storage's own SHA-256", FileUploaderA);
        AcceptanceGate.RequireEnabled(r);
        var state = ReadBefore(r);
        var storedA = (await V1Evidence.TextAsync("file_storage_db", $"SELECT COALESCE(\"Sha256\", '') FROM \"Files\" WHERE \"Id\" = '{state.FileA}'")).Trim();
        var storedB = (await V1Evidence.TextAsync("file_storage_db", $"SELECT COALESCE(\"Sha256\", '') FROM \"Files\" WHERE \"Id\" = '{state.FileB}'")).Trim();
        var a = await DownloadAsync(r, FileUploaderA, Guid.Parse(state.FileA), "agency-a");
        var b = await ServiceDownloadAgencyBAsync(r, Guid.Parse(state.FileB), "agency-b");
        var crossed = await DownloadAsync(r, FileUploaderA, Guid.Parse(state.FileB), "agency-b-by-agency-a");
        r.WriteScenarioSteps("""
            1. a-file-custodian downloads agency A's document through a presigned link: its SHA-256 equals the one before the backup and File.Storage's record.
            2. svc-hr-core reads agency B's document through the service content route with agency B's X-Tenant-ID: the same SHA-256 three ways.
            3. a-file-custodian asks for agency B's document: refused (the agency wall survived the restore).
            """);
        r.WriteScenarioDbChecks(new
        {
            fileA = new { state.FileA, before = state.FileASha256, stored = storedA, downloaded = a.Sha256, a.Status },
            fileB = new { state.FileB, before = state.FileBSha256, stored = storedB, downloaded = b.Sha256, b.Status },
            crossAgency = crossed.Status
        });
        Assert.Equal(200, a.Status);
        Assert.Equal(state.FileASha256, storedA);
        Assert.Equal(state.FileASha256, a.Sha256);
        Assert.Equal(200, b.Status);
        Assert.Equal(state.FileBSha256, storedB);
        Assert.Equal(state.FileBSha256, b.Sha256);
        Assert.NotEqual(200, crossed.Status);
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task After_restore_the_readiness_verdict_is_the_one_before_the_backup()
    {
        var r = Recorder("70-after-readiness", "AC-34 drill, after the restore: scripts/ops069-rls-readiness.ps1 gives the verdict it gave before the backup", "platform-operator (lab)");
        AcceptanceGate.RequireEnabled(r);
        var state = ReadBefore(r);
        var after = await ReadinessVerdictAsync();
        r.WriteScenarioSteps("1. scripts/ops069-rls-readiness.ps1 on the restored stack (read-only).\n2. Its verdict equals the one read before the backup.");
        r.WriteScenarioDbChecks(new { before = state.ReadinessVerdict, after });
        Assert.Equal(state.ReadinessVerdict, after);
        r.WriteResult("Pass");
    }

    /// <summary>
    /// The stack's tested images under a second project's names (as acceptance-job.ps1's Copy-TestedImages does for the
    /// least-privilege project): Compose names a built service's image after its project, and would otherwise build it — in CI
    /// without the generated build manifest, which failed the restore's start (PR #75's first run of the stage).
    /// </summary>
    private static async Task<List<string>> TagTestedImagesAsync(string project)
    {
        var (_, listed) = await RunAsync("docker", null, TimeSpan.FromMinutes(1), "images", "--format", "{{.Repository}}", "--filter", "reference=hrm-acceptance-*");
        var tags = new List<string>();
        foreach (var image in listed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal))
        {
            var target = project + "-" + image["hrm-acceptance-".Length..] + ":latest";
            var (code, output) = await RunAsync("docker", null, TimeSpan.FromMinutes(1), "tag", image + ":latest", target);
            Assert.True(code == 0, $"docker tag {image} {target}: {output}");
            tags.Add(target);
        }

        Assert.NotEmpty(tags);
        return tags;
    }

    /// <summary>A restore of this drill's off-site copy into a second project of the test's own, beside the running stack.</summary>
    private static async Task<(int ExitCode, string Output, string ResultJson)> RestoreIntoAsync(string project, string workDir, string extraArgs, int waitSeconds)
    {
        await TagTestedImagesAsync(project);
        var result = Path.Combine(workDir, "restore-result.json");
        var drillRepo = Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_REPOSITORY");
        Assert.False(string.IsNullOrEmpty(drillRepo), "ACCEPTANCE_RESTORE_DRILL_REPOSITORY is not set (the drill's off-site repository)");
        var env = new Dictionary<string, string>
        {
            ["RESTIC_PASSWORD"] = Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_KEY") ?? "",
            ["HRM_DRILL_HOLD_JOBS_UNTIL"] = DateTime.UtcNow.AddHours(6).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ["HRM_RESTORE_WAIT_SECONDS"] = waitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var files = string.Join(' ', AcceptanceFiles.Append("docker-compose.acceptance-restore-drill.yml"));
        var args = new List<string> { "scripts/ops070-restore.sh", "--chain", "custom", "--compose-files", files, "--repository", drillRepo!,
            "--project", project, "--target-env", Path.Combine(workDir, "target.env"), "--work-dir", Path.Combine(workDir, "w"), "--result", result };
        args.AddRange(extraArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var (exit, output) = await RunAsync("bash", env, TimeSpan.FromMinutes(30), [.. args]);
        return (exit, output, global::System.IO.File.Exists(result) ? await global::System.IO.File.ReadAllTextAsync(result) : "");
    }

    private static async Task RemoveProjectAsync(string project, string workDir)
    {
        var all = new List<string> { "compose", "-p", project, "--env-file", Path.Combine(workDir, "target.env") };
        foreach (var f in AcceptanceFiles.Append("docker-compose.acceptance-restore-drill.yml"))
            all.AddRange(["-f", f]);
        all.AddRange(["--profile", "full-stack", "down", "--volumes", "--remove-orphans"]);
        await RunAsync("docker", new Dictionary<string, string> { ["HRM_DRILL_HOLD_JOBS_UNTIL"] = "2000-01-01T00:00:00Z" }, TimeSpan.FromMinutes(10), [.. all]);
        // Volumes the restore made before any compose call (the --until volumes run).
        var (_, left) = await RunAsync("docker", null, TimeSpan.FromMinutes(1), "volume", "ls", "-q", "--filter", $"name=^{project}_");
        foreach (var v in left.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            await RunAsync("docker", null, TimeSpan.FromMinutes(1), "volume", "rm", v);
        try { Directory.Delete(workDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        // The project's image names only (the tested images keep their hrm-acceptance-* names).
        var (_, tagged) = await RunAsync("docker", null, TimeSpan.FromMinutes(1), "images", "--format", "{{.Repository}}:{{.Tag}}", "--filter", $"reference={project}-*");
        foreach (var tag in tagged.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            await RunAsync("docker", null, TimeSpan.FromMinutes(1), "rmi", tag);
    }

    [SkippableFact]
    public async Task After_restore_a_restore_whose_key_ring_is_emptied_never_makes_hr_core_ready_and_names_the_canary()
    {
        var r = Recorder("70e", "AC-OPS-70e: the restore stopped after its volumes step, the key ring emptied, resumed: HR.Core never ready, the canary named", "platform-operator (lab)");
        AcceptanceGate.RequireEnabled(r);
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_REPOSITORY")),
            "لا يعمل تمرين الاستعادة", "The drill's off-site repository is not known (ACCEPTANCE_RESTORE_DRILL_REPOSITORY).");
        const string project = "hrm-ops070-e";
        var work = Path.Combine(Path.GetTempPath(), $"hrm-ops070-e-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        try
        {
            var (until, untilOut, _) = await RestoreIntoAsync(project, work, "--until volumes", 300);
            Assert.True(until == 0, untilOut);
            var (empty, emptyOut) = await RunAsync("docker", null, TimeSpan.FromMinutes(2), "run", "--rm", "--network", "none",
                "-v", $"{project}_acceptance_data_protection:/v", "--entrypoint", "find", "hr-backup:local", "/v", "-mindepth", "1", "-delete");
            Assert.True(empty == 0, emptyOut);
            var (resume, resumeOut, resultJson) = await RestoreIntoAsync(project, work, "--from databases --services hr-core-web", 300);
            r.WriteScenarioSteps("""
                1. ops070-restore.sh restores this drill's off-site snapshot into a project of the test's own (hrm-ops070-e) and stops after its volumes step (--until volumes, the operator's resume point).
                2. The test empties the restored key ring (acceptance_data_protection: the one ring of the acceptance chain, HR.Core's among them).
                3. The restore resumes (--from databases) with HR.Core: the databases come back, the bootstrap verifies, the start fails: HR.Core is never ready.
                4. The restore's result names HR.Core's refusal: the key-ring canary's message. The restore has no option that leaves the rings out.
                """);
            r.WriteScenarioDbChecks(new { untilExit = until, resumeExit = resume, result = string.IsNullOrEmpty(resultJson) ? (object)"none" : JsonSerializer.Deserialize<JsonElement>(resultJson) });
            Assert.NotEqual(0, resume);
            Assert.Contains("\"name\":\"start\",\"status\":\"failed\"", resultJson);
            Assert.Contains(CanaryMessage, resultJson + resumeOut);
            r.WriteResult("Pass");
        }
        finally
        {
            await RemoveProjectAsync(project, work);
        }
    }

    [SkippableFact]
    public async Task After_restore_a_restored_project_beside_the_running_stack_reaches_nothing_of_it()
    {
        var r = Recorder("70f", "AC-OPS-70f: a restored project beside the running stack: its own broker, no notification, nothing reaches the source", "platform-operator (lab)");
        AcceptanceGate.RequireEnabled(r);
        AcceptanceGate.RequireData(r, !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_REPOSITORY")),
            "لا يعمل تمرين الاستعادة", "The drill's off-site repository is not known (ACCEPTANCE_RESTORE_DRILL_REPOSITORY).");
        const string project = "hrm-ops070-f";
        var work = Path.Combine(Path.GetTempPath(), $"hrm-ops070-f-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        var dropFolder = Path.Combine(Root, "artifacts", "acceptance", "candidate-notifications");
        var dropBefore = Directory.Exists(dropFolder) ? Directory.GetFiles(dropFolder).Length : 0;
        try
        {
            var (restore, restoreOut, resultJson) = await RestoreIntoAsync(project, work, "--services hr-core-web", 1200);
            Assert.True(restore == 0, restoreOut);
            async Task<string> Peers(string proj) => (await RunAsync("docker", null, TimeSpan.FromMinutes(2), "exec",
                (await RunAsync("docker", null, TimeSpan.FromMinutes(1), "ps", "-q", "--filter", $"label=com.docker.compose.project={proj}", "--filter", "label=com.docker.compose.service=rabbitmq")).Output.Trim(),
                "rabbitmqctl", "--silent", "list_connections", "peer_host")).Output;
            // Only the addresses (a header or a notice is not a peer).
            static List<string> Ips(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => IPAddress.TryParse(p, out _)).ToList();
            async Task<string> Subnet(string network) => (await RunAsync("docker", null, TimeSpan.FromMinutes(1), "network", "inspect", "-f", "{{range .IPAM.Config}}{{.Subnet}}{{end}}", network)).Output.Trim();
            var sourceSubnet = await Subnet($"{Project}_default");
            var drillSubnet = await Subnet($"{project}_default");
            // The drill's HR.Core opens its own broker connection once its bus is up (a busy host delays it): up to three minutes.
            var drillPeers = await Peers(project);
            for (var i = 0; i < 18 && Ips(drillPeers).Count == 0; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                drillPeers = await Peers(project);
            }

            var sourcePeers = await Peers(Project);
            var core = (await RunAsync("docker", null, TimeSpan.FromMinutes(1), "ps", "-q", "--filter", $"label=com.docker.compose.project={project}", "--filter", "label=com.docker.compose.service=hr-core-web")).Output.Trim();
            var drillPg = (await RunAsync("docker", null, TimeSpan.FromMinutes(1), "ps", "-q", "--filter", $"label=com.docker.compose.project={project}", "--filter", "label=com.docker.compose.service=postgresql")).Output.Trim();
            // The drill's own database, read as hrm_backup (never the administrator): the candidate notifications by status, now and
            // after a minute and a half (more than the dispatcher's cycle): those that would have gone out are counted and left.
            const string byStatus = "SELECT COALESCE(string_agg(s || ':' || n, ',' ORDER BY s), '') FROM (SELECT \"Status\"::text AS s, count(*) AS n FROM \"CandidateNotifications\" GROUP BY 1) t";
            var notificationsAtStart = (await AcceptanceMessagingHelper.RunStackPsqlAsync(drillPg, "hr_core_db", byStatus)).Output.Trim();
            await Task.Delay(TimeSpan.FromSeconds(90));
            var notificationsLater = (await AcceptanceMessagingHelper.RunStackPsqlAsync(drillPg, "hr_core_db", byStatus)).Output.Trim();
            var logs = (await RunAsync("docker", null, TimeSpan.FromMinutes(1), "logs", core)).Output;
            var sentLines = Regex.Matches(logs, "Candidate notifications: sent [1-9]").Count;
            var dropAfter = Directory.Exists(dropFolder) ? Directory.GetFiles(dropFolder).Length : 0;
            r.WriteScenarioSteps("""
                1. ops070-restore.sh restores this drill's off-site snapshot into hrm-ops070-f beside the running stack, with docker-compose.acceptance-restore-drill.yml: no published port, no FileDrop bind, notifications off, the time-driven jobs off or held.
                2. Each broker's connections come from its own project's network only: the running stack's broker has none from the drill, the drill's none from the stack.
                3. HR.Core of the drill logs no sent notification; its candidate notifications by status are the same after a minute and a half (counted and left); the running stack's FileDrop folder gained no file from it.
                """);
            r.WriteScenarioDbChecks(new
            {
                sourceSubnet,
                drillSubnet,
                sourcePeers = sourcePeers.Trim(),
                drillPeers = drillPeers.Trim(),
                sentLines,
                dropBefore,
                dropAfter,
                notificationsAtStart,
                notificationsLater,
                result = string.IsNullOrEmpty(resultJson) ? (object)"none" : JsonSerializer.Deserialize<JsonElement>(resultJson)
            });
            Assert.False(string.IsNullOrEmpty(sourceSubnet) || string.IsNullOrEmpty(drillSubnet));
            Assert.NotEqual(sourceSubnet, drillSubnet);
            Assert.NotEmpty(Ips(drillPeers));
            Assert.All(Ips(drillPeers), p => Assert.True(InSubnet(p, drillSubnet), $"the drill's broker has a connection from {p}, outside its project ({drillSubnet})"));
            Assert.All(Ips(sourcePeers), p => Assert.False(InSubnet(p, drillSubnet), $"the stack's broker has a connection from the drill ({p})"));
            Assert.Equal(0, sentLines);
            Assert.Equal(dropBefore, dropAfter);
            Assert.Equal(notificationsAtStart, notificationsLater);
            r.WriteResult("Pass");
        }
        finally
        {
            await RemoveProjectAsync(project, work);
        }
    }

    private static bool InSubnet(string ip, string cidr)
    {
        var parts = cidr.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(ip, out var address) || !IPAddress.TryParse(parts[0], out var network))
            return false;
        var bits = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        var a = address.GetAddressBytes();
        var n = network.GetAddressBytes();
        if (a.Length != n.Length)
            return false;
        for (var i = 0; i < a.Length; i++)
        {
            var take = Math.Clamp(bits - (i * 8), 0, 8);
            var mask = (byte)(0xFF << (8 - take));
            if ((a[i] & mask) != (n[i] & mask))
                return false;
        }

        return true;
    }
}
