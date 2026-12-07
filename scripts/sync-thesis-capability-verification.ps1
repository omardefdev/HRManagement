#Requires -Version 5.1
# PLAN-65 (section 4, rule 3, AC-V1-65g): the thesis capability register is written only from fresh acceptance evidence that proves its claim.
# It reads every AC's state as PLAN-41's summary computes it (scripts/acceptance-evidence-lib.ps1: freshness against the code tree of
# -Head, the scenarios, the owner file's provesClaim), never a folder's result.json alone. A capability's row moves from "implemented,
# verification not complete" to "implemented and verified" only when at least one of its ACs is a fresh Pass that proves its claim and
# every other AC of it that has evidence is one too (an AC that never ran, NotRun, does not block). A Stale, Incomplete, Fail or Blocked
# AC, or a Pass that does not prove its claim, writes nothing. The script never downgrades a row.
#
#   pwsh scripts/sync-thesis-capability-verification.ps1                       # the report only
#   pwsh scripts/sync-thesis-capability-verification.ps1 -WhatIf -ReportPath x  # the report, and what -Apply would write, as JSON
#   pwsh scripts/sync-thesis-capability-verification.ps1 -Apply                # writes the register
# ASCII only; Windows PowerShell 5.1 and PowerShell 7. The register's Arabic states are built from their code points.
param(
    [string]$EvidenceDir = $(if ($env:ACCEPTANCE_EVIDENCE_DIR) { $env:ACCEPTANCE_EVIDENCE_DIR } else { "acceptance-evidence" }),
    [string]$RepoRoot = "",
    [string]$Ownership = "tests/acceptance/ac-ownership.json",
    [string]$RegisterPath = "docs/THESIS_CAPABILITY_TRUTH_REGISTER_CURRENT.md",
    [string]$Head = "HEAD",
    # Tests: a fixed code tree instead of the tree of -Head.
    [string]$CodeTree = "",
    [int]$MaxAgeDays = 30,
    [string]$ReportPath = "",
    [switch]$Apply,
    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
. (Join-Path (Join-Path $RepoRoot "scripts") "acceptance-evidence-lib.ps1")

function Resolve-RepoPath([string]$Path) {
    if ([System.IO.Path]::IsPathRooted($Path)) { return $Path }
    return Join-Path $RepoRoot $Path
}

$evidencePath = Resolve-RepoPath $EvidenceDir
$registerFile = Resolve-RepoPath $RegisterPath
if ([string]::IsNullOrWhiteSpace($CodeTree)) { $CodeTree = Get-AcceptanceCodeTree -RepoRoot $RepoRoot -Commit $Head }
$owners = Get-AcceptanceOwnership -Path (Resolve-RepoPath $Ownership)
$nowUtc = (Get-Date).ToUniversalTime()

$notVerified = [regex]::Unescape("\u0645\u0646\u0641\u0630 \u0648\u0644\u0645 \u064a\u0643\u062a\u0645\u0644 \u0627\u0644\u062a\u062d\u0642\u0642")
$verified = [regex]::Unescape("\u0645\u0646\u0641\u0630 \u0648\u0645\u062a\u062d\u0642\u0642")

# AC -> the capabilities its evidence speaks for.
$acToCapabilities = [ordered]@{
    "AC-01" = @("CAP-TEN-01"); "AC-02" = @("CAP-TEN-01"); "AC-03" = @("CAP-TEN-01")
    "AC-04" = @("CAP-TEN-01", "CAP-TEN-05"); "AC-05" = @("CAP-TEN-04"); "AC-06" = @("CAP-TEN-01")
    "AC-07" = @("CAP-ONB-01"); "AC-08" = @("CAP-TEN-03")
    "AC-09" = @("CAP-POL-02"); "AC-10" = @("CAP-POL-01", "CAP-POL-02")
    "AC-11" = @("CAP-WF-01", "CAP-WF-02"); "AC-12" = @("CAP-WF-01")
    "AC-13" = @("CAP-COD-01"); "AC-14" = @("CAP-ORG-02")
    "AC-15" = @("CAP-INT-01"); "AC-16" = @("CAP-INT-01"); "AC-17" = @("CAP-INT-01"); "AC-18" = @("CAP-INT-01")
    "AC-19" = @("CAP-TEN-02"); "AC-20" = @("CAP-TEN-05", "CAP-DB-01")
    "AC-21" = @("CAP-PAY-01"); "AC-22" = @("CAP-PAY-02")
    "AC-23" = @("CAP-PAY-01"); "AC-24" = @("CAP-PAY-04", "CAP-PAY-05"); "AC-25" = @("CAP-PAY-06")
    "AC-26" = @("CAP-PRV-01"); "AC-31" = @("CAP-TEN-01")
    "AC-27" = @("CAP-PRV-01"); "AC-28" = @("CAP-FILE-01"); "AC-29" = @("CAP-FILE-02"); "AC-30" = @("CAP-INT-01")
    "AC-32" = @("CAP-LOG-02"); "AC-33" = @("CAP-LOG-02")
    "AC-34" = @("CAP-OPS-01"); "AC-35" = @("CAP-OPS-01"); "AC-36" = @("CAP-PDF-01"); "AC-37" = @("CAP-INT-01")
}

$rows = @{}
foreach ($row in @(Get-AcceptanceRows -EvidenceDir $evidencePath -Ownership $owners -CodeTree $CodeTree -NowUtc $nowUtc -MaxAgeDays $MaxAgeDays)) {
    $rows[[string]$row.ac] = $row
}

$capabilities = [ordered]@{}
foreach ($ac in @($acToCapabilities.Keys)) {
    foreach ($cap in @($acToCapabilities[$ac])) {
        if (-not $capabilities.Contains($cap)) { $capabilities[$cap] = @() }
        $row = $rows[$ac]
        $status = if ($null -eq $row) { "NotRun" } else { [string]$row.status }
        $proves = ($null -ne $row) -and [bool]$row.provesClaim
        $freshness = if ($null -ne $row) { [string]$row.freshness } else { "-" }
        $capabilities[$cap] = @($capabilities[$cap]) + @([pscustomobject]@{ ac = $ac; status = $status; freshness = $freshness; provesClaim = $proves })
    }
}

$report = New-Object System.Collections.Generic.List[object]
foreach ($cap in @($capabilities.Keys)) {
    $acs = @($capabilities[$cap])
    $withEvidence = @($acs | Where-Object { $_.status -ne "NotRun" })
    $proving = @($withEvidence | Where-Object { $_.status -eq "Pass" -and $_.provesClaim })
    $blocking = @($withEvidence | Where-Object { -not ($_.status -eq "Pass" -and $_.provesClaim) })
    [void]$report.Add([ordered]@{
            capability = $cap
            ready = ($proving.Count -gt 0 -and $blocking.Count -eq 0)
            acs = $acs
            blockedBy = @($blocking | ForEach-Object { "$($_.ac) $($_.status)$(if ($_.status -eq 'Pass') { ' (does not prove its claim)' })" })
        })
}

Write-Host "Capabilities and their acceptance evidence (code tree $(Get-AcceptanceShort $CodeTree)):"
foreach ($entry in $report) {
    $state = if ($entry.ready) { "ready" } else { "not ready" }
    $why = if ($entry.blockedBy.Count -gt 0) { " - blocked by $($entry.blockedBy -join ', ')" } else { "" }
    Write-Host "  $($entry.capability): $state <= $((@($entry.acs) | ForEach-Object { "$($_.ac) $($_.status)" }) -join ', ')$why"
}

$content = $null
if (Test-Path -LiteralPath $registerFile) { $content = [System.IO.File]::ReadAllText($registerFile, (New-Object System.Text.UTF8Encoding($false))) }
else { Write-Warning "Register not found: $registerFile" }

$writes = New-Object System.Collections.Generic.List[string]
$updated = $content
if ($null -ne $content) {
    foreach ($entry in @($report | Where-Object { $_.ready })) {
        $pattern = "(\| " + [regex]::Escape($entry.capability) + " \|[^|]+\| )" + [regex]::Escape($notVerified) + "( \|)"
        if ([regex]::IsMatch($updated, $pattern)) {
            [void]$writes.Add($entry.capability)
            $updated = [regex]::Replace($updated, $pattern, ('$1' + $verified + '$2'), 1)
        }
    }
}

foreach ($cap in $writes) {
    $verb = if ($Apply -and -not $WhatIf) { "[Updated]" } else { "[Would update]" }
    Write-Host "$verb $cap"
}

if (-not [string]::IsNullOrWhiteSpace($ReportPath)) {
    $reportFile = Resolve-RepoPath $ReportPath
    $reportDir = Split-Path -Parent $reportFile
    if ($reportDir) { New-Item -ItemType Directory -Force -Path $reportDir | Out-Null }
    $json = [ordered]@{
        codeTree = $CodeTree
        evidenceDir = $evidencePath
        capabilities = $report.ToArray()
        wouldWrite = $writes.ToArray()
    } | ConvertTo-Json -Depth 8
    [System.IO.File]::WriteAllText($reportFile, $json + "`n", (New-Object System.Text.UTF8Encoding($false)))
}

if ($Apply -and -not $WhatIf -and $writes.Count -gt 0) {
    [System.IO.File]::WriteAllText($registerFile, $updated, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "Updated $($writes.Count) capability row(s) in $RegisterPath"
}
elseif ($Apply -and -not $WhatIf) {
    Write-Host "No register rows updated (no ready capability still marked as not verified)."
}
exit 0
