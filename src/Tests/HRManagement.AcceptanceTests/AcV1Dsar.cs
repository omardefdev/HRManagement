using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Compliance.Domain.Enums;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-65: one DSAR access request through Compliance's API — created, in progress, fulfilled, its package read — with the gates
/// before any body is parsed (a missing service or source is Blocked, never an exception), and the stored request read from
/// compliance_db: Fulfilled, completed, its package holding the hash the API answered and no national number in the clear.
/// Used by AC-27 (an employee subject) and HCM-06-DSAR (a candidate subject, the same shape).
/// </summary>
internal static class V1Dsar
{
    public sealed record Outcome(Guid DsarId, string PackageJson, string? PackageHash, int Sources, int SourcesCollected, string Stored);

    public static async Task<Outcome> FulfillAsync(EvidenceRecorder recorder, HttpClient http, object create, string sourceGateAr, string sourceGateEn)
    {
        var created = await http.PostAsJsonAsync("api/compliance/api/dsar", create);
        var createdBody = await created.Content.ReadAsStringAsync();
        recorder.CaptureHttp("http-create-dsar", "POST", "/api/compliance/api/dsar", (int)created.StatusCode, createdBody);
        AcceptanceGate.RequireData(recorder, created.StatusCode != HttpStatusCode.NotFound,
            "خدمة الامتثال غير منشورة في بيئة القبول", "Compliance service not deployed in acceptance stack.");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid dsarId;
        using (var doc = JsonDocument.Parse(createdBody))
            dsarId = doc.RootElement.GetProperty("id").GetGuid();

        var progress = await http.PostAsJsonAsync($"api/compliance/api/dsar/{dsarId:D}/status",
            new { status = DsarRequestStatus.InProgress, notes = (string?)null, discoveryPackage = (object?)null });
        recorder.CaptureHttp("http-in-progress", "POST", $"/api/compliance/api/dsar/{dsarId:D}/status", (int)progress.StatusCode, await progress.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);

        var fulfill = await http.PostAsync($"api/compliance/api/dsar/{dsarId:D}/fulfill", null);
        var fulfillBody = await fulfill.Content.ReadAsStringAsync();
        recorder.CaptureHttp("http-fulfill", "POST", $"/api/compliance/api/dsar/{dsarId:D}/fulfill", (int)fulfill.StatusCode, fulfillBody);
        AcceptanceGate.RequireData(recorder, fulfill.StatusCode != HttpStatusCode.BadRequest, sourceGateAr, sourceGateEn);
        Assert.Equal(HttpStatusCode.OK, fulfill.StatusCode);

        var package = await http.GetAsync($"api/compliance/api/dsar/{dsarId:D}/package");
        var packageJson = await package.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, package.StatusCode);
        string? hash;
        int sources, collected;
        using (var doc = JsonDocument.Parse(packageJson))
        {
            hash = doc.RootElement.GetProperty("packageContentHash").GetString();
            var list = doc.RootElement.TryGetProperty("sources", out var s) ? s.EnumerateArray().ToList() : [];
            sources = list.Count;
            collected = list.Count(x => x.GetProperty("collected").GetBoolean());
        }

        var stored = await V1Evidence.TextAsync("compliance_db",
            "SELECT \"Status\" || '|' || (\"CompletedAt\" IS NOT NULL)::text || '|' || " +
            $"(position('{hash}' in COALESCE(\"DiscoveryPackageJson\", '')) > 0)::text || '|' || (COALESCE(\"DiscoveryPackageJson\", '') ~ '\\m[0-9]{{11}}\\M')::text " +
            $"FROM \"DsarRequests\" WHERE \"Id\"='{dsarId:D}';");
        return new Outcome(dsarId, packageJson, hash, sources, collected, stored);
    }

    /// <summary>The stored request is Fulfilled, completed, holds the package's hash, and no eleven-digit number.</summary>
    public const string StoredFulfilled = "Fulfilled|true|true|false";

    public static bool HasElevenDigits(string text) => Regex.IsMatch(text, @"\b\d{11}\b");
}
