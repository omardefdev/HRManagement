using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-28: an uploaded file is scanned before anyone may download it: a clean file becomes Clean and downloads; the EICAR test file
/// becomes Infected and its download is refused. PLAN-65: the uploads, the polls and the downloads made here through the gateway, and
/// the verdicts read from file_storage_db (Files, FileScanResults) — no script's exit code.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac28FileScanTests
{
    private const string Ac = "AC-28";
    private const string FilesDb = "file_storage_db";
    private static readonly byte[] CleanPdf = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    private const string Eicar = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

    [SkippableFact]
    public async Task Live_file_scan_script_produces_evidence()
    {
        AcceptanceEnv.RequireEnabled();
        var custodian = AcceptanceHarness.RequirePersona("a-file-custodian");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(custodian);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "28" };
        recorder.WriteMetadata("AC-28 file scan: clean downloads, EICAR is Infected and refused (FILE-002)", custodian.Id);
        recorder.WriteScenarioSteps("""
            Persona a-file-custodian.
            1. POST /api/files a clean PDF; GET /api/files/{id} until scanStatus Clean (60 s); download -> 200.
            2. POST /api/files the same PDF with the EICAR signature; until Infected; download -> 409 (refused, never served).
            3. file_storage_db: each file's ScanStatus and its FileScanResults row (outcome, threat, scanner).
            """);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(custodian, correlationId);

        var clean = await UploadAsync(http, recorder, "clean", CleanPdf, "clean.pdf");
        var cleanStatus = await UntilScannedAsync(http, clean, "Clean");
        var cleanDownload = await http.GetAsync($"api/files/{clean:D}/download");
        recorder.CaptureHttp("download-clean", "GET", $"/api/files/{clean:D}/download", (int)cleanDownload.StatusCode, null);

        var infected = await UploadAsync(http, recorder, "eicar", [.. CleanPdf, .. Encoding.ASCII.GetBytes(Eicar)], "eicar.pdf");
        var infectedStatus = await UntilScannedAsync(http, infected, "Infected");
        var infectedDownload = await http.GetAsync($"api/files/{infected:D}/download");
        recorder.CaptureHttp("download-eicar", "GET", $"/api/files/{infected:D}/download", (int)infectedDownload.StatusCode, await infectedDownload.Content.ReadAsStringAsync());

        var cleanRow = await RowAsync(clean);
        var infectedRow = await RowAsync(infected);
        recorder.WriteScenarioDbChecks(new
        {
            source = "file_storage_db (Files.ScanStatus, FileScanResults)",
            clean = new { id = clean, api = cleanStatus, db = cleanRow, download = (int)cleanDownload.StatusCode },
            eicar = new { id = infected, api = infectedStatus, db = infectedRow, download = (int)infectedDownload.StatusCode }
        });

        Assert.Equal("Clean", cleanStatus);
        Assert.Equal(HttpStatusCode.OK, cleanDownload.StatusCode);
        Assert.Equal("Infected", infectedStatus);
        Assert.Equal(HttpStatusCode.Conflict, infectedDownload.StatusCode);
        Assert.StartsWith("Clean|", cleanRow, StringComparison.Ordinal);
        Assert.StartsWith("Infected|", infectedRow, StringComparison.Ordinal);
        Assert.Contains("Infected", infectedRow.Split('|')[1], StringComparison.Ordinal);
        Assert.Contains("Eicar", infectedRow, StringComparison.OrdinalIgnoreCase);
        recorder.WriteResult("Pass");
    }

    internal static async Task<Guid> UploadAsync(HttpClient http, EvidenceRecorder recorder, string step, byte[] bytes, string name)
    {
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", name);
        var response = await http.PostAsync("api/files", form);
        var body = await response.Content.ReadAsStringAsync();
        recorder.CaptureHttp($"upload-{step}", "POST", "/api/files", (int)response.StatusCode, body);
        Assert.True(response.IsSuccessStatusCode, $"upload {step}: {(int)response.StatusCode} {body}");
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("fileId").GetGuid();
    }

    internal static async Task<string> UntilScannedAsync(HttpClient http, Guid file, string wanted)
    {
        var started = DateTime.UtcNow;
        var status = "";
        while (DateTime.UtcNow - started < TimeSpan.FromSeconds(60))
        {
            var body = await http.GetStringAsync($"api/files/{file:D}");
            using var doc = JsonDocument.Parse(body);
            status = doc.RootElement.GetProperty("scanStatus").GetString() ?? "";
            if (status == wanted)
                break;
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        return status;
    }

    /// <summary>"ScanStatus|outcomes|threats|scanners" of a file and its scan results.</summary>
    private static Task<string> RowAsync(Guid file) =>
        V1Evidence.TextAsync(FilesDb,
            "SELECT f.\"ScanStatus\" || '|' || COALESCE(string_agg(r.\"Outcome\", ','), '') || '|' || COALESCE(string_agg(r.\"ThreatName\", ','), '') || '|' || " +
            "COALESCE(string_agg(r.\"ScannerName\", ','), '') " +
            $"FROM \"Files\" f LEFT JOIN \"FileScanResults\" r ON r.\"FileId\" = f.\"Id\" WHERE f.\"Id\"='{file:D}' GROUP BY f.\"ScanStatus\";");
}
