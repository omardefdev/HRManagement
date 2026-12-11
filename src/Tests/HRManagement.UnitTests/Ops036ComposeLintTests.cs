using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-36 (G-OPS-01): the production compose chain boots by itself. Text-based checks on the compose files; the
/// rendered chains are checked by scripts/vps/lint-compose.ps1.
/// </summary>
public class Ops036ComposeLintTests
{
    private static readonly string[] Modules =
    [
        "hr-core", "hr-contracts", "hr-health", "hr-movements", "hr-training", "payroll", "idcard",
        "records-archive", "admin-logistics", "it-infra", "dev-analytics", "compliance", "auth-directory", "file-storage"
    ];

    private static readonly string[] ObservabilityServices =
    [
        "seq", "tempo", "otel-collector", "prometheus", "alertmanager", "alert-sink", "blackbox-exporter", "grafana",
        "rabbitmq-exporter", "postgres-exporter"
    ];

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

    /// <summary>The text of one top-level service block (two-space indented key up to the next one).</summary>
    private static string ServiceBlock(string compose, string service)
    {
        var match = Regex.Match(
            compose,
            $@"(?ms)^  {Regex.Escape(service)}:\r?\n(.*?)(?=^  [a-z][a-z0-9-]*:\r?\n|^[a-z])",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"service {service} not found");
        return match.Groups[1].Value;
    }

    [Fact]
    public void Production_file_defines_no_observability_service()
    {
        var prod = Read("docker-compose.production.yml");
        foreach (var svc in ObservabilityServices)
            Assert.DoesNotMatch($@"(?m)^  {Regex.Escape(svc)}:\s*$", prod);

        var overrides = Read("docker-compose.observability.production.yml");
        foreach (var svc in ObservabilityServices)
            Assert.Matches($@"(?m)^  {Regex.Escape(svc)}:\s*$", overrides);
    }

    [Fact]
    public void Gateway_sets_public_settings_explicitly()
    {
        var gateway = ServiceBlock(Read("docker-compose.production.yml"), "hr-gateway");
        Assert.Contains("Keycloak__PublicAuthority: https://${SSO_DOMAIN:?", gateway);
        Assert.Contains("HrAuth__BehindGateway: \"false\"", gateway);
        Assert.Contains("AllowedHosts: ${APP_DOMAIN:?", gateway);
        for (var i = 0; i < Modules.Length; i++)
            Assert.Contains($"Gateway__EnabledModules__{i}: {Modules[i]}", gateway);
        Assert.DoesNotContain($"Gateway__EnabledModules__{Modules.Length}:", gateway);
    }

    [Fact]
    public void Application_anchor_trusts_internal_authority_and_requires_caller_proof()
    {
        var prod = Read("docker-compose.production.yml");
        var anchor = Regex.Match(prod, @"(?ms)^x-app-production-env: &app-production-env\r?\n(.*?)(?=^\S)").Groups[1].Value;
        Assert.Contains("Keycloak__RequireHttpsMetadata: \"false\"", anchor);
        Assert.Contains("Keycloak__AdditionalValidIssuers: https://${SSO_DOMAIN:?", anchor);
        Assert.Contains("AllowedHosts: \"*\"", anchor);
        Assert.Contains("GatewayCallerProof__PublicKeyPem: ${GATEWAY_PROOF_PUBLIC_KEY_B64:?", anchor);
        Assert.DoesNotContain("PrivateKeyPem", anchor); // PLAN-42: the private key is on hr-gateway alone
        Assert.DoesNotContain("GatewayCallerProof__Secret", prod);
        Assert.Contains("DataProtection__KeyRingPath: /var/hrm/dpkeys", anchor);
        Assert.Contains("Deployment__RequireLicenseKey: ${HRM_REQUIRE_LICENSE:-false}", anchor);
    }

    [Theory]
    [InlineData("localhost:8088")]
    [InlineData("ASPNETCORE_ENVIRONMENT: Development")]
    [InlineData("YOUR_")]
    [InlineData("USE_ENV")]
    [InlineData("dev-svc-secret-local-only")]
    public void Production_file_carries_no_development_value(string forbidden)
    {
        Assert.DoesNotContain(forbidden, Read("docker-compose.production.yml"));
    }

