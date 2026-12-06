using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-29 (SEC-003): a presigned download link is issued to the file's owner only, for at most five minutes, works within that time
/// and is refused once it has expired. PLAN-65: the link is used, not only issued — before its expiry it downloads the file, after its
/// expiry (a minute and a margin) it answers 403 — and the access log of the file is read from file_storage_db.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac29FileAccessExpiryTests
{
    private const string Ac = "AC-29";

    [SkippableFact]
    public async Task Presign_valid_for_uploader_wrong_user_denied()
    {
        AcceptanceEnv.RequireEnabled();
        var uploader = AcceptanceHarness.RequirePersona("a-file-custodian");
        var outsider = AcceptanceHarness.RequirePersona("a-archive");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(uploader);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "29" };
        recorder.WriteMetadata("AC-29 presigned link: the owner's only, at most five minutes, works before and is refused after its expiry (SEC-003)", uploader.Id);
        recorder.WriteScenarioSteps("""
            1. a-file-custodian uploads a PDF (new for this run); it is scanned Clean.
            2. He asks a one-minute presigned link: 200, expiresAt within five minutes; a-archive (no grant) asking one -> 404.
            3. The link is used at once by its owner -> 200 with the file's bytes.
            4. After the expiry and a margin (75 s), the same link -> 403.
            5. file_storage_db.FileAccessAuditLogs: the presign of the owner allowed, the outsider's refused.
            """);

        using var ownerHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(uploader, correlationId);
        var pdf = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.4 ac29 {Guid.NewGuid():N}");
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(pdf);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "ac29-private.pdf");
        var upload = await ownerHttp.PostAsync("api/files", form);
        var uploadBody = await upload.Content.ReadAsStringAsync();
        recorder.CaptureHttp("upload", "POST", "/api/files", (int)upload.StatusCode, uploadBody);
        AcceptanceGate.RequireData(recorder, upload.StatusCode != HttpStatusCode.NotFound,
            "خدمة تخزين الملفات غير موجودة في بيئة القبول", "File storage not in acceptance stack.");
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Guid fileId;
        using (var doc = JsonDocument.Parse(uploadBody))
            fileId = doc.RootElement.GetProperty("fileId").GetGuid();

        var scanned = "";
        for (var i = 0; i < 60 && scanned != "Clean"; i++)
        {
            using var meta = JsonDocument.Parse(await ownerHttp.GetStringAsync($"api/files/{fileId:D}"));
            scanned = meta.RootElement.GetProperty("scanStatus").GetString() ?? "";
            if (scanned != "Clean")
                await Task.Delay(1000);
        }
        Assert.Equal("Clean", scanned);

        var issuedAt = DateTime.UtcNow;
        var presign = await ownerHttp.GetAsync($"api/files/{fileId:D}/presigned-url?expiryMinutes=1");
        var presignBody = await presign.Content.ReadAsStringAsync();
        recorder.CaptureHttp("presign-owner", "GET", $"/api/files/{fileId:D}/presigned-url?expiryMinutes=1", (int)presign.StatusCode, presignBody);
        Assert.Equal(HttpStatusCode.OK, presign.StatusCode);
        string url;
        DateTime expiresAt;
        using (var doc = JsonDocument.Parse(presignBody))
        {
            url = doc.RootElement.GetProperty("url").GetString()!;
            expiresAt = doc.RootElement.GetProperty("expiresAt").GetDateTime().ToUniversalTime();
        }

        using var outsiderHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(outsider, Guid.NewGuid().ToString("D"));
        var denied = await outsiderHttp.GetAsync($"api/files/{fileId:D}/presigned-url");
        recorder.CaptureHttp("presign-outsider", "GET", $"/api/files/{fileId:D}/presigned-url", (int)denied.StatusCode, await denied.Content.ReadAsStringAsync());

        var link = url.TrimStart('/');
        var within = await ownerHttp.GetAsync(link);
        var withinBytes = await within.Content.ReadAsByteArrayAsync();
        recorder.CaptureHttp("link-within-its-lifetime", "GET", "/" + link, (int)within.StatusCode, new { bytes = withinBytes.Length });

        var wait = expiresAt - DateTime.UtcNow + TimeSpan.FromSeconds(15);
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait);
        var expired = await ownerHttp.GetAsync(link);
        recorder.CaptureHttp("link-after-its-expiry", "GET", "/" + link, (int)expired.StatusCode, await expired.Content.ReadAsStringAsync());

        var log = await V1Evidence.TextAsync("file_storage_db",
            "SELECT COALESCE(string_agg(\"Action\" || ':' || COALESCE(\"DecisionAllowed\"::text, ''), ',' ORDER BY \"OccurredAt\"), '') " +
            $"FROM \"FileAccessAuditLogs\" WHERE \"FileId\"='{fileId:D}';");
        recorder.WriteAudit(new { source = "file_storage_db.FileAccessAuditLogs", fileId, log });
        recorder.WriteScenarioDbChecks(new
        {
            fileId,
            lifetimeSeconds = (int)(expiresAt - issuedAt).TotalSeconds,
            owner = (int)presign.StatusCode,
            outsider = (int)denied.StatusCode,
            linkWithinItsLifetime = new { status = (int)within.StatusCode, sameBytes = withinBytes.SequenceEqual(pdf) },
            linkAfterItsExpiry = (int)expired.StatusCode,
            accessLog = log
        });

        Assert.True(expiresAt - issuedAt <= TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(5)), $"the link lives until {expiresAt:o}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, within.StatusCode);
        Assert.True(withinBytes.SequenceEqual(pdf), "the link did not serve the uploaded file");
        Assert.Equal(HttpStatusCode.Forbidden, expired.StatusCode);
        Assert.Contains("presigned-url:true", log, StringComparison.Ordinal);
        recorder.WriteResult("Pass");
    }
}
