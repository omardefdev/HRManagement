using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68 (D-68-4, AC-V1T-68d): a scenario whose state no interface makes reads back the fixture its script applied
/// (scripts/acceptance-apply-fixture.ps1), and proves it is the one tests/acceptance/fixtures/index.json lists, by name and SHA-256.
/// </summary>
internal static class AcceptanceFixtureEvidence
{
    private const string IndexPath = "tests/acceptance/fixtures/index.json";

    /// <summary>The fixture record of a script's report (name, file, sha256, role) checked against the index; returned for the evidence.</summary>
    public static object Expect(JsonElement record, string name)
    {
        Assert.Equal(name, record.GetProperty("name").GetString());
        var sha = record.GetProperty("sha256").GetString();
        Assert.Equal(IndexedSha(name), sha);
        return new
        {
            name,
            file = record.GetProperty("file").GetString(),
            sha256 = sha,
            role = record.GetProperty("role").GetString()
        };
    }

    public static string IndexedSha(string name)
    {
        using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(AcceptanceHarness.RepoRoot, IndexPath)));
        var entry = index.RootElement.GetProperty("fixtures").EnumerateArray()
            .Single(f => f.GetProperty("name").GetString() == name);
        return entry.GetProperty("sha256").GetString()!;
    }
}
