using System.Text.Json;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-70 (P-5, P-7): the backup set's manifest (scripts/lib/ops070-manifest.sh), the one place where the backup's verify
/// step and the restore's first step agree on what a complete, unaltered set is: every file with its SHA-256 and size, every
/// database of the cluster, every volume of the set, and the migrations a release does not know.
/// </summary>
[Trait("Plan", "70")]
public sealed class Ops070ManifestTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ops070-manifest-").FullName;
    private static readonly string Lib = Path.Combine(Ops070BackupCatalogTests.RepoRoot, "scripts", "lib", "ops070-manifest.sh");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Set => Path.Combine(_dir, "set");

    /// <summary>A small set: two dumps, a volume archive, the env file, and its manifest written the way the backup writes it.</summary>
    private void MakeSet()
    {
        Directory.CreateDirectory(Path.Combine(Set, "databases"));
        Directory.CreateDirectory(Path.Combine(Set, "volumes"));
        Directory.CreateDirectory(Path.Combine(Set, "secrets"));
        Directory.CreateDirectory(Path.Combine(Set, ".work"));
        global::System.IO.File.WriteAllText(Path.Combine(Set, "databases", "hr_core_db.dump"), "dump of hr_core_db");
        global::System.IO.File.WriteAllText(Path.Combine(Set, "databases", "payroll_db.dump"), "dump of payroll_db");
        global::System.IO.File.WriteAllText(Path.Combine(Set, "volumes", "dp_hr_core.tar"), "archive of dp_hr_core");
        global::System.IO.File.WriteAllText(Path.Combine(Set, "secrets", "env"), "A=1\n");
        global::System.IO.File.WriteAllText(Path.Combine(Set, ".work", "run"), "working file, not part of the set");
        var script = """
            set -euo pipefail
            cd "$SET"
            find . -type f ! -path './.work/*' ! -name manifest.json | sed 's#^\./##' | sort | while read -r f; do
              jq -cn --arg p "$f" --arg h "$(sha256sum "$f" | cut -d' ' -f1)" --argjson b "$(stat -c %s "$f")" '{path:$p, sha256:$h, bytes:$b}'
            done > /tmp/ops070-files-$$.jsonl
            jq -n --slurpfile files /tmp/ops070-files-$$.jsonl '{schema:"ops070-manifest-1", releaseTag:"0123456789ab", posture:"demo",
              databases:[{name:"hr_core_db", file:"databases/hr_core_db.dump", dumpStartedUtc:"2026-12-11T02:30:05Z",
                          migrations:["20260701_Init","20261209_OPS069"], tables:[{schema:"public", table:"Employees", rows:5}]},
                         {name:"payroll_db", file:"databases/payroll_db.dump", dumpStartedUtc:"2026-12-11T02:30:09Z",
                          migrations:["20260701_Init"], tables:[]}],
              volumes:[{name:"dp_hr_core", file:"volumes/dp_hr_core.tar", entries:1}],
              secrets:{envFile:"secrets/env", secretsDir:null}, files:$files}' > manifest.json
            rm -f /tmp/ops070-files-$$.jsonl
            """;
        var (code, output) = Ops070BackupCatalogTests.Bash(["-s"], script, new Dictionary<string, string> { ["SET"] = Set });
        Assert.True(code == 0, output);
    }

    private (int Code, string Output) Lib_(string call) =>
        Ops070BackupCatalogTests.Bash(["-s"], $"set -uo pipefail\nsource '{Lib}'\n{call}\n", new Dictionary<string, string> { ["SET"] = Set });

    [Fact]
    public void A_complete_set_matches_its_manifest_and_the_run_folder_is_not_part_of_it()
    {
        MakeSet();
        var (code, output) = Lib_("ops070_manifest_check_files \"$SET/manifest.json\" \"$SET\"; echo rc=$?");
        Assert.Contains("rc=0", output);
        Assert.DoesNotContain(".work", output);
        Assert.Equal(0, code);
        using var manifest = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(Set, "manifest.json")));
        Assert.Equal(4, manifest.RootElement.GetProperty("files").GetArrayLength());
        Assert.All(manifest.RootElement.GetProperty("files").EnumerateArray(),
            f => Assert.Matches("^[0-9a-f]{64}$", f.GetProperty("sha256").GetString()!));
    }

    [Fact]
    public void A_flipped_byte_a_missing_file_and_an_unlisted_file_are_each_named()
    {
        MakeSet();
        global::System.IO.File.WriteAllText(Path.Combine(Set, "databases", "hr_core_db.dump"), "dump of hr_core_dX");
        global::System.IO.File.Delete(Path.Combine(Set, "volumes", "dp_hr_core.tar"));
        global::System.IO.File.WriteAllText(Path.Combine(Set, "databases", "stray.dump"), "not in the manifest");
        var (_, output) = Lib_("ops070_manifest_check_files \"$SET/manifest.json\" \"$SET\"; echo rc=$?");
        Assert.Contains("databases/hr_core_db.dump: sha256 ", output);
        Assert.Contains("differs from the manifest's", output);
        Assert.Contains("volumes/dp_hr_core.tar: listed in the manifest, missing from the set", output);
        Assert.Contains("databases/stray.dump: in the set, not in the manifest", output);
        Assert.Contains("rc=1", output);
    }

    [Fact]
    public void A_manifest_of_another_schema_is_refused()
    {
        MakeSet();
        var path = Path.Combine(Set, "manifest.json");
        global::System.IO.File.WriteAllText(path, global::System.IO.File.ReadAllText(path).Replace("ops070-manifest-1", "ops070-manifest-0"));
        var (_, output) = Lib_("ops070_manifest_check_files \"$SET/manifest.json\" \"$SET\"; echo rc=$?");
        Assert.Contains("manifest.json is not ops070-manifest-1", output);
        Assert.Contains("rc=1", output);
    }

    [Fact]
    public void The_manifest_lists_exactly_the_clusters_databases()
    {
        MakeSet();
        global::System.IO.File.WriteAllText(Path.Combine(_dir, "same.txt"), "hr_core_db\npayroll_db\n");
        global::System.IO.File.WriteAllText(Path.Combine(_dir, "more.txt"), "hr_core_db\npayroll_db\nidcard_db\n");
        global::System.IO.File.WriteAllText(Path.Combine(_dir, "less.txt"), "hr_core_db\n");
        Assert.Contains("rc=0", Lib_($"ops070_manifest_compare_databases \"$SET/manifest.json\" '{_dir}/same.txt'; echo rc=$?").Output);
        var more = Lib_($"ops070_manifest_compare_databases \"$SET/manifest.json\" '{_dir}/more.txt'; echo rc=$?").Output;
        Assert.Contains("database idcard_db is on the cluster, not in the manifest", more);
        Assert.Contains("rc=1", more);
        var less = Lib_($"ops070_manifest_compare_databases \"$SET/manifest.json\" '{_dir}/less.txt'; echo rc=$?").Output;
        Assert.Contains("database payroll_db is in the manifest, not on the cluster", less);
    }

    [Fact]
    public void Every_volume_of_the_set_must_be_in_the_manifest_with_its_archive()
    {
        MakeSet();
        Assert.Contains("rc=0", Lib_("ops070_manifest_compare_volumes \"$SET/manifest.json\" 'dp_hr_core'; echo rc=$?").Output);
        var missing = Lib_("ops070_manifest_compare_volumes \"$SET/manifest.json\" 'dp_hr_core file_storage_data'; echo rc=$?").Output;
        Assert.Contains("volume file_storage_data of the set is not in the manifest", missing);
        Assert.Contains("rc=1", missing);
    }

    [Fact]
    public void A_migration_the_release_does_not_know_marks_a_newer_snapshot()
    {
        MakeSet();
        global::System.IO.File.WriteAllText(Path.Combine(_dir, "release.tsv"), "hr_core_db\t20260701_Init\nhr_core_db\t20261209_OPS069\npayroll_db\t20260701_Init\n");
        Assert.Equal("", Lib_($"ops070_manifest_unknown_migrations \"$SET/manifest.json\" '{_dir}/release.tsv'").Output.Trim());
        global::System.IO.File.WriteAllText(Path.Combine(_dir, "older.tsv"), "hr_core_db\t20260701_Init\npayroll_db\t20260701_Init\n");
        Assert.Equal("hr_core_db\t20261209_OPS069", Lib_($"ops070_manifest_unknown_migrations \"$SET/manifest.json\" '{_dir}/older.tsv'").Output.Trim());
    }
}
