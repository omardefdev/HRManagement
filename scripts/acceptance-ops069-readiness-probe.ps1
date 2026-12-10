#Requires -Version 7
<#
.SYNOPSIS
    AC-OPS-69h (PLAN-69, P-14): the readiness script refuses a database holding one row of an agency that no registry knows.

.DESCRIPTION
    Plants one row of a new, unknown agency in it_infra_db's SeedPackReceipts through the indexed fixture
    AC-OPS-69-unknown-agency-row (as it_infra_db's migrator), reads the stack with scripts/ops069-rls-readiness.ps1 as hrm_backup
    (read-only), then takes the row away through AC-OPS-69-unknown-agency-row-remove and reads again. Writes a JSON report: the
    verdict and exit code of both reads, and the problem lines that name the planted table. No SQL of its own; no value of an env
    file is printed.

.EXAMPLE
    pwsh -NoProfile -File scripts/acceptance-ops069-readiness-probe.ps1 -ComposeProject hrm-acceptance -EvidenceDir acceptance-evidence/AC-OPS-69
#>
param(
    [string]$ComposeProject = "hrm-acceptance",
    [string]$EvidenceDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" `
    --format "{{.Names}}" | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($container)) { throw "The $ComposeProject PostgreSQL container is not running." }
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $root "artifacts/acceptance/evidence/AC-OPS-69" }
if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }

$agency = [guid]::NewGuid().ToString("D")
$runner = Join-Path $PSScriptRoot "acceptance-apply-fixture.ps1"
$readiness = Join-Path $PSScriptRoot "ops069-rls-readiness.ps1"

function Read-Readiness([string]$Name) {
    $out = Join-Path $EvidenceDir "readiness-$Name.json"
    $text = & pwsh -NoProfile -File $readiness -ComposeProject $ComposeProject -User hrm_backup -OutFile $out 2>&1 | Out-String
    return [ordered]@{ exitCode = $LASTEXITCODE; report = $out; output = $text }
}

$planted = & $runner -Fixture "AC-OPS-69-unknown-agency-row" -Database "it_infra_db" -PostgresContainer $container `
    -PostgresUser "it_infra_migrator" -EvidenceDir $EvidenceDir -Variables @{ tenant_id = $agency }
if ($LASTEXITCODE -ne 0) { throw "The fixture AC-OPS-69-unknown-agency-row was not applied (see the runner's line above)." }
try {
    $withRow = Read-Readiness "planted"
}
finally {
    & $runner -Fixture "AC-OPS-69-unknown-agency-row-remove" -Database "it_infra_db" -PostgresContainer $container `
        -PostgresUser "it_infra_migrator" -EvidenceDir $EvidenceDir -Variables @{ tenant_id = $agency } | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The fixture AC-OPS-69-unknown-agency-row-remove was not applied." }
}
$afterRemoval = Read-Readiness "after-removal"

$namesTable = @(($withRow.output -split "`r?`n") | Where-Object { $_ -match 'it_infra_db' -and $_ -match 'SeedPackReceipts' })
$report = [ordered]@{
    plantedAgency = $agency
    plantedFixture = (($planted | Select-Object -Last 1) | ConvertFrom-Json).fixture
    withRow = [ordered]@{ exitCode = $withRow.exitCode; report = $withRow.report; linesNamingTheTable = $namesTable }
    afterRemoval = [ordered]@{ exitCode = $afterRemoval.exitCode; report = $afterRemoval.report }
}
$json = $report | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText((Join-Path $EvidenceDir "readiness-probe.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($report | ConvertTo-Json -Compress -Depth 6)
exit 0
