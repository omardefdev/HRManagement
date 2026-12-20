#Requires -Version 7
<#
.SYNOPSIS
    AC-ER-75c, AC-ER-75d (PLAN-75, P-10): the class's own notified disciplinary decision, its notification and deadline moved back by the
    appeal's window and a day.

.DESCRIPTION
    Applies the indexed fixture AC-ER-75-notification-aged to compliance_db (as its migrator, every value a psql variable) for one
    decision of agency A that is notified (DecisionState 2): its notification day and its appeal deadline move back by the window and a
    day, so the deadline is yesterday. The finality job's next pass makes it final, and an appeal is refused as late. No interface dates
    a notification into the past by more than its approval allows, and the stack never shortens the window. Writes a JSON report with the
    fixture's record (name, file, SHA-256, role). No SQL of its own.

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/acceptance-er075-age-notification.ps1 -TenantId <guid> -ActionId <guid> `
        -WindowDays 15 -EvidenceDir acceptance-evidence/AC-ER-75
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [Parameter(Mandatory = $true)][string]$TenantId,
    [Parameter(Mandatory = $true)][string]$ActionId,
    [int]$WindowDays = 15,
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-ER-75" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }

$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$applied = & $runner -Fixture "AC-ER-75-notification-aged" -Database "compliance_db" -PostgresContainer $container `
    -PostgresUser "compliance_migrator" -EvidenceDir $EvidenceDir -Variables @{
        tenant_id = $TenantId; action_id = $ActionId; window_days = [string]$WindowDays
    }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-ER-75-notification-aged was not applied (see the runner's line above)." }

$fixture = ($applied | Select-Object -Last 1) | ConvertFrom-Json
$report = [ordered]@{
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    actionId = $ActionId
    windowDays = $WindowDays
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "notification-aged-$ActionId.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
