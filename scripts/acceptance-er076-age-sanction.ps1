#Requires -Version 7
<#
.SYNOPSIS
    AC-ER-76c, AC-ER-76d (PLAN-76, P-11): the class's own disciplinary sanction in force, its dates moved back by a number of days.

.DESCRIPTION
    Applies the indexed fixture AC-ER-76-sanction-aged to hr_core_db (as its migrator, every value a psql variable) for one decision's
    sanction row of agency A: its effect's day, its suspension's last day, its blocks' last days and its erasure's day move back by the
    given days, so a suspension's last day has passed (the return job's next pass brings the employee back) or a promotion's block has
    ended. No interface dates a sanction into the past, and the stack never shortens a period. Writes a JSON report with the fixture's
    record (name, file, SHA-256, role). No SQL of its own.

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/acceptance-er076-age-sanction.ps1 -TenantId <guid> -ActionId <guid> `
        -Days 11 -EvidenceDir acceptance-evidence/AC-ER-76
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [Parameter(Mandatory = $true)][string]$TenantId,
    [Parameter(Mandatory = $true)][string]$ActionId,
    [Parameter(Mandatory = $true)][int]$Days,
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-ER-76" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }
if ($Days -lt 1) { throw "Days must be 1 or more." }

$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$applied = & $runner -Fixture "AC-ER-76-sanction-aged" -Database "hr_core_db" -PostgresContainer $container `
    -PostgresUser "hr_core_migrator" -EvidenceDir $EvidenceDir -Variables @{
        tenant_id = $TenantId; action_id = $ActionId; days = [string]$Days
    }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-ER-76-sanction-aged was not applied (see the runner's line above)." }

$fixture = ($applied | Select-Object -Last 1) | ConvertFrom-Json
$report = [ordered]@{
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    actionId = $ActionId
    days = $Days
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "sanction-aged-$ActionId-$Days.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
