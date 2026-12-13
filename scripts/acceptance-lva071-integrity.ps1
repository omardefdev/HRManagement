#Requires -Version 7
<#
.SYNOPSIS
    AC-LVA-71h (PLAN-71, P-10, P-11): two leave requests without a service transaction of their own, as the data from before PLAN-71 holds.

.DESCRIPTION
    Applies the indexed fixture AC-LVA-71-approved-without-transaction to hr_contracts_db (as its migrator, every value a psql variable)
    for a test employee of agency A: one approved request of a type without a balance and one pending request, neither with a
    transaction. No interface makes such a request any more (every request is created with its own transaction). Writes a JSON report
    with the fixture's record (name, file, SHA-256, role). No SQL of its own.

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/acceptance-lva071-integrity.ps1 -TenantId <guid> -EmployeeId <guid> -OrgUnitId <guid> `
        -ApprovedId <guid> -ApprovedStart 2027-03-07 -PendingId <guid> -PendingStart 2027-03-14 -EvidenceDir acceptance-evidence/AC-LVA-71
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [Parameter(Mandatory = $true)][string]$TenantId,
    [Parameter(Mandatory = $true)][string]$EmployeeId,
    [Parameter(Mandatory = $true)][string]$OrgUnitId,
    [Parameter(Mandatory = $true)][string]$ApprovedId,
    [Parameter(Mandatory = $true)][string]$ApprovedStart,
    [Parameter(Mandatory = $true)][string]$PendingId,
    [Parameter(Mandatory = $true)][string]$PendingStart,
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-LVA-71" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }

$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$applied = & $runner -Fixture "AC-LVA-71-approved-without-transaction" -Database "hr_contracts_db" -PostgresContainer $container `
    -PostgresUser "hr_contracts_migrator" -EvidenceDir $EvidenceDir -Variables @{
        tenant_id = $TenantId; employee_id = $EmployeeId; org_unit_id = $OrgUnitId
        approved_id = $ApprovedId; approved_start = $ApprovedStart; pending_id = $PendingId; pending_start = $PendingStart
    }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-LVA-71-approved-without-transaction was not applied (see the runner's line above)." }

$fixture = ($applied | Select-Object -Last 1) | ConvertFrom-Json
$report = [ordered]@{
    fixture = [ordered]@{ name = $fixture.fixture; file = $fixture.file; sha256 = $fixture.sha256; role = $fixture.role }
    approvedId = $ApprovedId
    pendingId = $PendingId
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "integrity-fixture.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
