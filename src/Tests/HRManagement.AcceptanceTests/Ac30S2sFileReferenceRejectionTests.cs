using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-30 (IAM-004): a service may add a reference to a file only with the reference scope. svc-hr-core with the scope adds one;
/// svc-payroll, which holds no File.Storage scope, cannot obtain a token File.Storage accepts (the audience api-file-storage comes
/// with that scope only), so its call is refused as unauthenticated (401) and adds nothing. PLAN-65: the calls made here to File.Storage directly (as a service calls
/// it, not through the gateway), "no side effect" proved in C# by the file's references counted in file_storage_db before, after the
/// allowed call and after the refused one; a new file for each run.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac30S2sFileReferenceRejectionTests
{
    private const string Ac = "AC-30";
    private const string FileStorageDirect = "http://localhost:6340";

    [SkippableFact]
    public async Task Rogue_service_token_rejected_without_new_reference()
    {
        AcceptanceEnv.RequireEnabled();
        var custodian = AcceptanceHarness.RequirePersona("a-file-custodian");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(custodian);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "30" };
        recorder.WriteMetadata("AC-30 a file reference needs the reference scope: allowed with it, refused without it and nothing written (IAM-004)", custodian.Id);
        recorder.WriteScenarioSteps("""
            1. a-file-custodian uploads a PDF (new for this run) through the gateway.
            2. file_storage_db.FileReferences of the file: counted before.
            3. svc-hr-core with scope file-storage.references POSTs /api/files/{id}/references to File.Storage -> 200; one more reference.
            4. svc-payroll (no File.Storage scope, so no api-file-storage audience) POSTs the same -> 401; the count is unchanged.
            """);

        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(custodian, correlationId);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"%PDF-1.4 ac30 {Guid.NewGuid():N}"))
        { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf") } }, "file", "ac30-seed.pdf");
        var upload = await http.PostAsync("api/files", form);
        var uploadBody = await upload.Content.ReadAsStringAsync();
        recorder.CaptureHttp("upload", "POST", "/api/files", (int)upload.StatusCode, uploadBody);
        AcceptanceGate.RequireData(recorder, upload.StatusCode != HttpStatusCode.NotFound, "خدمة تخزين الملفات غير منشورة", "File storage not deployed.");
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Guid fileId;
        using (var doc = JsonDocument.Parse(uploadBody))
            fileId = doc.RootElement.GetProperty("fileId").GetGuid();

        var countSql = $"SELECT count(*) FROM \"FileReferences\" WHERE \"FileId\"='{fileId:D}';";
        var before = await V1Evidence.CountAsync("file_storage_db", countSql);

        using var allowed = await AcceptanceHarness.CreateServiceClientAsync("svc-hr-core", "file-storage.references", recorder, AcceptanceSeedIds.AgencyAId, baseUrl: FileStorageDirect);
        var valid = await allowed.PostAsJsonAsync($"api/files/{fileId:D}/references", new { holderKey = $"HR.Core:Employee:ac30-{fileId:N}:FileId" });
        recorder.CaptureHttp("reference-with-the-scope", "POST", $"/api/files/{fileId:D}/references", (int)valid.StatusCode, await valid.Content.ReadAsStringAsync());
        var afterValid = await V1Evidence.CountAsync("file_storage_db", countSql);

        using var rogue = await AcceptanceHarness.CreateServiceClientAsync("svc-payroll", null, recorder, AcceptanceSeedIds.AgencyAId, baseUrl: FileStorageDirect);
        var refused = await rogue.PostAsJsonAsync($"api/files/{fileId:D}/references", new { holderKey = $"Payroll:Employee:ac30-{fileId:N}:FileId" });
        recorder.CaptureHttp("reference-without-the-scope", "POST", $"/api/files/{fileId:D}/references", (int)refused.StatusCode, await refused.Content.ReadAsStringAsync());
        var afterRefused = await V1Evidence.CountAsync("file_storage_db", countSql);

        recorder.WriteScenarioDbChecks(new
        {
            source = "file_storage_db.FileReferences",
            fileId,
            before,
            afterTheAllowedCall = afterValid,
            afterTheRefusedCall = afterRefused,
            allowed = (int)valid.StatusCode,
            refused = (int)refused.StatusCode
        });

        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal(before + 1, afterValid);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal(afterValid, afterRefused);
        recorder.WriteResult("Pass");
    }
}
