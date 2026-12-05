# PLAN-63 (P-4, P-14): lists, and with -Apply vacates, the funded positions still Occupied by an employee in a terminal status
# (Terminated, Retired, Resigned, Deceased, Merged, Anonymized) - separations executed before HR.Core's separation party vacated the
# position (G-SEP-05). Each vacated position gets a Vacated version "PLAN-63: <repair of an older separation>". One agency per call:
# the caller's. A second run finds nothing.
#
# Calls POST /api/establishment/admin/vacate-separated?dryRun=true|false of HR.Core through the gateway
# (<gateway>/api/hr-core/api/establishment/admin/...), as an administrator (policy HrCore.Delete: hr-admin). The POST needs an
# antiforgery token: the script fetches it first from GET .../antiforgery, keeps the cookie that answer sets, and sends the token in
# the header the answer names.
#
# Credentials are never stored and never printed. The first that is given wins:
#   -AccessToken or HRM_REPAIR_ACCESS_TOKEN: a bearer token of the administrator;
#   -CookieHeader or HRM_REPAIR_COOKIE: the Cookie header of his signed-in gateway session. Production and the demo keep the password
#     grant closed, so this is the way there (as scripts/pay055-backfill-profile-orgunit.ps1);
#   on a local acceptance stack only: the password grant of the acceptance persona with hr-admin (its password from the untracked
#     .acceptance/credentials.json, the gateway client secret from .env).
#
# Usage:
#   pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1                 # dry run (the default): the list only
#   pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -Apply          # vacates what it lists
#   ... -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<the hr-admin's session>"   # Production and the demo
#   pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -SelfTest       # offline: the list's unrolling with 0, 1 and 2 items
#
# The report (JSON) and the list (CSV: position, code, employee, status - the undo list) are written to -OutDir.
param(
    [switch]$Apply,
    [switch]$DryRun,
    [switch]$SelfTest,
    [string]$GatewayBaseUrl = $env:GATEWAY_BASE_URL,
    [string]$KeycloakBaseUrl = $env:KEYCLOAK_BASE_URL,
    [string]$Realm = "hrmanagement",
    [string]$ClientId = "hr-gateway-client",
    [string]$ClientSecret = $env:KEYCLOAK_HR_GATEWAY_CLIENT_SECRET,
    [string]$Username = $env:SEP063_ADMIN_USERNAME,
    [string]$Password = $env:SEP063_ADMIN_PASSWORD,
    [string]$AccessToken = $env:HRM_REPAIR_ACCESS_TOKEN,
    [string]$CookieHeader = $env:HRM_REPAIR_COOKIE,
    [string]$OutDir = "",
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"

# PowerShell 7 gives a JSON array back as ONE object in a pipeline (PLAN-61): every list is unrolled item by item before it is counted.
function Get-Items($value) {
    $items = New-Object System.Collections.ArrayList
    if ($null -eq $value) { return ,$items }
    foreach ($item in $value) {
        if ($null -eq $item) { continue }
        if ($item -is [System.Array]) {
            foreach ($inner in $item) { if ($null -ne $inner) { [void]$items.Add($inner) } }
        } else {
            [void]$items.Add($item)
        }
    }
    return ,$items
}

if ($SelfTest) {
    $failures = 0
    foreach ($case in @(
            @{ Json = '{"positions":[]}'; Expected = 0 },
            @{ Json = '{"positions":[{"positionId":"11111111-1111-1111-1111-111111111111","positionCode":"P1"}]}'; Expected = 1 },
            @{ Json = '{"positions":[{"positionId":"11111111-1111-1111-1111-111111111111","positionCode":"P1"},{"positionId":"22222222-2222-2222-2222-222222222222","positionCode":"P2"}]}'; Expected = 2 })) {
        $parsed = $case.Json | ConvertFrom-Json
        $count = (Get-Items $parsed.positions).Count
        if ($count -ne $case.Expected) {
            Write-Host ("SELFTEST FAIL: expected {0} item(s), counted {1}" -f $case.Expected, $count)
            $failures++
        } else {
            Write-Host ("SELFTEST ok: {0} item(s)" -f $count)
        }
    }
    if ($failures -gt 0) { exit 1 }
    Write-Host "sep063-vacate-orphan-positions -SelfTest: PASS"
    exit 0
}

if ($Apply -and $DryRun) { throw "Pass -Apply or -DryRun, not both (a dry run is the default)." }
if (-not $RepoRoot) { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot "artifacts/sep063-repair" }
if (-not $GatewayBaseUrl) { $GatewayBaseUrl = "http://localhost:6200" }
if (-not $KeycloakBaseUrl) { $KeycloakBaseUrl = "http://localhost:6388" }

$token = $AccessToken
if (-not $token -and -not $CookieHeader) {
    if (-not $Username) { $Username = "acc-a-directory-checker" }   # the acceptance persona with hr-admin
    if (-not $ClientSecret) {
        $dotEnv = Join-Path $RepoRoot ".env"
        if (Test-Path $dotEnv) {
            $line = Get-Content $dotEnv | Where-Object { $_ -match '^\s*KEYCLOAK_HR_GATEWAY_CLIENT_SECRET=' } | Select-Object -First 1
            if ($line) { $ClientSecret = ($line -split '=', 2)[1].Trim().Trim('"').Trim("'") }
        }
    }
    if (-not $Password) {
        $credentials = Join-Path $RepoRoot ".acceptance/credentials.json"
        if (Test-Path $credentials) {
            $json = Get-Content -Raw $credentials | ConvertFrom-Json
            $entry = $json.passwords.PSObject.Properties | Where-Object { $_.Name -eq $Username } | Select-Object -First 1
            if ($entry) { $Password = [string]$entry.Value }
        }
    }
    if (-not $Password) { throw "No credentials: pass -AccessToken or -CookieHeader (Production and the demo), or a local acceptance stack's password." }

    $tokenForm = @{ grant_type = "password"; client_id = $ClientId; username = $Username; password = $Password }
    if ($ClientSecret) { $tokenForm["client_secret"] = $ClientSecret }
    $token = (Invoke-RestMethod -Method Post -Uri "$($KeycloakBaseUrl.TrimEnd('/'))/realms/$Realm/protocol/openid-connect/token" -Body $tokenForm).access_token
    $Password = $null
    $tokenForm = $null
}
$AccessToken = $null

$gateway = $GatewayBaseUrl.TrimEnd('/')
$base = "$gateway/api/hr-core/api/establishment/admin"
$headers = @{ "X-Correlation-ID" = "sep063-repair-$([guid]::NewGuid().ToString('N'))" }
if ($token) { $headers["Authorization"] = "Bearer $token" }

$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession
if ($CookieHeader) {
    # Cookies go through the session: Windows PowerShell 5.1 drops a Cookie entry in -Headers without a word.
    foreach ($part in ($CookieHeader -split ';\s*' | Where-Object { $_ })) {
        $pair = $part -split '=', 2
        $session.Cookies.Add([Uri]$gateway, (New-Object Net.Cookie($pair[0].Trim(), $pair[1], '/')))
    }
    $CookieHeader = $null
}
$issued = Invoke-WebRequest -UseBasicParsing -Method Get -Uri "$base/antiforgery" -Headers $headers -WebSession $session
$antiforgery = $issued.Content | ConvertFrom-Json
$cookie = [regex]::Match(($issued.Headers['Set-Cookie'] -join ','), '(\.AspNetCore\.Antiforgery\.[^=;,\s]+)=([^;,\s]+)')
if ($cookie.Success) {
    $session.Cookies.Add([Uri]$gateway, (New-Object Net.Cookie($cookie.Groups[1].Value, $cookie.Groups[2].Value, '/')))
}
$postHeaders = @{}
foreach ($key in $headers.Keys) { $postHeaders[$key] = $headers[$key] }
$postHeaders[[string]$antiforgery.headerName] = [string]$antiforgery.requestToken

$mode = if ($Apply) { "apply" } else { "dryrun" }
$flag = if ($Apply) { "false" } else { "true" }
$report = Invoke-RestMethod -Method Post -Uri "$base/vacate-separated?dryRun=$flag" -Headers $postHeaders -WebSession $session -ContentType "application/json" -Body "{}"
$positions = Get-Items $report.positions

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss")
$csv = Join-Path $OutDir "vacate-separated-$mode-$stamp.csv"
$jsonOut = Join-Path $OutDir "vacate-separated-$mode-$stamp.json"
$positions | Select-Object positionId, positionCode, employeeId, employeeStatus | Export-Csv -Path $csv -NoTypeInformation -Encoding UTF8
$report | ConvertTo-Json -Depth 6 | Set-Content -Path $jsonOut -Encoding UTF8

Write-Host ("sep063-vacate-orphan-positions ({0}): positions occupied by a separated employee={1}, vacated={2}" -f $mode, $positions.Count, [int]$report.vacated)
foreach ($p in $positions) {
    Write-Host ("  position {0} ({1}) employee {2} status {3}" -f $p.positionId, $p.positionCode, $p.employeeId, $p.employeeStatus)
}
if (-not $Apply -and $positions.Count -gt 0) {
    Write-Host "To vacate them: pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -Apply (with the same sign-in)."
}
Write-Host "CSV (the list): $csv"
Write-Host "JSON: $jsonOut"
