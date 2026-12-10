#Requires -Version 5.1
# PLAN-68 (P-9, D-68-6, AC-V1T-68h): the demo server's picture for the server checks, taken by one tool, never by hand.
#
#   The baseline, BEFORE the deploy (the values the checks compare with after it; PLAN-60/61: a picture taken after the deploy would
#   compare the server with itself):
#     pwsh -NoProfile -File scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag about to be deployed> [-Label before-deploy] [-NoBuild]
#   A later reading (after the deploy, after each pass of the checks), for -Compare only; it never replaces the baseline's values:
#     pwsh -NoProfile -File scripts/vps/refresh-picture.ps1 -Label pass1 [-NoBuild]
#   Both run the picture step of the server checks (AcOps36VpsBootTests.Picture_tool_reads_the_demo_for_the_server_checks), read-only
#   on the server, and write under artifacts/vps/picture/<label>/ (git-ignored):
#     picture.env    every stored value the server checks compare with (PAY059_VPS_*, SEP060_VPS_*, ...), by their own expressions;
#                    the *_VPS_TAG values are the tag about to be deployed; with -Baseline only, copied to artifacts/vps/picture.env,
#                    which the checks read when the variables are not set
#     tables.json    each table of each database: its row count and the md5 of its rows
#     declared.json  what each server check declares it writes ([VpsWrites]: kind, scope, tables)
#
#   Compare two readings (what moved, by table, declared apart from undeclared; exit 1 on anything undeclared):
#     pwsh -NoProfile -Command "& ./scripts/vps/refresh-picture.ps1 -Compare @('pass1','pass2')"
param(
    [string]$Label = "",
    # The reading before a deploy: its values become artifacts/vps/picture.env (needs -DeployTag).
    [switch]$Baseline,
    # The tag about to be deployed: the *_VPS_TAG values the checks expect of the server after the deploy.
    [string]$DeployTag = "",
    [string[]]$Compare = @(),
    [string]$SshHost = "hrm-vps",
    [string]$AppDomain = "hr.161-97-185-71.sslip.io",
    [string]$SsoDomain = "sso.161-97-185-71.sslip.io",
    # The demo's address: the checks' HTTP client maps both host names to it (VPS_TARGET_IP; 127.0.0.1 is the local chain's).
    [string]$TargetIp = "161.97.185.71",
    [switch]$NoBuild,
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$pictures = Join-Path $RepoRoot "artifacts/vps/picture"

# What moves on the demo whatever the checks do, with its reason: never counted as a check's undeclared write.
$system = @(
    @{ Pattern = '^gateway_audit_db\.'; Reason = "every request leaves gateway audit rows, security events and user-name entries" },
    # PLAN-68 (review): Keycloak's sessions, events and the like move with every sign-in; its users, credentials, roles and realm
    # configuration do not, so a check that wrote one of those is reported as undeclared.
    @{ Pattern = '^keycloak_db\.(?!(user_entity|user_attribute|credential|user_role_mapping|user_group_membership|user_required_action|federated_identity|user_consent|user_consent_client_scope|keycloak_role|composite_role|keycloak_group|group_role_mapping|group_attribute|realm|realm_attribute|client|client_attributes|client_scope|client_scope_client|protocol_mapper|protocol_mapper_config|component|component_config|required_action_provider|authentication_flow|authentication_execution|authenticator_config|authenticator_config_entry|identity_provider)$)'; Reason = "every sign-in writes Keycloak sessions and events" },
    @{ Pattern = '\.(OutboxMessage|OutboxState|InboxState|[A-Za-z]*Outbox[A-Za-z]*|[A-Za-z]*Inbox[A-Za-z]*|ProcessedMessages)$'; Reason = "the message bus's outbox and inbox" },
    @{ Pattern = '\.DataProtectionKeys$'; Reason = "ASP.NET Core data protection keys" },
    # PLAN-68 (P8): the trail of a declared write, never data of its own: each service's entity audit rows and the receipts of the
    # integration messages its consumers take in (a check that wrote undeclared data still shows that data's table as undeclared).
    @{ Pattern = '\.AuditLogs$'; Reason = "the entity audit trail every declared write leaves" },
    @{ Pattern = '\.IntegrationMessageReceipts$'; Reason = "the inbox receipts of the messages a declared write publishes" },
    @{ Pattern = '\.(JobRuns|JobLocks|ScheduledJobRuns|HostedJobRuns|JobExecutions)$'; Reason = "hosted jobs record their runs" }
)

function Read-Json([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { throw "refresh-picture: $Path is missing." }
    return [System.IO.File]::ReadAllText($Path) | ConvertFrom-Json
}

if ($Compare.Count -gt 0) {
    if ($Compare.Count -ne 2) { throw "refresh-picture: -Compare takes two labels." }
    $before = Read-Json (Join-Path (Join-Path $pictures $Compare[0]) "tables.json")
    $after = Read-Json (Join-Path (Join-Path $pictures $Compare[1]) "tables.json")
    $declared = @(Read-Json (Join-Path (Join-Path $pictures $Compare[1]) "declared.json"))
    $owners = @{}
    foreach ($check in $declared) {
        foreach ($table in @($check.tables)) {
            $key = ([string]$table).ToLowerInvariant()
            if (-not $owners.ContainsKey($key)) { $owners[$key] = New-Object System.Collections.Generic.List[string] }
            $owners[$key].Add([string]$check.check)
        }
    }
    $names = New-Object System.Collections.Generic.SortedSet[string]
    foreach ($p in $before.tables.PSObject.Properties) { [void]$names.Add($p.Name) }
    foreach ($p in $after.tables.PSObject.Properties) { [void]$names.Add($p.Name) }
    $undeclared = 0
    $moved = 0
    Write-Output ("refresh-picture: {0} ({1}, {2}) -> {3} ({4}, {5})" -f $Compare[0], $before.runningTag, $before.takenAtUtc, $Compare[1], $after.runningTag, $after.takenAtUtc)
    foreach ($name in $names) {
        $a = [string]$before.tables.$name
        $b = [string]$after.tables.$name
        if ($a -eq $b) { continue }
        $moved++
        $counts = "{0} -> {1} rows" -f ($a.Split('|')[0]), ($b.Split('|')[0])
        $key = $name.ToLowerInvariant()
        if ($owners.ContainsKey($key)) {
            Write-Output ("  declared    {0}: {1} (by {2})" -f $name, $counts, (($owners[$key] | Select-Object -Unique) -join ", "))
            continue
        }
        $reason = $null
        foreach ($s in $system) { if ($name -match $s.Pattern) { $reason = $s.Reason; break } }
        if ($null -ne $reason) { Write-Output ("  system      {0}: {1} ({2})" -f $name, $counts, $reason); continue }
        $undeclared++
        Write-Output ("  UNDECLARED  {0}: {1}" -f $name, $counts)
    }
    Write-Output ("refresh-picture: {0} table(s) moved, {1} outside every declared scope" -f $moved, $undeclared)
    if ($undeclared -gt 0) { exit 1 }
    exit 0
}

if ($Baseline -and $DeployTag -notmatch '^[0-9a-f]{12}$') { throw "refresh-picture: -Baseline needs -DeployTag, the 12-hex tag about to be deployed." }
if ([string]::IsNullOrWhiteSpace($Label)) { $Label = if ($Baseline) { "before-deploy" } else { (Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ") } }
$dir = Join-Path $pictures $Label
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$env:VPS_SSH_HOST = $SshHost
$env:VPS_APP_DOMAIN = $AppDomain
$env:VPS_SSO_DOMAIN = $SsoDomain
$env:VPS_TARGET_IP = $TargetIp
$env:VPS_PICTURE_DIR = $dir
$env:VPS_PICTURE_DEPLOY_TAG = $DeployTag
# PLAN-69 (P8): the step is an acceptance test gated on RUN_ACCEPTANCE; without it the step is skipped and an earlier reading of the
# same label was taken for this one. The tool enables its own step, and refuses a picture.env this run did not write.
$previousRunAcceptance = $env:RUN_ACCEPTANCE
$env:RUN_ACCEPTANCE = "true"
$startedUtc = (Get-Date).ToUniversalTime()
$testArgs = @("test", (Join-Path $RepoRoot "src/Tests/HRManagement.AcceptanceTests/HRManagement.AcceptanceTests.csproj"),
    "--filter", "FullyQualifiedName~Picture_tool_reads_the_demo_for_the_server_checks", "--nologo", "-v", "q")
if ($NoBuild) { $testArgs += "--no-build" }
$null | & dotnet @testArgs
$code = $LASTEXITCODE
$env:VPS_PICTURE_DIR = $null
$env:VPS_PICTURE_DEPLOY_TAG = $null
$env:RUN_ACCEPTANCE = $previousRunAcceptance
if ($code -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $dir "picture.env"))) { throw "refresh-picture: the picture step failed (dotnet test exit $code)." }
foreach ($file in @("picture.env", "tables.json", "declared.json")) {
    $written = Get-Item -LiteralPath (Join-Path $dir $file) -ErrorAction SilentlyContinue
    if ($null -eq $written -or $written.LastWriteTimeUtc -lt $startedUtc) {
        throw "refresh-picture: $file under $Label was not written by this run (the picture step was skipped?): nothing is taken from an earlier reading."
    }
}
$tables = Read-Json (Join-Path $dir "tables.json")
$what = "a reading for -Compare (artifacts/vps/picture.env unchanged)"
if ($Baseline) {
    Copy-Item -LiteralPath (Join-Path $dir "picture.env") -Destination (Join-Path $RepoRoot "artifacts/vps/picture.env") -Force
    $what = "the baseline before deploying $DeployTag (artifacts/vps/picture.env written)"
}
Write-Output ("refresh-picture: {0}: running tag {1}, {2} values, {3} tables; {4}" -f $Label, $tables.runningTag,
    @(Get-Content -LiteralPath (Join-Path $dir "picture.env") | Where-Object { $_ -match '^[A-Z0-9_]+=' }).Count, @($tables.tables.PSObject.Properties).Count, $what)
exit 0
