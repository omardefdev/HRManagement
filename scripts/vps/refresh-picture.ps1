#Requires -Version 5.1
# PLAN-68 (P-9, D-68-6, AC-V1T-68h): the demo server's picture for the server checks, taken by one tool, never by hand.
#
#   Read (after each deploy, and after a pass of the checks that write):
#     pwsh -NoProfile -File scripts/vps/refresh-picture.ps1 [-Label after-deploy] [-NoBuild]
#   It runs the picture step of the server checks (AcOps36VpsBootTests.Picture_tool_reads_the_demo_for_the_server_checks), read-only
#   on the server, and writes under artifacts/vps/picture/<label>/ (git-ignored):
#     picture.env    every stored value the server checks compare with (PAY059_VPS_*, SEP060_VPS_*, ...), by their own expressions;
#                    copied to artifacts/vps/picture.env, which the checks read when the variables are not set
#     tables.json    each table of each database: its row count and the md5 of its rows
#     declared.json  what each server check declares it writes ([VpsWrites]: kind, scope, tables)
#
#   Compare two readings (what moved, by table, declared apart from undeclared; exit 1 on anything undeclared):
#     pwsh -NoProfile -Command "& ./scripts/vps/refresh-picture.ps1 -Compare @('pass1','pass2')"
param(
    [string]$Label = "",
    [string[]]$Compare = @(),
    [string]$SshHost = "hrm-vps",
    [string]$AppDomain = "hr.161-97-185-71.sslip.io",
    [string]$SsoDomain = "sso.161-97-185-71.sslip.io",
    [switch]$NoBuild,
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$pictures = Join-Path $RepoRoot "artifacts/vps/picture"

# What moves on the demo whatever the checks do, with its reason: never counted as a check's undeclared write.
$system = @(
    @{ Pattern = '^gateway_audit_db\.'; Reason = "every request leaves gateway audit rows, security events and user-name entries" },
    @{ Pattern = '^keycloak_db\.'; Reason = "every sign-in writes Keycloak sessions and events" },
    @{ Pattern = '\.(OutboxMessage|OutboxState|InboxState|[A-Za-z]*Outbox[A-Za-z]*|[A-Za-z]*Inbox[A-Za-z]*|ProcessedMessages)$'; Reason = "the message bus's outbox and inbox" },
    @{ Pattern = '\.DataProtectionKeys$'; Reason = "ASP.NET Core data protection keys" },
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
    Write-Output ("refresh-picture: {0} ({1}, {2}) -> {3} ({4}, {5})" -f $Compare[0], $before.tag, $before.takenAtUtc, $Compare[1], $after.tag, $after.takenAtUtc)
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

if ([string]::IsNullOrWhiteSpace($Label)) { $Label = (Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ") }
$dir = Join-Path $pictures $Label
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$env:VPS_SSH_HOST = $SshHost
$env:VPS_APP_DOMAIN = $AppDomain
$env:VPS_SSO_DOMAIN = $SsoDomain
$env:VPS_PICTURE_DIR = $dir
$testArgs = @("test", (Join-Path $RepoRoot "src/Tests/HRManagement.AcceptanceTests/HRManagement.AcceptanceTests.csproj"),
    "--filter", "FullyQualifiedName~Picture_tool_reads_the_demo_for_the_server_checks", "--nologo", "-v", "q")
if ($NoBuild) { $testArgs += "--no-build" }
$null | & dotnet @testArgs
$code = $LASTEXITCODE
$env:VPS_PICTURE_DIR = $null
if ($code -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $dir "picture.env"))) { throw "refresh-picture: the picture step failed (dotnet test exit $code)." }
Copy-Item -LiteralPath (Join-Path $dir "picture.env") -Destination (Join-Path $RepoRoot "artifacts/vps/picture.env") -Force
$tables = Read-Json (Join-Path $dir "tables.json")
Write-Output ("refresh-picture: {0}: tag {1}, {2} values, {3} tables; artifacts/vps/picture.env refreshed" -f $Label, $tables.tag,
    @(Get-Content -LiteralPath (Join-Path $dir "picture.env") | Where-Object { $_ -match '^[A-Z0-9_]+=' }).Count, @($tables.tables.PSObject.Properties).Count)
exit 0
