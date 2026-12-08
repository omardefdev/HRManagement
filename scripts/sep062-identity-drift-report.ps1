# PLAN-62 (P-15): prints the identity drift of an agency, read-only: GET api/auth-directory/admin/identity-drift (policy
# AuthDirectory.LeaverReconcile: hr-admin or auth-directory). The logins with no Keycloak user by state, the local leavers enabled in
# Keycloak, the failed provisionings, and the reconciliation's list (the users screen's leavers needing attention).
#
# The demo and Production keep the password grant closed, so the script signs in with what a person already holds: a signed-in
# session's cookie (the Cookie header's value) or a bearer token, each taken from an environment variable by its NAME (never a
# command-line argument), and never printed:
#   $env:HRM_SESSION_COOKIE = '<the Cookie header of a signed-in gateway session>'
#   pwsh -NoProfile -File scripts/sep062-identity-drift-report.ps1 -BaseUrl https://hr.example.org
#   pwsh -NoProfile -File scripts/sep062-identity-drift-report.ps1 -BaseUrl http://localhost:6200 -TokenVariable HRM_BEARER_TOKEN
# -Json prints the answer as it came; -SelfTest checks the list handling with 0, 1 and 2 items (PowerShell 7 unrolls a JSON array of
# one item into an object: every list is wrapped with @() before it is counted).
# ASCII only (the Arabic labels are written as escapes), Windows PowerShell 5.1-compatible syntax.
param(
    [string]$BaseUrl = "http://localhost:6200",
    [string]$CookieVariable = "HRM_SESSION_COOKIE",
    [string]$TokenVariable = "",
    [switch]$Json,
    [switch]$SelfTest
)

$ErrorActionPreference = "Stop"

function ConvertFrom-Escapes([string]$text) { return [regex]::Unescape($text) }

$labelNeedsAttention = ConvertFrom-Escapes "\u062d\u0633\u0627\u0628\u0627\u062a \u0645\u0646\u0641\u0635\u0644\u064a\u0646 \u062a\u062d\u062a\u0627\u062c \u0645\u0639\u0627\u0644\u062c\u0629"
$labelFailed = ConvertFrom-Escapes "\u0641\u0634\u0644 \u0627\u0644\u062a\u0632\u0648\u064a\u062f"

function Get-Lines($report) {
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("Identity drift at $($report.generatedAt) (sync enabled: $($report.syncEnabled), required: $($report.syncRequired))")
    $w = $report.withoutKeycloakUser
    $lines.Add("Logins with no Keycloak user: $($w.total) (active $($w.active), inactive $($w.inactive); with an employee $($w.withEmployee), without $($w.withoutEmployee))")
    $enabled = @($report.leaversEnabledInKeycloak | Where-Object { $null -ne $_ })
    $lines.Add("Local leavers enabled in Keycloak: $($enabled.Count)")
    foreach ($item in $enabled) { $lines.Add("  - $($item.username) ($($item.detail))") }
    $failed = @($report.failedProvisionings | Where-Object { $null -ne $_ })
    $lines.Add("$labelFailed (failed provisionings): $($failed.Count)")
    foreach ($item in $failed) { $lines.Add("  - $($item.username): $($item.detail)") }
    $attention = @($report.needsAttention | Where-Object { $null -ne $_ })
    $lines.Add("$labelNeedsAttention (leavers needing attention): $($attention.Count)")
    foreach ($item in $attention) { $lines.Add("  - $($item.username): $($item.reason)") }
    # PLAN-68 (P-5): the realm's users without tenant_id; service accounts and platform admins have none by design.
    $realm = $report.realmUsersWithoutTenant
    if ($null -ne $realm) {
        $admins = @($realm.platformAdmins | Where-Object { $null -ne $_ })
        $others = @($realm.others | Where-Object { $null -ne $_ })
        $lines.Add("Realm users without tenant_id (read: $($realm.read), examined $($realm.examined)): service accounts $($realm.serviceAccounts), platform admins $($admins.Count), others $($realm.othersCount)")
        foreach ($name in $admins) { $lines.Add("  * platform admin: $name") }
        foreach ($name in $others) { $lines.Add("  ! without tenant_id: $name") }
        if ($realm.detail) { $lines.Add("  ($($realm.detail))") }
    }
    return $lines
}

if ($SelfTest) {
    $failures = @()
    $sample = '{"generatedAt":"2026-12-04T00:00:00Z","syncEnabled":true,"syncRequired":true,' +
              '"withoutKeycloakUser":{"total":2,"active":1,"inactive":1,"withEmployee":2,"withoutEmployee":0},' +
              '"leaversEnabledInKeycloak":LEAVERS,"failedProvisionings":FAILED,"needsAttention":ATTENTION}'
    $item = '{"authUserId":"00000000-0000-0000-0000-00000000000X","username":"userX","employeeId":null,"detail":"d","reason":"r","keycloakUserId":null}'
    foreach ($n in 0, 1, 2) {
        $list = "[" + ((@(1..2) | Select-Object -First $n | ForEach-Object { $item -creplace 'X', "$_" }) -join ",") + "]"
        $report = ((($sample -creplace 'LEAVERS', $list) -creplace 'FAILED', $list) -creplace 'ATTENTION', $list) | ConvertFrom-Json
        $lines = Get-Lines $report
        $text = $lines -join "`n"
        foreach ($label in @("Local leavers enabled in Keycloak: $n", "(failed provisionings): $n", "(leavers needing attention): $n")) {
            if (-not $text.Contains($label)) { $failures += "with $n items: '$label' missing" }
        }
        $listed = @($lines | Where-Object { $_ -like "  - user*" }).Count
        if ($listed -ne (3 * $n)) { $failures += "with $n items: $listed listed lines, not $(3 * $n)" }
    }
    $realmSample = '{"generatedAt":"x","syncEnabled":true,"syncRequired":true,"withoutKeycloakUser":{"total":0,"active":0,"inactive":0,"withEmployee":0,"withoutEmployee":0},' +
                   '"leaversEnabledInKeycloak":[],"failedProvisionings":[],"needsAttention":[],' +
                   '"realmUsersWithoutTenant":{"read":true,"examined":5,"serviceAccounts":2,"platformAdmins":["pa"],"othersCount":1,"others":["hand-made"],"detail":null}}'
    $realmText = (Get-Lines ($realmSample | ConvertFrom-Json)) -join "`n"
    foreach ($label in @("service accounts 2, platform admins 1, others 1", "  * platform admin: pa", "  ! without tenant_id: hand-made")) {
        if (-not $realmText.Contains($label)) { $failures += "realm section: '$label' missing" }
    }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Host "[FAIL] $_" }
        exit 1
    }
    Write-Host "[PASS] sep062-identity-drift-report self-test: lists of 0, 1 and 2 items counted and printed"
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

$uri = $BaseUrl.TrimEnd('/') + "/ui/auth-directory/api/auth-directory/admin/identity-drift"
try {
    $response = Invoke-WebRequest -Uri $uri -Headers $headers -Method Get -MaximumRedirection 0 -UseBasicParsing
} catch {
    $status = $null
    if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
    Write-Host "[FAIL] GET identity-drift answered $status (a session of hr-admin or auth-directory is needed)"
    exit 1
}
$headers = $null

if ($Json) { Write-Output $response.Content; exit 0 }
$report = $response.Content | ConvertFrom-Json
Get-Lines $report | ForEach-Object { Write-Output $_ }
exit 0
