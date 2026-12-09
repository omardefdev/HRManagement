<#
.SYNOPSIS
    AC-19: inject read-model drift, reconcile dry-run/live, capture before/after reports.

.EXAMPLE
    pwsh scripts/acceptance-analytics-reconcile.ps1
#>
param(
    [string]$PostgresContainer = "",
    # PLAN-69 (P-9): reads as hrm_backup (read-only), the fixture as analytics_db's migrator; never the administrator.
    [string]$PostgresUser = "hrm_backup",
    [string]$FixtureRole = "analytics_migrator",
    [string]$AnalyticsDatabase = "analytics_db",
    [string]$TenantId = "a0000001-0000-4000-8000-000000000001",
    [string]$OutputPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputPath) {
    $evidenceRoot = if ($env:ACCEPTANCE_EVIDENCE_DIR) {
        $env:ACCEPTANCE_EVIDENCE_DIR
    } else {
        Join-Path $root "acceptance-evidence"
    }
    $OutputPath = Join-Path $evidenceRoot "AC-19\read-model-discovery.json"
}

if ([string]::IsNullOrWhiteSpace($PostgresContainer)) {
    $PostgresContainer = docker ps `
        --filter "label=com.docker.compose.project=hrm-acceptance" `
        --filter "label=com.docker.compose.service=postgresql" `
        --format "{{.Names}}" | Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($PostgresContainer)) {
    throw "The hrm-acceptance PostgreSQL container is not running."
}

function Invoke-PgScalar([string]$Sql) {
    $out = docker exec $PostgresContainer psql -X -v ON_ERROR_STOP=1 `
        -U $PostgresUser -d $AnalyticsDatabase -t -A -c $Sql 2>&1
    if ($LASTEXITCODE -ne 0) { throw "psql failed: $out" }
    return ($out | Out-String).Trim()
}

Write-Host "=== AC-19 Analytics read-model reconciliation ===" -ForegroundColor Cyan
try {
    $TenantId = ([guid]::Parse($TenantId)).ToString("D")
}
catch {
    throw "TenantId must be a GUID."
}

$readModelId = Invoke-PgScalar @"
SELECT "Id"::text FROM "ReadModels"
WHERE "TenantId" = '$TenantId'
ORDER BY "Name" LIMIT 1;
"@
if (-not $readModelId) {
    throw "No ReadModels exist in $AnalyticsDatabase. Acceptance v2 analytics seed is incomplete."
}

$before = Invoke-PgScalar @"
SELECT json_build_object(
  'id', "Id",
  'name', "Name",
  'lastFingerprint', "LastFingerprint",
  'schema', "Schema",
  'tenantId', "TenantId"
)::text FROM "ReadModels" WHERE "Id" = '$readModelId';
"@

# PLAN-68 (D-68-4): the drift is the scenario, written by the named fixture AC-19-read-model-drift through its runner, as the role
# that migrates analytics_db on this stack, every value a psql variable; its name and hash go into AC-19's evidence.
$fixtureRunner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$fixtureRecord = & $fixtureRunner -Fixture "AC-19-read-model-drift" -Database $AnalyticsDatabase `
    -PostgresContainer $PostgresContainer -PostgresUser $FixtureRole -EvidenceDir (Split-Path -Parent $OutputPath) `
    -Variables @{ read_model_id = $readModelId; tenant_id = $TenantId }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-19-read-model-drift was not applied (see the runner's line above)." }
$fixture = ($fixtureRecord | Select-Object -Last 1) | ConvertFrom-Json

$outputDirectory = Split-Path -Parent $OutputPath
if ($outputDirectory) {
    New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
}

$result = [ordered]@{
    readModelId = $readModelId
    database = $AnalyticsDatabase
    tenantId = $TenantId
    postgresContainer = $PostgresContainer
    before = ($before | ConvertFrom-Json)
    driftInjected = $true
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    capturedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Output ($result | ConvertTo-Json -Depth 8 -Compress)
exit 0
