using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.E2E;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68, AC-V1T-68b and c: the two scenarios that need the prod-like stack's gateway, HR.Core and File.Storage. Nothing here writes a
/// row by SQL: the only writes are the upload of one file through the API (c) and the rows the services write for the requests.
/// </summary>
[Trait("Plan", "68")]
public sealed partial class AcV1T68WaveOneTailTests
{
    private const string Gateway = "hr-gateway";
    private const string FileStorage = "file-storage-web";
    private const string EmployeesLookup = "api/hr-core/api/lookup/employees?page=1&pageSize=50";

    private static readonly Regex TenantHeaderSample = new(
        "^" + Regex.Escape(TenantResolution.CounterName) + @"\{[^}]*caller=""(?<caller>[^""]+)""[^}]*\}\s+(?<value>\S+)",
        RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac68b_the_gateway_takes_the_tenant_header_from_a_service_account_only()
    {
        var s = Start("68b",
            "AC-V1T-68b: the tenant header (D-68-2). A user who names another agency in X-Tenant-ID sees his own agency only and the " +
            "gateway's audit row says why; a service account still names its tenant by header; negative: a user without a tenant claim " +
            "who names an agency sees nothing of it, and an anonymous caller is refused; the gateway's counter of header-sourced tenants " +
            "moves for no user and no anonymous caller",
            "central-a, negative-no-tenant, anonymous, svc-payroll (client credentials)");
        s.WriteScenarioSteps("""
            1. The gateway's container runs with TenantResolution__AcceptHeaderFrom=ServiceAccountsOnly; its /metrics answers; the counter
               tenant_header_resolution_total{caller} is read before.
            2. central-a (tenant AGENCY-A) GET /api/hr-core/api/lookup/employees with X-Tenant-ID of AGENCY-B -> 200; every employee the
               answer names is of AGENCY-A (read back from hr_core_db by id); the audit row: tenant AGENCY-A, reason
               client-tenant-header-ignored.
            3. central-a GET /api/hr-core/api/lookup/employees/{an AGENCY-B employee} with X-Tenant-ID of AGENCY-B -> 403 or 404.
            4. Negative: negative-no-tenant (no tenant claim) with X-Tenant-ID of AGENCY-A -> 403 (the gateway's tenant barrier), or 200
               with no item, or 404; the audit row's reason is client-tenant-header-ignored.
            5. Negative: no token, X-Tenant-ID of AGENCY-A -> 401, or a redirect to the identity provider's sign-in; no item.
            6. svc-payroll (scope hr-core.lookup) straight to HR.Core with X-Tenant-ID of AGENCY-A -> 200, the service record of br1's
               employee; with AGENCY-B -> 404 (the service still takes a service account's header).
            7. The counter after: no change for caller user, anonymous or platform-admin.
            """);

        var setting = await Sep62Stack.EnvironmentAsync(Gateway, "TenantResolution__AcceptHeaderFrom");
        var before = await TenantHeaderCountsAsync();

        // 2. A user names another agency.
        var central = AcceptanceHarness.RequirePersona("central-a");
        var centralCorrelation = Guid.NewGuid().ToString("D");
        using var centralHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(central, centralCorrelation);
        var (listStatus, listBody) = await GetWithTenantAsync(centralHttp, EmployeesLookup, AcceptanceSeedIds.AgencyBId);
        s.CaptureHttp("central-a-names-agency-b", "GET", "/" + EmployeesLookup, (int)listStatus);
        var listed = ItemIds(listBody);
        var listedTenants = new Dictionary<Guid, string>();
        foreach (var id in listed)
            listedTenants[id] = await V1Evidence.EmployeeTenantAsync(id);
        var centralAudit = await V1Evidence.GatewayAuditAsync(centralCorrelation, "/api/hr-core/api/lookup/employees", (int)listStatus);

        // 3. ... and asks for one of that agency's employees by id.
        var otherAgencyEmployee = await V1Evidence.TextAsync(V1Evidence.CoreDb,
            $"SELECT COALESCE((SELECT \"Id\"::text FROM \"Employees\" WHERE \"TenantId\"='{AcceptanceSeedIds.AgencyBId:D}' ORDER BY \"Id\" LIMIT 1), '');");
        AcceptanceGate.RequireData(s, Guid.TryParse(otherAgencyEmployee, out var agencyBEmployee),
            "لا يوجد موظف في الجهة B في بيانات القبول", "No AGENCY-B employee in the acceptance seed.");
        var (detailStatus, _) = await GetWithTenantAsync(centralHttp, $"api/hr-core/api/lookup/employees/{agencyBEmployee:D}", AcceptanceSeedIds.AgencyBId);
        s.CaptureHttp("central-a-reads-an-agency-b-employee", "GET", "/api/hr-core/api/lookup/employees/{agency-b employee}", (int)detailStatus);

        // 4. A user without a tenant claim names an agency.
        var noTenant = AcceptanceHarness.RequirePersona("negative-no-tenant");
        var noTenantCorrelation = Guid.NewGuid().ToString("D");
        using var noTenantHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(noTenant, noTenantCorrelation);
        var (noTenantStatus, noTenantBody) = await GetWithTenantAsync(noTenantHttp, EmployeesLookup, AcceptanceSeedIds.AgencyAId);
        s.CaptureHttp("no-tenant-names-agency-a", "GET", "/" + EmployeesLookup, (int)noTenantStatus);
        var noTenantItems = noTenantStatus == HttpStatusCode.OK ? ItemIds(noTenantBody).Count : 0;
        var noTenantAudit = await V1Evidence.GatewayAuditAsync(noTenantCorrelation, "/api/hr-core/api/lookup/employees", (int)noTenantStatus);

        // 5. No token at all: the first answer, not where a redirect leads (the gateway sends an anonymous caller to sign in).
        using var anonymousHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(E2eEnv.BaseUrl.TrimEnd('/') + "/")
        };
        using var anonymousRequest = new HttpRequestMessage(HttpMethod.Get, EmployeesLookup);
        anonymousRequest.Headers.Add("X-Tenant-ID", AcceptanceSeedIds.AgencyAId.ToString("D"));
        using var anonymousAnswer = await anonymousHttp.SendAsync(anonymousRequest);
        var anonymousStatus = anonymousAnswer.StatusCode;
        var anonymousItems = ItemIds(await anonymousAnswer.Content.ReadAsStringAsync()).Count;
        var anonymousTo = anonymousAnswer.Headers.Location?.AbsolutePath ?? "";
        s.CaptureHttp("anonymous-names-agency-a", "GET", "/" + EmployeesLookup, (int)anonymousStatus, new { location = anonymousTo, items = anonymousItems });

        // 6. A service account names its tenant, straight to HR.Core.
        var serviceRecord = $"api/internal/employees/{AcceptanceSeedIds.EmpBr1Id:D}/service-record";
        using var serviceA = await AcceptanceHarness.CreateServiceClientAsync("svc-payroll", ServiceScopes.HrCoreLookup, s, AcceptanceSeedIds.AgencyAId);
        using var ownTenant = await serviceA.GetAsync(serviceRecord);
        var ownTenantBody = await ownTenant.Content.ReadAsStringAsync();
        s.CaptureHttp("svc-payroll-agency-a", "GET", "/" + serviceRecord, (int)ownTenant.StatusCode);
        var namedEmployee = ownTenant.IsSuccessStatusCode && JsonDocument.Parse(ownTenantBody).RootElement.TryGetProperty("employeeId", out var employeeId)
            ? employeeId.GetString() : null;
        using var serviceB = await AcceptanceHarness.CreateServiceClientAsync("svc-payroll", ServiceScopes.HrCoreLookup, s, AcceptanceSeedIds.AgencyBId);
        using var otherTenant = await serviceB.GetAsync(serviceRecord);
        s.CaptureHttp("svc-payroll-agency-b", "GET", "/" + serviceRecord, (int)otherTenant.StatusCode);

        // 7. The counter after its scrape cache has passed.
        await Task.Delay(TimeSpan.FromSeconds(3));
        var after = await TenantHeaderCountsAsync();
        double Moved(string caller) => after.Counts.GetValueOrDefault(caller) - before.Counts.GetValueOrDefault(caller);

        s.WriteAudit(new
        {
            source = "gateway_audit_db.gateway_audit_entries",
            centralA = new { status = centralAudit.GetValueOrDefault("status"), tenantId = centralAudit.GetValueOrDefault("tenantId"), reason = centralAudit.GetValueOrDefault("reason") },
            noTenant = new { status = noTenantAudit.GetValueOrDefault("status"), tenantId = noTenantAudit.GetValueOrDefault("tenantId"), reason = noTenantAudit.GetValueOrDefault("reason") }
        });
        s.WriteScenarioDbChecks(new
        {
            gatewaySetting = setting,
            metricsAnswered = before.Answered && after.Answered,
            counterBefore = before.Counts,
            counterAfter = after.Counts,
            centralA = new
            {
                status = (int)listStatus,
                listed = listed.Count,
                ofAgencyA = listedTenants.Values.Count(t => t == AcceptanceSeedIds.AgencyAId.ToString("D")),
                agencyBEmployeeById = (int)detailStatus
            },
            noTenant = new { status = (int)noTenantStatus, items = noTenantItems },
            anonymous = new { status = (int)anonymousStatus, location = anonymousTo, items = anonymousItems },
            serviceAccount = new { agencyA = (int)ownTenant.StatusCode, employeeNamed = namedEmployee == AcceptanceSeedIds.EmpBr1Id.ToString("D"), agencyB = (int)otherTenant.StatusCode }
        });

        Assert.Equal(nameof(TenantHeaderSource.ServiceAccountsOnly), setting);
        Assert.True(before.Answered && after.Answered, "the gateway's /metrics did not answer");
        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.NotEmpty(listed);
        Assert.All(listedTenants, pair => Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), pair.Value));
        Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), centralAudit.GetValueOrDefault("tenantId"));
        Assert.Equal(TenantResolution.ClientHeaderIgnoredReason, centralAudit.GetValueOrDefault("reason"));
        Assert.Contains((int)detailStatus, new[] { 403, 404 });
        Assert.True(noTenantStatus is HttpStatusCode.Forbidden or HttpStatusCode.NotFound || (noTenantStatus == HttpStatusCode.OK && noTenantItems == 0),
            $"a user without a tenant claim who named AGENCY-A got {(int)noTenantStatus} with {noTenantItems} item(s)");
        Assert.Equal(TenantResolution.ClientHeaderIgnoredReason, noTenantAudit.GetValueOrDefault("reason"));
        // Refused (401), or sent to the identity provider's sign-in (302 to its authorization endpoint); never an answer with items.
        Assert.True(anonymousStatus == HttpStatusCode.Unauthorized
                    || (anonymousStatus == HttpStatusCode.Redirect && anonymousTo.EndsWith("/protocol/openid-connect/auth", StringComparison.Ordinal)),
            $"an anonymous caller who named AGENCY-A got {(int)anonymousStatus} (to '{anonymousTo}')");
        Assert.Equal(0, anonymousItems);
        Assert.Equal(HttpStatusCode.OK, ownTenant.StatusCode);
        Assert.Equal(AcceptanceSeedIds.EmpBr1Id.ToString("D"), namedEmployee);
        Assert.Equal(HttpStatusCode.NotFound, otherTenant.StatusCode);
        Assert.Equal(0d, Moved(TenantCallerKind.User));
        Assert.Equal(0d, Moved(TenantCallerKind.Anonymous));
        Assert.Equal(0d, Moved(TenantCallerKind.PlatformAdmin));
        s.WriteResult("Pass");
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetWithTenantAsync(HttpClient http, string path, Guid tenant)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Tenant-ID", tenant.ToString("D"));
        using var response = await http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static List<Guid> ItemIds(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith('{'))
            return [];
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return [];
        return items.EnumerateArray()
            .Select(item => item.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var guid) ? guid : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
    }

    /// <summary>The gateway's whole /metrics text, read inside its container (empty when it did not answer).</summary>
    private static async Task<string> GatewayMetricsAsync()
    {
        var container = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync(Gateway);
        var (_, output) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "exec", container, "sh", "-c", "curl -s http://localhost:8080/metrics || true");
        return output;
    }

    /// <summary><c>tenant_header_resolution_total</c> by caller (a caller never counted is absent), and whether /metrics answered.</summary>
    private static async Task<(bool Answered, Dictionary<string, double> Counts)> TenantHeaderCountsAsync()
    {
        var metrics = await GatewayMetricsAsync();
        var counts = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match sample in TenantHeaderSample.Matches(metrics))
        {
            if (double.TryParse(sample.Groups["value"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                counts[sample.Groups["caller"].Value] = counts.GetValueOrDefault(sample.Groups["caller"].Value) + value;
        }
        return (metrics.Contains("# TYPE ", StringComparison.Ordinal), counts);
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac68c_a_file_link_works_and_its_token_is_in_no_audit_row_no_log_and_no_metric()
    {
        var s = Start("68c",
            "AC-V1T-68c: the link token (D-68-3). A Local provider download link serves its file through the gateway; the gateway's audit " +
            "row keeps the path with the token's segment redacted; the token is in no row of gateway_audit_db (old rows included) or of " +
            "File.Storage's access log, in no line the gateway or File.Storage logged since the scenario began, and in no metric",
            "a-file-custodian");
        s.WriteScenarioSteps("""
            1. a-file-custodian uploads a PDF (new for this run) through the gateway; it is scanned Clean.
            2. He asks a one-minute link and uses it at once -> 200 with the file's bytes.
            3. The gateway's audit row of the link request: path /api/files/links/[redacted].
            4. gateway_audit_db: no row of gateway_audit_entries whose path names a link without [redacted]; the token's two parts are in
               no field of gateway_audit_entries, security_audit_events, or file_storage_db.FileAccessAuditLogs (compared by their
               SHA-256 inside PostgreSQL: the token never leaves the test, and the evidence keeps counts only).
            5. The logs of hr-gateway and file-storage-web since the scenario began, and the gateway's /metrics: the token's parts are
               in none of them.
            """);

        var since = DateTime.UtcNow.AddSeconds(-2);
        var custodian = AcceptanceHarness.RequirePersona("a-file-custodian");
        var correlation = Guid.NewGuid().ToString("D");
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(custodian, correlation);

        var pdf = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.4 v1t68c {Guid.NewGuid():N}");
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(pdf);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "v1t68c.pdf");
        using var upload = await http.PostAsync("api/files", form);
        var uploadBody = await upload.Content.ReadAsStringAsync();
        s.CaptureHttp("upload", "POST", "/api/files", (int)upload.StatusCode);
        AcceptanceGate.RequireData(s, upload.StatusCode != HttpStatusCode.NotFound,
            "خدمة تخزين الملفات غير موجودة في بيئة القبول", "File storage not in acceptance stack.");
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var fileId = JsonDocument.Parse(uploadBody).RootElement.GetProperty("fileId").GetGuid();

        var scanned = "";
        for (var i = 0; i < 60 && scanned != "Clean"; i++)
        {
            using var meta = JsonDocument.Parse(await http.GetStringAsync($"api/files/{fileId:D}"));
            scanned = meta.RootElement.GetProperty("scanStatus").GetString() ?? "";
            if (scanned != "Clean")
                await Task.Delay(1000);
        }
        Assert.Equal("Clean", scanned);

        using var presign = await http.GetAsync($"api/files/{fileId:D}/presigned-url?expiryMinutes=1");
        var presignBody = await presign.Content.ReadAsStringAsync();
        s.CaptureHttp("presign", "GET", $"/api/files/{fileId:D}/presigned-url?expiryMinutes=1", (int)presign.StatusCode);
        Assert.Equal(HttpStatusCode.OK, presign.StatusCode);
        var url = JsonDocument.Parse(presignBody).RootElement.GetProperty("url").GetString() ?? "";
        const string linkPrefix = "/api/files/links/";
        var at = url.IndexOf(linkPrefix, StringComparison.OrdinalIgnoreCase);
        Assert.True(at >= 0, "the link is not a Local provider link of /api/files/links/");
        var token = url[(at + linkPrefix.Length)..].Split('?', '#')[0];
        var parts = token.Split('.');
        Assert.Equal(2, parts.Length);

        using var download = await http.GetAsync(url[at..].TrimStart('/'));
        var bytes = await download.Content.ReadAsByteArrayAsync();
        s.CaptureHttp("link", "GET", "/api/files/links/[redacted]", (int)download.StatusCode, new { bytes = bytes.Length });

        var audit = await V1Evidence.GatewayAuditAsync(correlation, linkPrefix, (int)download.StatusCode);

        var digests = string.Join(",", parts.Select(part => "'" + Sha256Hex(part) + "'"));
        long Count(string text) => long.Parse(text.Trim().Length == 0 ? "0" : text.Trim(), CultureInfo.InvariantCulture);
        var unredactedRows = Count(await V1Evidence.TextAsync(V1Evidence.AuditDb,
            "SELECT count(*) FROM gateway_audit_entries WHERE \"Path\" ~* '/api/files/links(/|%2f)[^/?#]' " +
            "AND \"Path\" !~* '/api/files/links(/|%2f)\\[redacted\\]';"));
        var tokenInAuditEntries = Count(await V1Evidence.TextAsync(V1Evidence.AuditDb,
            "SELECT count(*) FROM gateway_audit_entries g, " +
            "regexp_matches(concat_ws(' ', g.\"Path\", g.\"QueryString\", g.\"Reason\", g.\"ResourceId\", g.\"UserAgent\"), '[A-Za-z0-9_-]+', 'g') m " +
            $"WHERE encode(sha256(convert_to(m[1], 'UTF8')), 'hex') IN ({digests});"));
        var tokenInSecurityEvents = Count(await V1Evidence.TextAsync(V1Evidence.AuditDb,
            "SELECT count(*) FROM security_audit_events e, regexp_matches(e::text, '[A-Za-z0-9_-]+', 'g') m " +
            $"WHERE encode(sha256(convert_to(m[1], 'UTF8')), 'hex') IN ({digests});"));
        var tokenInFileAccessLog = Count(await V1Evidence.TextAsync("file_storage_db",
            $"SELECT count(*) FROM \"FileAccessAuditLogs\" l, regexp_matches(l::text, '[A-Za-z0-9_-]+', 'g') m WHERE l.\"FileId\"='{fileId:D}' " +
            $"AND encode(sha256(convert_to(m[1], 'UTF8')), 'hex') IN ({digests});"));
        var linkUses = await V1Evidence.TextAsync("file_storage_db",
            $"SELECT count(*) FROM \"FileAccessAuditLogs\" WHERE \"FileId\"='{fileId:D}' AND \"Action\"='presigned-link';");

        var gatewayLog = await Sep62Stack.LogsAsync(Gateway, since);
        var fileStorageLog = await Sep62Stack.LogsAsync(FileStorage, since);
        var metrics = await GatewayMetricsAsync();
        int Occurrences(string text) => parts.Sum(part => Regex.Matches(text, Regex.Escape(part), RegexOptions.None, TimeSpan.FromSeconds(5)).Count);

        s.WriteAudit(new { source = "gateway_audit_db.gateway_audit_entries", status = audit.GetValueOrDefault("status"), path = audit.GetValueOrDefault("path") });
        s.WriteScenarioDbChecks(new
        {
            fileId,
            link = new { status = (int)download.StatusCode, sameBytes = bytes.SequenceEqual(pdf) },
            auditPath = audit.GetValueOrDefault("path"),
            gatewayAuditDb = new { unredactedLinkRows = unredactedRows, tokenInEntries = tokenInAuditEntries, tokenInSecurityEvents },
            fileStorageDb = new { tokenInAccessLog = tokenInFileAccessLog, linkUses = linkUses.Trim() },
            logs = new
            {
                gateway = new { lines = gatewayLog.Split('\n').Length, token = Occurrences(gatewayLog), redactedLinkLines = Regex.Matches(gatewayLog, Regex.Escape(linkPrefix + PathSegmentRedactor.Placeholder), RegexOptions.None, TimeSpan.FromSeconds(5)).Count },
                fileStorage = new { lines = fileStorageLog.Split('\n').Length, token = Occurrences(fileStorageLog) }
            },
            metrics = new { answered = metrics.Contains("# TYPE ", StringComparison.Ordinal), token = Occurrences(metrics) }
        });

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.True(bytes.SequenceEqual(pdf), "the link did not serve the uploaded file");
        Assert.Equal(linkPrefix + PathSegmentRedactor.Placeholder, audit.GetValueOrDefault("path"));
        Assert.Equal(0, unredactedRows);
        Assert.Equal(0, tokenInAuditEntries);
        Assert.Equal(0, tokenInSecurityEvents);
        Assert.Equal(0, tokenInFileAccessLog);
        Assert.Equal("1", linkUses.Trim());
        Assert.Equal(0, Occurrences(gatewayLog));
        Assert.Equal(0, Occurrences(fileStorageLog));
        Assert.True(metrics.Contains("# TYPE ", StringComparison.Ordinal), "the gateway's /metrics did not answer");
        Assert.Equal(0, Occurrences(metrics));
        s.WriteResult("Pass");
    }

    private static string Sha256Hex(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
