# PLAN-64 (P-14): the legacy end-of-service settlements and the older AdvanceFinalRecovery deductions of an agency, read-only:
# GET api/payroll/end-of-service/legacy-report (policy Module.Payroll, central scope). It lists:
#   - every settlement older than PLAN-64 (typed by a person, or calculated with no inputs' snapshot): read-only, never approved,
#     recalculated or paid by the new path;
#   - every older AdvanceFinalRecovery deduction: applied by a run, marked by the SEP064 migration as covered by its separation's
#     settlement (SettledBySettlementId), or left for a person to review (neither, or marked by a legacy settlement never paid);
#   - the advance installments still open of an employee with a legacy settlement (a legacy calculation deducted the outstanding
#     advances without marking them): for a person to review before a rehire's run or a new settlement takes them.
# The rows go to a CSV under artifacts/sep064/ (one row per item, a kind column), and a summary is printed.
#
# The demo and Production keep the password grant closed, so the script signs in with what a person already holds: a signed-in
# session's cookie (the Cookie header's value) or a bearer token, each taken from an environment variable by its NAME (never a
# command-line argument), and never printed:
#   $env:HRM_SESSION_COOKIE = '<the Cookie header of a signed-in gateway session>'
#   pwsh -NoProfile -File scripts/sep064-legacy-settlements-report.ps1 -BaseUrl https://hr.example.org
#   pwsh -NoProfile -File scripts/sep064-legacy-settlements-report.ps1 -BaseUrl http://localhost:6200 -TokenVariable HRM_BEARER_TOKEN
# -Json prints the answer as it came; -SelfTest checks the list handling with 0, 1 and 2 items (PowerShell 7 unrolls a JSON array of
# one item into an object: every list is wrapped with @() before it is counted).
# ASCII only, Windows PowerShell 5.1-compatible syntax.
param(
    [string]$BaseUrl = "http://localhost:6200",
    [string]$CookieVariable = "HRM_SESSION_COOKIE",
    [string]$TokenVariable = "",
    [string]$OutDir = "",
    [switch]$Json,
    [switch]$SelfTest
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($root)) { $root = (Get-Location).Path }
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $root "artifacts/sep064" }

function Get-Rows($report) {
    $rows = @()
    foreach ($s in @($report.legacySettlements | Where-Object { $null -ne $_ })) {
        $rows += [pscustomobject][ordered]@{
            kind = "settlement"; id = $s.id; employeeId = $s.employeeId; separationRecordId = $s.separationRecordId; status = $s.status
            amount = $s.netSettlement; netPayable = $s.netPayable; legacy = $s.isLegacy; hasSnapshot = $s.hasSnapshot
            applied = ""; settledBySettlementId = ""; review = ""; sourceReference = ""; createdAt = $s.createdAt
        }
    }
    foreach ($d in @($report.finalRecoveries | Where-Object { $null -ne $_ })) {
        $rows += [pscustomobject][ordered]@{
            kind = "finalRecovery"; id = $d.id; employeeId = $d.employeeId; separationRecordId = ""; status = ""
            amount = $d.amount; netPayable = ""; legacy = ""; hasSnapshot = ""
            applied = $d.applied; settledBySettlementId = $d.settledBySettlementId; review = $d.review; sourceReference = $d.sourceReference
            createdAt = $d.createdAt
        }
    }
    foreach ($i in @($report.openInstallments | Where-Object { $null -ne $_ })) {
        $rows += [pscustomobject][ordered]@{
            kind = "openInstallment"; id = $i.id; employeeId = $i.employeeId; separationRecordId = ""; status = ""
            amount = $i.amount; netPayable = ""; legacy = ""; hasSnapshot = ""
            applied = $false; settledBySettlementId = ""; review = $true; sourceReference = $i.sourceReference
            createdAt = $i.createdAt
        }
    }
    return ,$rows
}

function Get-Lines($report, $rows) {
    $lines = New-Object System.Collections.Generic.List[string]
    $settlements = @($rows | Where-Object { $_.kind -eq "settlement" })
    $recoveries = @($rows | Where-Object { $_.kind -eq "finalRecovery" })
    $lines.Add("Legacy end-of-service report at $($report.generatedAt)")
    $lines.Add("Legacy settlements (typed, or with no inputs' snapshot): $($settlements.Count)")
    foreach ($group in @($settlements | Group-Object -Property status)) { $lines.Add("  - $($group.Name): $($group.Count)") }
    $marked = @($recoveries | Where-Object { $_.settledBySettlementId }).Count
    $applied = @($recoveries | Where-Object { $_.applied -eq $true }).Count
    $review = @($recoveries | Where-Object { $_.review -eq $true }).Count
    $lines.Add("Older AdvanceFinalRecovery deductions: $($recoveries.Count) (applied $applied, marked by the migration $marked, to review $review)")
    foreach ($r in @($recoveries | Where-Object { $_.review -eq $true })) { $lines.Add("  - review: $($r.id) employee $($r.employeeId) amount $($r.amount)") }
    $open = @($rows | Where-Object { $_.kind -eq "openInstallment" })
    $lines.Add("Open advance installments of employees with a legacy settlement (to review): $($open.Count)")
    foreach ($i in $open) { $lines.Add("  - review: installment $($i.id) employee $($i.employeeId) amount $($i.amount)") }
    return $lines
}

