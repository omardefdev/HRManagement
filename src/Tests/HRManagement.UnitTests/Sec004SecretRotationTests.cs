using System.Text.RegularExpressions;

namespace HRManagement.UnitTests;

/// <summary>SEC-004: production fail-closed secrets, MinIO least-privilege, build context.</summary>
public class Sec004SecretRotationTests
{
    private static string ResolveRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (System.IO.File.Exists(Path.Combine(dir.FullName, "docker-compose.production.yml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("repo root");
    }

    private static string Read(string relative) =>
        System.IO.File.ReadAllText(Path.Combine(ResolveRepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    [Fact]
    public void Sec004_docs_and_scripts_exist()
    {
        var root = ResolveRepoRoot();
        Assert.True(System.IO.File.Exists(Path.Combine(root, "docs", "SEC_004_SECRET_ROTATION.md")));
        Assert.True(System.IO.File.Exists(Path.Combine(root, "scripts", "sec004-secret-scan.ps1")));
        Assert.True(System.IO.File.Exists(Path.Combine(root, "scripts", "sec004-validate.ps1")));
    }

    [Fact]
    public void Production_compose_uses_fail_closed_for_critical_secrets()
    {
        var prod = Read("docker-compose.production.yml");
        Assert.Contains("GRAFANA_ADMIN_PASSWORD:?GRAFANA_ADMIN_PASSWORD required", Read("docker-compose.observability.production.yml"));
        Assert.Contains("RABBITMQ_DEFAULT_PASS:?RABBITMQ_DEFAULT_PASS required", prod);
        Assert.Contains("KEYCLOAK_HR_GATEWAY_CLIENT_SECRET:?KEYCLOAK_HR_GATEWAY_CLIENT_SECRET required", prod);
        Assert.Contains("GATEWAY_PROOF_PUBLIC_KEY_B64:?GATEWAY_PROOF_PUBLIC_KEY_B64 required", prod);
        Assert.Contains("GATEWAY_PROOF_PRIVATE_KEY_B64:?GATEWAY_PROOF_PRIVATE_KEY_B64 required", prod);

        // PLAN-36 (D-36-3): MinIO is optional (profile minio). Compose interpolates inactive services, so its
        // credentials cannot be ":?" without forcing unused secrets on every Local-provider host. They stay
        // fail-closed by other means: no default value in compose, lint-compose.ps1 refuses the minio profile with
        // empty credentials, and the production configuration guard refuses File.Storage on Minio with empty keys.
        Assert.Contains("MINIO_ROOT_USER: ${MINIO_ROOT_USER:-}", prod);
        Assert.Contains("MINIO_ROOT_PASSWORD: ${MINIO_ROOT_PASSWORD:-}", prod);
        Assert.Contains("FileStorage__AccessKey: ${MINIO_FILESTORAGE_ACCESS_KEY:-}", prod);
        Assert.Contains("FileStorage__SecretKey: ${MINIO_FILESTORAGE_SECRET_KEY:-}", prod);
    }

    [Fact]
    public void Production_compose_has_no_known_minio_defaults()
    {
        var prod = Read("docker-compose.production.yml");
        Assert.DoesNotContain("hrminio", prod, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hrminio_secret_change_me", prod, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"FileStorage__AccessKey:.*MINIO_ROOT", prod);
    }

    [Fact]
    public void Dockerignore_excludes_env_and_secrets()
    {
        var ignore = Read(".dockerignore");
        Assert.Contains(".env", ignore);
        Assert.Contains(".env.*", ignore);
        Assert.Contains("secrets/", ignore);
        Assert.Contains("*.secret", ignore);
    }

    [Fact]
    public void Rotation_runbook_covers_db_rabbitmq_keycloak_minio()
    {
        var doc = Read("docs/SEC_004_SECRET_ROTATION.md");
        Assert.Contains("PostgreSQL", doc);
        Assert.Contains("RabbitMQ", doc);
        Assert.Contains("Keycloak", doc);
        Assert.Contains("MinIO", doc);
        Assert.Contains("zero-downtime", doc, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// PLAN-38: what the earlier text checks missed. A secret in the production file never falls back to another
    /// variable (the shared POSTGRES_APP_PASSWORD / RABBITMQ_SERVICE_PASSWORD or the administrator's), every connection
    /// string and broker password is required, and the backup container uses hrm_backup with its own password.
    /// </summary>
    [Fact]
    public void Production_secrets_never_fall_back_to_a_shared_or_administrator_value()
    {
        var prod = Read("docker-compose.production.yml");
        // MinIO (profile minio, D-38-7) keeps its optional fallbacks until a MinIO image is vetted.
        Assert.DoesNotMatch(@"\$\{(?!MINIO_)[A-Z_]*(PASSWORD|_PASS|SECRET)[A-Z_]*:-\$\{", prod);
        Assert.DoesNotContain("POSTGRES_APP_PASSWORD", prod);
        Assert.DoesNotContain("RABBITMQ_SERVICE_PASSWORD", prod);
        foreach (Match m in Regex.Matches(prod, @"ConnectionStrings__\w+: (?<cs>.+)"))
            Assert.Matches(@"Password=\$\{POSTGRES_[A-Z_]+_APP_PASSWORD:\?", m.Groups["cs"].Value);
        foreach (Match m in Regex.Matches(prod, @"RabbitMQ__Password: (?<pw>.+)"))
            Assert.Matches(@"^\$\{RABBITMQ_[A-Z_]+_PASS:\?", m.Groups["pw"].Value);

        Assert.Contains("BACKUP_PGUSER: hrm_backup", prod);
        Assert.Contains("BACKUP_PGPASSWORD: ${POSTGRES_BACKUP_PASSWORD:?POSTGRES_BACKUP_PASSWORD required}", prod);
        // PLAN-70: the nightly backup (scripts/ops070-backup.sh, inside hrm-backup) replaced backup-postgres.sh; it still never
        // takes the administrator's password or user.
        var backup = Read("scripts/ops070-backup.sh");
        Assert.DoesNotMatch(@"PGPASSWORD=.*POSTGRES_PASSWORD", backup);
        Assert.DoesNotMatch(@"PGUSER=.*POSTGRES_USER", backup);

        // HR.Core's one-time-code key is a critical guard key (PLAN-38).
        Assert.Contains("options.CriticalKeys.Add(\"Recruitment:Portal:OtpHmacKey\")", Read("src/Services/HRCore/HR.Core.Web/Program.cs"));
    }

    [Fact]
    public void Service_identity_secrets_fail_closed_in_production()
    {
        var prod = Read("docker-compose.production.yml");
        Assert.DoesNotMatch(@"ServiceIdentity__ClientSecret: \$\{SVC_[A-Z_]+:-\}", prod);
        Assert.Contains("SVC_HR_CORE_CLIENT_SECRET:?SVC_HR_CORE_CLIENT_SECRET required", prod);
    }
}
