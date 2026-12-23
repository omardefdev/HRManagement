#Requires -Version 7
<#
.SYNOPSIS
    AC-TBH-78b (PLAN-78, P-11): the emergency override of the class's own recommendation, moved back by a number of hours.

.DESCRIPTION
    Applies the indexed fixture AC-TBH-78-override-aged to hr_health_db (as its migrator, every value a psql variable) for one
    recommendation of agency A: its unreviewed override's time and deadline move back by the given hours, so the overrides' list marks it
    past its deadline. No interface dates an override into the past, and the stack never shortens the review's hours. Writes a JSON report
    with the fixture's record (name, file, SHA-256, role). No SQL of its own.

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/acceptance-tbh078-age-override.ps1 -TenantId <guid> -RecommendationId <guid> `
        -Hours 73 -EvidenceDir acceptance-evidence/AC-TBH-78
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [Parameter(Mandatory = $true)][string]$TenantId,
    [Parameter(Mandatory = $true)][string]$RecommendationId,
    [Parameter(Mandatory = $true)][int]$Hours,
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-TBH-78" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }
if ($Hours -lt 1) { throw "Hours must be 1 or more." }

$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$applied = & $runner -Fixture "AC-TBH-78-override-aged" -Database "hr_health_db" -PostgresContainer $container `
    -PostgresUser "hr_health_migrator" -EvidenceDir $EvidenceDir -Variables @{
        tenant_id = $TenantId; recommendation_id = $RecommendationId; hours = [string]$Hours
    }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-TBH-78-override-aged was not applied (see the runner's line above)." }

$fixture = ($applied | Select-Object -Last 1) | ConvertFrom-Json
$report = [ordered]@{
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    recommendationId = $RecommendationId
    hours = $Hours
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "override-aged-$RecommendationId-$Hours.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