    [Fact]
    public void Every_application_restarts_and_waits_for_volume_ownership()
    {
        var prod = Read("docker-compose.production.yml");
        foreach (var service in Modules.Select(m => m + "-web").Append("hr-gateway"))
        {
            var block = ServiceBlock(prod, service);
            Assert.Contains("*app-runtime", block);
            Assert.Matches(@"(?ms)depends_on:.*?volume-init:\s*\r?\n\s*condition: service_completed_successfully", block);
            Assert.Matches(@"(?ms)depends_on:.*?postgresql:\s*\r?\n\s*condition: service_healthy", block);
            Assert.DoesNotMatch(@"(?m)^      minio:", block);
        }

        Assert.Matches(@"(?ms)^x-app-runtime: &app-runtime\r?\n  restart: unless-stopped", prod);
        var init = ServiceBlock(prod, "volume-init");
        Assert.Contains("chown -R 1654:1654", init);
        Assert.Contains("network_mode: none", init);
    }

    [Fact]
    public void File_storage_runs_on_the_local_provider_and_minio_is_optional()
    {
        var prod = Read("docker-compose.production.yml");
        var fileStorage = ServiceBlock(prod, "file-storage-web");
        Assert.Contains("FileStorage__Provider: ${HRM_FILE_PROVIDER:-Local}", fileStorage);
        Assert.Contains("file_storage_data:/var/hrm/files", fileStorage);

        var minio = ServiceBlock(prod, "minio");
        Assert.Contains("profiles: !override [\"minio\"]", minio);
        Assert.Contains("image: ${MINIO_IMAGE:-}", minio);
        // PLAN-70: the profile-gated postgres-backup and minio-backup (which no deploy ran) gave way to hrm-backup, which every
        // deploy runs (no profile) and which refuses to run while File.Storage is not on its Local provider.
        Assert.DoesNotContain("minio-backup:", prod);
        Assert.DoesNotContain("postgres-backup:", prod);
        var backup = ServiceBlock(prod, "hrm-backup");
        Assert.DoesNotContain("profiles:", backup);
        Assert.Contains("HRM_FILE_PROVIDER: ${HRM_FILE_PROVIDER:-Local}", backup);
    }

    [Fact]
    public void Every_module_mounts_its_own_data_protection_volume()
    {
        var prod = Read("docker-compose.production.yml");
        foreach (var module in Modules)
        {
            var volume = "dp_" + module.Replace('-', '_');
            Assert.Contains($"- {volume}:/var/hrm/dpkeys", ServiceBlock(prod, module + "-web"));
            Assert.Matches($@"(?m)^  {volume}:\s*$", prod);
        }
    }