if ($SelfTest) {
    $failures = @()
    $sample = '{"generatedAt":"2026-12-05T00:00:00Z","legacySettlements":SETTLEMENTS,"finalRecoveries":RECOVERIES,"openInstallments":INSTALLMENTS}'
    $settlement = '{"id":"00000000-0000-0000-0000-00000000000X","employeeId":"10000000-0000-0000-0000-00000000000X","separationRecordId":null,"status":"Paid","netSettlement":1.5,"netPayable":1.5,"isLegacy":true,"hasSnapshot":false,"createdAt":"2026-01-01T00:00:00Z"}'
    $recovery = '{"id":"20000000-0000-0000-0000-00000000000X","employeeId":"10000000-0000-0000-0000-00000000000X","amount":2.5,"applied":false,"settledBySettlementId":null,"review":true,"sourceReference":"s","createdAt":"2026-01-01T00:00:00Z"}'
    $installment = '{"id":"30000000-0000-0000-0000-00000000000X","employeeId":"10000000-0000-0000-0000-00000000000X","amount":5000,"installmentNumber":X,"dueDate":"2026-01-01","sourceReference":"AdvanceRequestId=x","createdAt":"2026-01-01T00:00:00Z"}'
    foreach ($n in 0, 1, 2) {
        $s = "[" + ((@(1..2) | Select-Object -First $n | ForEach-Object { $settlement -creplace 'X', "$_" }) -join ",") + "]"
        $r = "[" + ((@(1..2) | Select-Object -First $n | ForEach-Object { $recovery -creplace 'X', "$_" }) -join ",") + "]"
        $o = "[" + ((@(1..2) | Select-Object -First $n | ForEach-Object { $installment -creplace 'X', "$_" }) -join ",") + "]"
        $report = ((($sample -creplace 'SETTLEMENTS', $s) -creplace 'RECOVERIES', $r) -creplace 'INSTALLMENTS', $o) | ConvertFrom-Json
        $rows = Get-Rows $report
        if (@($rows).Count -ne (3 * $n)) { $failures += "with $n items: $(@($rows).Count) rows, not $(3 * $n)" }
        $text = (Get-Lines $report $rows) -join "`n"
        foreach ($label in @("Legacy settlements (typed, or with no inputs' snapshot): $n", "Older AdvanceFinalRecovery deductions: $n (applied 0, marked by the migration 0, to review $n)", "Open advance installments of employees with a legacy settlement (to review): $n")) {
            if (-not $text.Contains($label)) { $failures += "with $n items: '$label' missing" }
        }
        $csv = @($rows | ConvertTo-Csv -NoTypeInformation -WarningAction SilentlyContinue)
        $expected = if ($n -eq 0) { 0 } else { 1 + 3 * $n }
        if ($csv.Count -ne $expected) { $failures += "with $n items: $($csv.Count) CSV lines, not $expected" }
    }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Host "[FAIL] $_" }
        exit 1
    }
    Write-Host "[PASS] sep064-legacy-settlements-report self-test: lists of 0, 1 and 2 items counted, printed and written"
    exit 0
}

$headers = @{ "Accept" = "application/json" }
if (-not [string]::IsNullOrWhiteSpace($TokenVariable)) {
    $token = [Environment]::GetEnvironmentVariable($TokenVariable)
    if ([string]::IsNullOrWhiteSpace($token)) { Write-Host "[FAIL] the variable $TokenVariable is empty"; exit 2 }
    $headers["Authorization"] = "Bearer $token"
    $token = $null
} else {
    $cookie = [Environment]::GetEnvironmentVariable($CookieVariable)
    if ([string]::IsNullOrWhiteSpace($cookie)) { Write-Host "[FAIL] the variable $CookieVariable is empty (a signed-in session's Cookie header)"; exit 2 }
    $headers["Cookie"] = $cookie
    $cookie = $null
}

$uri = $BaseUrl.TrimEnd('/') + "/ui/payroll/api/payroll/end-of-service/legacy-report"
try {
    $response = Invoke-WebRequest -Uri $uri -Headers $headers -Method Get -MaximumRedirection 0 -UseBasicParsing
} catch {
    $status = $null
    if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
    Write-Host "[FAIL] GET legacy-report answered $status (a session of the agency's payroll people is needed)"
    exit 1
}
$headers = $null

if ($Json) { Write-Output $response.Content; exit 0 }
$report = $response.Content | ConvertFrom-Json
$rows = Get-Rows $report
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$csvPath = Join-Path $OutDir ("legacy-settlements-" + (Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ") + ".csv")
if (@($rows).Count -gt 0) { $rows | Export-Csv -Path $csvPath -NoTypeInformation -Encoding UTF8 -WarningAction SilentlyContinue } else { Set-Content -Path $csvPath -Value "" -Encoding UTF8 }
Get-Lines $report $rows | ForEach-Object { Write-Output $_ }
Write-Output "CSV: $csvPath"
exit 0
