#Requires -Version 7
<#
.SYNOPSIS
    AC-IDA-77d (PLAN-77, P-9): the urgent report of the class's own card, moved back by a number of hours.

.DESCRIPTION
    Applies the indexed fixture AC-IDA-77-report-aged to idcard_db (as its migrator, every value a psql variable) for one card of agency A:
    its open urgent report's time moves back by the given hours, so the card office's home page marks it past its deadline. No interface
    dates a report into the past, and the stack never shortens the deadline. Writes a JSON report with the fixture's record (name, file,
    SHA-256, role). No SQL of its own.

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/acceptance-ida077-age-report.ps1 -TenantId <guid> -CardId <guid> `
        -Hours 5 -EvidenceDir acceptance-evidence/AC-IDA-77
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [Parameter(Mandatory = $true)][string]$TenantId,
    [Parameter(Mandatory = $true)][string]$CardId,
    [Parameter(Mandatory = $true)][int]$Hours,
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-IDA-77" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }
if ($Hours -lt 1) { throw "Hours must be 1 or more." }

$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$applied = & $runner -Fixture "AC-IDA-77-report-aged" -Database "idcard_db" -PostgresContainer $container `
    -PostgresUser "idcard_migrator" -EvidenceDir $EvidenceDir -Variables @{
        tenant_id = $TenantId; card_id = $CardId; hours = [string]$Hours
    }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-IDA-77-report-aged was not applied (see the runner's line above)." }

$fixture = ($applied | Select-Object -Last 1) | ConvertFrom-Json
$report = [ordered]@{
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    cardId = $CardId
    hours = $Hours
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "report-aged-$CardId-$Hours.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