    [Fact]
    public void File_storage_has_production_settings_without_placeholders()
    {
        var json = Read("src/Services/FileStorage/File.Storage.Web/appsettings.Production.json");
        Assert.DoesNotMatch("YOUR_|USE_ENV|USE_SECRET_MANAGER|CHANGE_ME", json);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("GatewayCallerProof").GetProperty("Enforce").GetBoolean());
        Assert.False(root.GetProperty("GatewayCallerProof").TryGetProperty("Secret", out _));
        Assert.False(root.GetProperty("Database").GetProperty("RunMigrationsAtStartup").GetBoolean());
        Assert.True(root.GetProperty("FileStorage").GetProperty("ClamAvRequired").GetBoolean());
    }

    [Fact]
    public void Single_host_publishes_only_the_edge_and_seq_on_loopback()
    {
        var vps = Read("docker-compose.vps.yml");
        var edge = ServiceBlock(vps, "edge");
        Assert.Matches(@"image: caddy:\d+\.\d+\.\d+", edge);
        Assert.Contains("- \"443:443\"", edge);
        Assert.Contains("- \"443:443/udp\"", edge);
        Assert.Contains("ipv4_address: 172.28.0.10", edge);
        Assert.Contains("- \"127.0.0.1:5380:80\"", ServiceBlock(vps, "seq"));
        Assert.Contains("ports: !override []", ServiceBlock(vps, "hr-gateway"));
        Assert.Contains("ports: !override []", ServiceBlock(vps, "keycloak"));
        Assert.Equal(3, Regex.Matches(vps, @"^\s+- ""[^""]*:\d+(/udp)?""", RegexOptions.Multiline).Count);

        var gateway = ServiceBlock(vps, "hr-gateway");
        Assert.Contains("ForwardedHeaders__KnownProxies: 172.28.0.10", gateway);
        Assert.Contains("ForwardedHeaders__ForwardLimit: \"1\"", gateway);
        Assert.Contains("RateLimiting__PermitLimitPerMinute: \"300\"", gateway);
        Assert.Contains("RateLimiting__AuthenticatedPermitLimitPerMinute: \"600\"", gateway);
        Assert.Contains("ip_range: 172.28.0.128/25", vps);
    }

    [Theory]
    [InlineData("hr-core-web", "1024M")]
    [InlineData("payroll-web", "768M")]
    [InlineData("hr-contracts-web", "640M")]
    [InlineData("hr-gateway", "512M")]
    [InlineData("file-storage-web", "512M")]
    [InlineData("auth-directory-web", "384M")]
    [InlineData("postgresql", "2048M")]
    [InlineData("keycloak", "1024M")]
    [InlineData("clamav", "2048M")]
    [InlineData("rabbitmq", "512M")]
    [InlineData("seq", "768M")]
    [InlineData("edge", "128M")]
    public void Single_host_memory_budget(string service, string limit)
    {
        Assert.Matches($@"(?ms)limits:\s*\r?\n\s*memory: {limit}", ServiceBlock(Read("docker-compose.vps.yml"), service));
    }

    [Fact]
    public void Single_host_turns_telemetry_off_and_allows_slow_migrations()
    {
        var vps = Read("docker-compose.vps.yml");
        Assert.Contains("DOTNET_gcServer: \"0\"", vps);
        Assert.Contains("OpenTelemetry__Enabled: ${HRM_OTEL_ENABLED:-false}", vps);
        Assert.Contains("OTEL_EXPORTER_OTLP_ENDPOINT: ${HRM_OTEL_ENDPOINT:-}", vps);
        Assert.Contains("start_period: 240s", vps);
        Assert.Contains("./deploy/vps/clamav/clamd.conf:/etc/clamav/clamd.conf:ro", vps);
        Assert.Contains("ConcurrentDatabaseReload no", Read("deploy/vps/clamav/clamd.conf"));
    }

    [Fact]
    public void Keycloak_runs_behind_the_edge_with_proxy_headers()
    {
        var keycloak = ServiceBlock(Read("docker-compose.production.yml"), "keycloak");
        Assert.DoesNotContain("KC_PROXY:", keycloak);
        Assert.Contains("KC_PROXY_HEADERS: xforwarded", keycloak);
        Assert.Contains("KC_HOSTNAME: ${SSO_DOMAIN:?", keycloak);
        Assert.Contains("KC_HOSTNAME_STRICT_BACKCHANNEL: \"false\"", keycloak);
        Assert.Contains("command: [\"start\", \"--import-realm\"]", keycloak);
        Assert.Contains("restart: unless-stopped", keycloak);
    }

    [Fact]
    public void Postgresql_readiness_needs_the_final_server_on_tcp()
    {
        var postgres = ServiceBlock(Read("docker-compose.production.yml"), "postgresql");
        Assert.Contains("cat /proc/1/comm", postgres);
        Assert.Contains("pg_isready -h 127.0.0.1", postgres);
    }

    [Fact]
    public void Caddyfile_uses_tls_alpn_only_and_guards_operations_paths()
    {
        var caddy = Read("deploy/vps/Caddyfile");
        Assert.Contains("auto_https disable_redirects", caddy);
        Assert.Contains("disable_http_challenge", caddy);
        Assert.DoesNotContain("disable_tlsalpn_challenge", caddy);
        Assert.Contains("{$HRM_ACME_CA", caddy);
        Assert.Contains("max_size 20MB", caddy);
        Assert.Contains("path /health* /metrics* /alive* /ready*", caddy);
        Assert.Contains("respond @ops 404", caddy);
        Assert.Contains("path /admin* /realms/master*", caddy);
        Assert.Contains("respond @kcadmin 403", caddy);
        Assert.Contains("not remote_ip {$ADMIN_ALLOWED_CIDRS}", caddy);
        Assert.Contains("reverse_proxy hr-gateway:8080", caddy);
        Assert.Contains("reverse_proxy keycloak:8080", caddy);
        Assert.Contains("Strict-Transport-Security", caddy);
        // No trusted_proxies directive: a client-supplied X-Forwarded-For is never passed on as the client address.
        Assert.DoesNotMatch(@"(?m)^\s*trusted_proxies\b", caddy);
    }

    [Fact]
    public void Demo_mode_and_local_variant_files_exist()
    {
        var demo = Read("docker-compose.vps-demo.yml");
        Assert.Contains("Deployment__Mode: demo", demo);
        Assert.Contains("Seed__Profile: Demo", demo);
        // PLAN-38: hrm-bootstrap migrates as <svc>_migrator in both postures. PLAN-69 (P-15): the administrator connections left the
        // demo file for the database's way back, added by remote-deploy.sh only with HRM_DB_POSTURE=demo.
        Assert.DoesNotContain("RunMigrationsAtStartup", demo);
        Assert.Empty(Regex.Matches(demo, @"ConnectionStrings__\w+: Host=postgresql"));
        var posture = Read("docker-compose.posture-db-demo.yml");
        Assert.Equal(15, Regex.Matches(posture, @"ConnectionStrings__\w+: Host=postgresql").Count);
        Assert.Contains("Deployment__DbPosture: demo", posture);
        Assert.Contains("docker-compose.posture-db-demo.yml", Read("deploy/vps/remote-deploy.sh"));
        Assert.Contains("CADDY_SITE_TLS: tls internal", Read("docker-compose.vps-local.yml"));
        Assert.Contains("_DeploymentBanner", Read("src/Shared/HRManagement.Web.Shared/Views/Shared/_HrSharedLayout.cshtml"));
        Assert.Contains("_DeploymentBanner", Read("src/Gateway/HRManagement.Gateway/Views/Shared/_Layout.cshtml"));
    }

    [Fact]
    public void Lint_script_is_ascii_and_covers_the_rules()
    {
        var lint = Read("scripts/vps/lint-compose.ps1");
        Assert.All(lint, c => Assert.True(c < 128, $"non-ASCII character U+{(int)c:X4} in lint-compose.ps1"));
        Assert.Contains("no memory limit", lint);
        Assert.Contains("latest", lint);
        Assert.Contains("no restart policy", lint);
        Assert.Contains("MINIO_ROOT_PASSWORD", lint);
        Assert.Contains("single host allows only edge 443 and Seq on loopback", lint);
    }

    [Fact]
    public void Deploy_workflow_uses_the_single_deploy_path()
    {
        var deploy = Read(".github/workflows/deploy.yml");
        Assert.DoesNotContain("docker compose", deploy);
        Assert.Contains("bash deploy/vps/remote-deploy.sh deploy $TAG", deploy);
        Assert.Contains("remote-deploy.sh rollback", deploy);
        Assert.Contains("deploy/vps/smoke.sh", deploy);
        Assert.Contains("tr '[:upper:]' '[:lower:]')/hrmanagement", deploy);
        Assert.Contains("StrictHostKeyChecking=yes", deploy);
        Assert.DoesNotContain("StrictHostKeyChecking=no", deploy);
        Assert.DoesNotContain("verify-staging-stack", deploy);

        var remote = Read("deploy/vps/remote-deploy.sh");
        Assert.Contains("--profile full-stack", remote);
        Assert.Contains("docker-compose.vps-demo.yml", remote);
        Assert.Contains("check_env", remote);
    }

    [Fact]
    public void Images_come_from_a_registry_variable_with_a_fixed_tag()
    {
        var images = Read("docker-compose.images.yml");
        // 15 services + the PLAN-38 broker image (hr-rabbitmq) + the PLAN-70 backup image (hr-backup).
        Assert.Equal(17, Regex.Matches(images, @"image: \$\{HRM_IMAGE_REPO:\?[^}]*\}/[a-z-]+:\$\{IMAGE_TAG:\?IMAGE_TAG required\}").Count);
        Assert.DoesNotContain("GITHUB_REPOSITORY_OWNER", images);
        Assert.DoesNotContain(":latest", images);

        var build = Read("scripts/vps/build-push-images.ps1");
        Assert.Contains("The tag latest is refused", build);
        Assert.Contains("platforms  = @('linux/amd64')", build);
        Assert.Contains("-AllowDirty", build);
        // Images are built from the committed HEAD, never from the working tree.
        Assert.Contains("@('worktree', 'add', '--detach', $src, $Tag)", build);
    }

    /// <summary>
    /// 2026-11-26: the demo server stopped building its own images (deploy/vps/build-on-host.sh); GitHub Actions builds
    /// them and the server pulls from GHCR. The workflow's matrix is therefore the same 18 images, Dockerfiles and build
    /// args as the host build (docker/service-build-matrix.json plus hr-migrate, hr-rabbitmq and, since PLAN-70, hr-backup), tagged with the
    /// 12-character commit SHA and labelled with it, and <c>action=build</c> stops before any deploy.
    /// </summary>
    [Fact]
    public void Release_images_workflow_builds_the_eighteen_images_of_the_build_matrix_and_can_stop_before_any_deploy()
    {
        var deploy = Read(".github/workflows/deploy.yml").Replace("\r\n", "\n");
        var buildStart = deploy.IndexOf("\n  build-and-push:\n", StringComparison.Ordinal);
        var deployStart = deploy.IndexOf("\n  deploy:\n", StringComparison.Ordinal);
        var rollbackStart = deploy.IndexOf("\n  rollback:\n", StringComparison.Ordinal);
        Assert.True(buildStart > 0 && deployStart > buildStart && rollbackStart > deployStart, "deploy.yml: build-and-push, deploy, rollback in this order");
        var buildJob = deploy[buildStart..deployStart];
        var deployJob = deploy[deployStart..rollbackStart];

        using var matrix = JsonDocument.Parse(Read("docker/service-build-matrix.json"));
        var expected = matrix.RootElement.EnumerateArray().Select(m => string.Join("|",
            m.GetProperty("service").GetString(), "docker/DotnetService.Dockerfile", "",
            m.GetProperty("projectCsproj").GetString(), m.GetProperty("assemblyName").GetString(),
            m.GetProperty("needsKrb5").GetString(), m.GetProperty("gatewayAuditDir").GetString())).ToList();
        expected.Add("hr-migrate|docker/Migrator.Dockerfile||||false|false");
        expected.Add("hr-rabbitmq|docker/rabbitmq/Dockerfile|docker/rabbitmq|||false|false");
        expected.Add("hr-backup|docker/backup/Dockerfile|.|||false|false");

        var actual = new List<string>();
        foreach (Match entry in Regex.Matches(buildJob, @"(?m)^          - service: (?<service>\S+)\n(?<body>(?:            \S.*\n)+)"))
        {
            var fields = Regex.Matches(entry.Groups["body"].Value, @"(?m)^            (?<key>\w+): (?<value>.*)$")
                .ToDictionary(f => f.Groups["key"].Value, f => f.Groups["value"].Value.Trim().Trim('"'));
            Assert.Equal(entry.Groups["service"].Value, fields["image"]);
            actual.Add(string.Join("|", fields["image"], fields["dockerfile"], fields.GetValueOrDefault("context", ""),
                fields["project_csproj"], fields["assembly_name"], fields["needs_krb5"], fields["gateway_audit_dir"]));
        }

        Assert.Equal(18, actual.Count);
        Assert.Equal(expected.OrderBy(e => e, StringComparer.Ordinal), actual.OrderBy(e => e, StringComparer.Ordinal));
        // The build-on-host.sh arguments, the 12-character tag as the only tag, and the revision label.
        foreach (var arg in new[] { "PROJECT_CSPROJ", "ASSEMBLY_NAME", "NEEDS_KRB5", "GATEWAY_AUDIT_DIR" })
            Assert.Contains($"{arg}=${{{{ matrix.{arg.ToLowerInvariant()} }}}}", buildJob);
        // The tag is the first 12 characters of the commit that was checked out (an older one only with action=build).
        Assert.Contains("echo \"tag=$(git rev-parse HEAD | cut -c1-12)\"", buildJob);
        Assert.Contains("ref: ${{ github.event.inputs.source_sha || github.sha }}", buildJob);
        Assert.Contains("[ \"$ACTION\" = \"build\" ] || { echo \"::error::source_sha is for action=build only\"; exit 1; }", buildJob);
        Assert.Contains("[[ \"$SOURCE_SHA\" =~ ^[0-9a-f]{40}$ ]]", buildJob);
        Assert.Matches(@"tags: \|\n\s+\$\{\{ env\.IMAGE_PREFIX \}\}/\$\{\{ matrix\.image \}\}:\$\{\{ steps\.meta\.outputs\.tag \}\}\n\n", buildJob);
        Assert.Contains("org.opencontainers.image.revision=${{ steps.meta.outputs.tag }}", buildJob);
        Assert.Contains("platforms: linux/amd64", buildJob);
        Assert.Contains("ghcr.io/${{ github.repository_owner }}/hrmanagement", deploy);

        // action=build: the images and nothing else. The build job has no environment, no ssh and no deploy script; the
        // deploy job runs for action=deploy (or a v* tag) only.
        Assert.Matches(@"default: build\n\s+type: choice\n\s+options:\n\s+- build\n\s+- deploy\n\s+- rollback\n", deploy);
        Assert.Contains("github.event.inputs.action != 'rollback'", buildJob);
        Assert.DoesNotContain("environment:", buildJob);
        Assert.DoesNotContain("DEPLOY_SSH", buildJob);
        Assert.DoesNotContain("remote-deploy.sh", buildJob);
        Assert.Contains("github.event.inputs.action == 'deploy'", deployJob);
        Assert.DoesNotContain("'build'", deployJob);
    }

    [Fact]
    public void Deploy_bundle_and_scripts_carry_no_secrets_and_stay_ascii()
    {
        var bundle = Read("scripts/vps/make-deploy-bundle.ps1");
        Assert.Contains("The bundle would contain an env file", bundle);
        Assert.Contains("gitleaks", bundle);
        Assert.Contains("'deploy/vps/.env.vps.example'", bundle);
        Assert.DoesNotContain("shared/.env", bundle);

        foreach (var script in new[]
                 {
                     "scripts/vps/build-push-images.ps1", "scripts/vps/make-deploy-bundle.ps1", "scripts/vps/deploy.ps1",
                     "scripts/vps/smoke.ps1", "scripts/vps/lint-compose.ps1", "scripts/deploy-organization.ps1",
                     "scripts/prepare-keycloak-import.ps1", "scripts/keycloak/render-realm.ps1", "scripts/keycloak/acceptance-personas.ps1"
                 })
        {
            var text = Read(script);
            Assert.All(text, c => Assert.True(c < 128, $"non-ASCII character U+{(int)c:X4} in {script}"));
            Assert.DoesNotContain("pwsh", text);
        }

        var local = Read("deploy/vps/.env.vps-local");
        foreach (var line in local.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => Regex.IsMatch(l, "^[A-Z_]+(PASSWORD|PASS|SECRET|KEY)=")))
            Assert.EndsWith("-lab-only", line);
        Assert.Contains("deploy/vps/\\.env\\.vps-local", Read(".gitleaks.toml"));
    }

    [Fact]
    public void Env_example_lists_every_required_key_without_secret_values()
    {
        var example = Read("deploy/vps/.env.vps.example");
        var keys = Regex.Matches(example, @"(?m)^([A-Z][A-Z0-9_]*)=(.*)$").Select(m => (Key: m.Groups[1].Value, Value: m.Groups[2].Value.Trim())).ToList();
        foreach (var required in new[]
                 {
                     "APP_DOMAIN", "SSO_DOMAIN", "ACME_EMAIL", "ADMIN_ALLOWED_CIDRS", "HRM_IMAGE_REPO", "IMAGE_TAG",
                     "GATEWAY_PROOF_PRIVATE_KEY_B64", "GATEWAY_PROOF_PUBLIC_KEY_B64", "HRM_DEPLOYMENT_MODE", "COMPOSE_PROFILES", "HRM_ORGANIZATION_NAME",
                     "DEMO_USERS_PASSWORD", "HRM_ACME_CA", "POSTGRES_PASSWORD", "KEYCLOAK_ADMIN_PASSWORD"
                 })
            Assert.Contains(keys, k => k.Key == required);
        foreach (var (key, value) in keys.Where(k => Regex.IsMatch(k.Key, "(PASSWORD|PASS|SECRET|_KEY)$")))
            Assert.True(value.Length == 0, $"{key} must have no value in the example");
        Assert.Contains(keys, k => k.Key == "HRM_DEPLOYMENT_MODE" && k.Value == "demo");
        Assert.Contains(keys, k => k.Key == "COMPOSE_PROFILES" && k.Value == "full-stack");
    }

    [Fact]
    public void Host_setup_hardens_ssh_only_on_request_with_a_first_read_drop_in()
    {
        var setup = Read("deploy/vps/host-setup.sh");
        Assert.Contains("/etc/ssh/sshd_config.d/00-hrm-hardening.conf", setup);
        Assert.Contains("PermitRootLogin no", setup);
        Assert.Contains("PasswordAuthentication no", setup);
        Assert.Contains("KbdInteractiveAuthentication no", setup);
        Assert.Contains("sshd -t", setup);
        Assert.Contains("--undo-harden-ssh", setup);
        Assert.Contains("visudo -cf", setup);
        Assert.Contains("Automatic-Reboot \"false\"", setup);
        Assert.Contains("vm.swappiness=10", setup);
        // The SSH rule precedes enabling the firewall.
        Assert.True(setup.IndexOf("ufw allow \"${ssh_port:-22}/tcp\"", StringComparison.Ordinal) is > 0 and var sshRule && sshRule < setup.IndexOf("ufw --force enable", StringComparison.Ordinal));
        Assert.Contains("refusing: /home/hrm/.ssh/authorized_keys is missing or empty", setup);
        Assert.DoesNotMatch(@"ufw allow (80|5000|8080|5432|5672|15672|5341|5380)\b", setup);
        // Base setup never touches sshd: hardening is a separate, explicit step.
        var baseCase = Regex.Match(setup, @"(?ms)^  """"\)\r?\n(.*?);;").Groups[1].Value;
        Assert.DoesNotContain("harden", baseCase);
    }

    /// <summary>PLAN-39: the demo realm (VpsDemo, now Demo) is rendered by render-realm.ps1, placeholders only (Ops039RenderRealmTests).</summary>
    [Fact]
    public void Vps_demo_realm_profile_keeps_every_secret_a_placeholder()
    {
        var script = Read("scripts/prepare-keycloak-import.ps1");
        Assert.Contains("\"VpsDemo\"", script);
        Assert.Contains("scripts/keycloak/render-realm.ps1", script);
        Assert.Contains("artifacts/vps/import", script);
        var renderer = Read("scripts/keycloak/render-realm.ps1");
        Assert.Contains("Placeholder \"DEMO_USERS_PASSWORD\"", renderer);
        Assert.Contains("Placeholder $gatewaySecretEnv", renderer);
    }
}
