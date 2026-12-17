using System.Text.Json;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-70 (P-3, P-4, P-5): the backup set is complete by construction. Every named volume of the single-host chain is
/// classified in docs/OPS_BACKUP_TOPOLOGY.md (in-set, in-set-dumps, rebuilt, left-out) — a new volume fails here until it is
/// classified —, the in-set volumes are exactly hrm-backup's BACKUP_SET_VOLUMES, each mounted read-only where the backup
/// reads it, and the backup image's two bases and restic's source are the pinned ones.
/// </summary>
[Trait("Plan", "70")]
public sealed class Ops070BackupSetTests
{
    private static readonly string Root = Ops070BackupCatalogTests.RepoRoot;

    private static readonly string[] SingleHostFiles =
    [
        "docker-compose.yml", "docker-compose.services.yml", "docker-compose.images.yml", "docker-compose.production.yml",
        "docker-compose.vps.yml", "docker-compose.vps-demo.yml", "docker-compose.posture-db-demo.yml",
        "docker-compose.posture-mq-admin.yml", "docker-compose.backup-offsite.yml",
    ];

    private static YamlMappingNode Load(string file)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(global::System.IO.File.ReadAllText(Path.Combine(Root, file))));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }

    private static IEnumerable<string> NamedVolumes(string file) =>
        Load(file).Children.TryGetValue(new YamlScalarNode("volumes"), out var v) && v is YamlMappingNode m
            ? m.Children.Keys.Cast<YamlScalarNode>().Select(k => k.Value!)
            : [];

    /// <summary>The classification table: first cell a backticked name, third cell a backticked class.</summary>
    private static Dictionary<string, string> Classified()
    {
        var doc = global::System.IO.File.ReadAllText(Path.Combine(Root, "docs", "OPS_BACKUP_TOPOLOGY.md"));
        var start = doc.IndexOf("## PLAN-70 (OPS-E)", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/OPS_BACKUP_TOPOLOGY.md has no PLAN-70 section");
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in Regex.Matches(doc[start..], @"(?m)^\| `(?<name>[^`]+)`[^|]*\|[^|]*\| `(?<class>in-set|in-set-dumps|rebuilt|left-out)` \|"))
            rows[row.Groups["name"].Value] = row.Groups["class"].Value;
        return rows;
    }

    private static string BackupService() =>
        Regex.Match(global::System.IO.File.ReadAllText(Path.Combine(Root, "docker-compose.production.yml")),
            @"(?ms)^  hrm-backup:\r?\n(.*?)(?=^  [a-z][a-z0-9-]*:\r?\n|^[a-z])").Groups[1].Value;

    private static List<string> BackupSetVolumes()
    {
        var block = Regex.Match(BackupService(), @"BACKUP_SET_VOLUMES: >-\r?\n((?:\s{8}\S.*\r?\n)+)").Groups[1].Value;
        return block.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    [Fact]
    public void Every_named_volume_of_the_single_host_chain_is_classified()
    {
        var volumes = SingleHostFiles.SelectMany(NamedVolumes).Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal).ToList();
        Assert.Contains("file_storage_data", volumes);
        Assert.Contains("seq_data", volumes);
        var classified = Classified();
        var missing = volumes.Where(v => !classified.ContainsKey(v)).ToList();
        Assert.True(missing.Count == 0,
            "named volume(s) not classified in docs/OPS_BACKUP_TOPOLOGY.md (in-set, rebuilt or left-out, with the reason): " + string.Join(", ", missing));
        // A row that names a volume (no path) must still exist in the chain.
        var stale = classified.Keys.Where(k => !k.Contains('/') && !k.Contains('<') && !volumes.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "classified volume(s) the chain no longer declares: " + string.Join(", ", stale));
        Assert.Equal("in-set-dumps", classified["postgres_data"]);
        Assert.Equal("in-set", classified["dp_hr_core"]);
        Assert.Equal("in-set", classified["/opt/hrm/shared/.env"]);
    }

    [Fact]
    public void The_in_set_volumes_are_exactly_what_the_backup_reads_each_read_only()
    {
        var classified = Classified();
        var inSet = classified.Where(c => c.Value == "in-set" && !c.Key.Contains('/')).Select(c => c.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var declared = BackupSetVolumes().OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Equal(16, declared.Count);
        Assert.Equal(inSet, declared);
        var service = BackupService();
        foreach (var volume in declared)
            Assert.Contains($"- {volume}:/sources/volumes/{volume}:ro", service);
        // The fifteen key rings: every dp_* of the chain and the gateway's.
        var rings = SingleHostFiles.SelectMany(NamedVolumes).Where(v => v.StartsWith("dp_", StringComparison.Ordinal) || v == "gateway_dataprotection_keys").Distinct().ToList();
        Assert.Equal(15, rings.Count);
        Assert.All(rings, r => Assert.Contains(r, declared));
        // Never the administrator, never a profile, never a writable source.
        Assert.Contains("BACKUP_PGUSER: hrm_backup", service);
        Assert.DoesNotContain("POSTGRES_PASSWORD", service);
        Assert.DoesNotContain("profiles:", service);
        Assert.Contains("- ${HRM_HOME:-/opt/hrm}:/sources/hrm-home:ro", service);
        Assert.Matches(@"cap_drop:\s*\n\s*- ALL", service);
        Assert.Matches(@"cap_add:\s*\n\s*- DAC_READ_SEARCH\s*\n", service);
        Assert.Contains("read_only: true", service);
        Assert.Contains("no-new-privileges:true", service);
    }

    [Fact]
    public void The_backup_image_is_built_from_the_two_pinned_bases_and_its_own_context()
    {
        using var pins = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(Root, "docker", "base-image-pins.json")));
        var backup = pins.RootElement.GetProperty("backupImage");
        var dockerfile = global::System.IO.File.ReadAllText(Path.Combine(Root, "docker", "backup", "Dockerfile"));
        foreach (var (arg, pin) in new[] { ("POSTGRES_IMAGE", "postgres"), ("GOLANG_IMAGE", "golang") })
        {
            var value = backup.GetProperty(pin).GetString()!;
            Assert.Matches(@"@sha256:[0-9a-f]{64}$", value);
            Assert.Contains($"ARG {arg}={value}", dockerfile);
        }

        // FIX-BACKUP-RESTIC: restic is built from its release source archive, pinned by SHA-256 and checked before use, with
        // golang.org/x/net raised to the pinned version (and checked in the built binary).
        var source = backup.GetProperty("resticSource");
        var version = source.GetProperty("version").GetString()!;
        var sha256 = source.GetProperty("sha256").GetString()!;
        Assert.Matches(@"^[0-9a-f]{64}$", sha256);
        Assert.Equal($"https://github.com/restic/restic/releases/download/v{version}/restic-{version}.tar.gz", source.GetProperty("url").GetString());
        Assert.Contains($"ARG RESTIC_VERSION={version}", dockerfile);
        Assert.Contains($"ARG RESTIC_SOURCE_SHA256={sha256}", dockerfile);
        Assert.Contains("https://github.com/restic/restic/releases/download/v${RESTIC_VERSION}/restic-${RESTIC_VERSION}.tar.gz", dockerfile);
        Assert.Contains("sha256sum -c -", dockerfile);
        Assert.Contains($"ARG GOLANG_X_NET_VERSION={backup.GetProperty("goXNet").GetString()}", dockerfile);
        Assert.Contains("go get \"golang.org/x/net@${GOLANG_X_NET_VERSION}\"", dockerfile);
        Assert.Contains("GOTOOLCHAIN=local", dockerfile);
        Assert.Contains("CGO_ENABLED=0", dockerfile);
        Assert.Contains("COPY --from=restic /out/restic /usr/local/bin/restic", dockerfile);
        Assert.DoesNotContain("restic/restic:", dockerfile);

        Assert.Contains("apk upgrade --no-cache", dockerfile);
        Assert.Contains("HEALTHCHECK", dockerfile);
        Assert.Contains("verify-backup-catalog.sh", dockerfile);
        // The repository's .dockerignore keeps scripts/ out; this image's own one lets in exactly what it copies.
        var ignore = global::System.IO.File.ReadAllLines(Path.Combine(Root, "docker", "backup", "Dockerfile.dockerignore"))
            .Where(l => l.StartsWith('!')).Select(l => l[1..]).OrderBy(l => l, StringComparer.Ordinal).ToList();
        var copied = Regex.Matches(dockerfile, @"(?m)^COPY (?!--from)(?<files>.+) /opt/hrm-backup/")
            .SelectMany(m => m.Groups["files"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(ignore, copied);
        Assert.All(copied, f => Assert.True(global::System.IO.File.Exists(Path.Combine(Root, f)), $"{f} is copied into the image but missing"));
    }

    [Fact]
    public void The_example_env_carries_the_key_and_the_schedule_and_leaves_the_off_site_keys_to_the_owner()
    {
        var example = global::System.IO.File.ReadAllText(Path.Combine(Root, "deploy", "vps", ".env.vps.example"));
        Assert.Matches(@"(?m)^RESTIC_PASSWORD=$", example);
        Assert.Matches(@"(?m)^BACKUP_SCHEDULE=02:30$", example);
        Assert.Matches(@"(?m)^BACKUP_CHECK_WEEKDAY=7$", example);
        // D-OPS-5: never generated (an S3 key cannot be), never required: commented names for the owner to fill.
        foreach (var key in new[] { "BACKUP_OFFSITE_REPOSITORY", "AWS_ACCESS_KEY_ID", "AWS_SECRET_ACCESS_KEY", "BACKUP_OFFSITE_RESTIC_PASSWORD" })
        {
            Assert.DoesNotMatch($"(?m)^{key}=", example);
            Assert.Matches($"(?m)^# {key}=", example);
        }

        var deploy = global::System.IO.File.ReadAllText(Path.Combine(Root, "deploy", "vps", "remote-deploy.sh"));
        Assert.Contains("BACKUP_OFFSITE_REPOSITORY", deploy);
        Assert.Contains("docker-compose.backup-offsite.yml", deploy);
    }

    [Fact]
    public void The_restores_row_security_check_excludes_exactly_the_products_tables()
    {
        // Run 1 of the local drill (P6): the check named the 14 AuditLogs tables, which TEN-002C leaves without row security by
        // design. The restore's check now reads the same exclusions as the product (TenantRlsExclusions.cs).
        var script = global::System.IO.File.ReadAllText(Path.Combine(Root, "scripts", "verify-restore.sh"));
        var notIn = Regex.Match(script, @"AND c\.relname NOT IN \((?<names>[^)]*)\)");
        Assert.True(notIn.Success, "verify-restore.sh has no NOT IN list of excluded tables");
        var names = Regex.Matches(notIn.Groups["names"].Value, "'(?<n>[^']+)'").Select(m => m.Groups["n"].Value).ToList();
        Assert.Equal(HRManagement.ServiceDefaults.Tenancy.TenantRlsExclusions.Tables.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
        var prefixes = Regex.Match(script, @"AND c\.relname !~ '\^\((?<p>[^)]*)\)'");
        Assert.True(prefixes.Success, "verify-restore.sh has no excluded prefixes");
        Assert.Equal(HRManagement.ServiceDefaults.Tenancy.TenantRlsExclusions.TablePrefixes.Order(StringComparer.Ordinal),
            prefixes.Groups["p"].Value.Split('|').Order(StringComparer.Ordinal));
    }
}
