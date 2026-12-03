# PLAN-61 (P-8, G-ER-02): lists the pay profiles a dismissal closed before PLAN-61, and with -Apply restores the profiles named in
# -ProfileIds, one by one, with -Reason. Before PLAN-61 an approved dismissal closed the employee's pay profile at once (its marker
# adjustment "... Dismissal ... DisciplinaryAction-<id>"); the separation that followed found no active profile and settled nothing. A
# disciplinary action no longer touches a profile; what it closed before is a report, and a payroll approver restores a profile case by
# case, with a reason. Nothing is ever restored automatically, and nothing without -Apply.
#
# Calls GET /api/payroll/disciplinary-deactivations and POST /api/payroll/disciplinary-deactivations/{profileId}/restore through the
# gateway, as a payroll approver (policy Payroll.Approve). The POST needs an antiforgery token: the script fetches it first from
# GET /api/payroll/disciplinary-deactivations/antiforgery, keeps the cookie that answer sets, and sends the token in the header the
# answer names. A restore is refused (400) once the employee's separation reached Payroll (an end-of-service settlement, or the
# separation's marker) or for a profile the report does not list, and 409 while a calculation of the agency is pending or running.
#
# Credentials are never stored and never printed. Three ways, the first that is given wins:
#   -AccessToken or HRM_REPAIR_ACCESS_TOKEN: a bearer token of the payroll approver;
#   -CookieHeader or HRM_REPAIR_COOKIE: the Cookie header of his signed-in gateway session. Production and the demo keep the password
#     grant closed, so this is the way there;
#   -Username/-Password, or SEP061_APPROVER_USERNAME / SEP061_APPROVER_PASSWORD: a password grant, where the realm allows one. On a
#     local acceptance stack only, the password may come from the untracked .acceptance/credentials.json and the gateway client secret
#     from .env.
#
# Usage:
#   pwsh -NoProfile -File scripts/sep061-disciplinary-profiles.ps1                       # the list only
#   pwsh -NoProfile -Command "& ./scripts/sep061-disciplinary-profiles.ps1 -Apply -ProfileIds @('<id>') -Reason '<20 characters or more>'"
#   ... -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<the approver's session>"     # Production and the demo
#
# The list (JSON and CSV) and, with -Apply, each restore's answer are written to -OutDir.
param(
    [switch]$Apply,
    [string[]]$ProfileIds = @(),
    [string]$Reason = "",
    [string]$GatewayBaseUrl = $env:GATEWAY_BASE_URL,
    [string]$KeycloakBaseUrl = $env:KEYCLOAK_BASE_URL,
    [string]$Realm = "hrmanagement",
    [string]$ClientId = "hr-gateway-client",
    [string]$ClientSecret = $env:KEYCLOAK_HR_GATEWAY_CLIENT_SECRET,
    [string]$Username = $env:SEP061_APPROVER_USERNAME,
    [string]$Password = $env:SEP061_APPROVER_PASSWORD,
    [string]$AccessToken = $env:HRM_REPAIR_ACCESS_TOKEN,
    [string]$CookieHeader = $env:HRM_REPAIR_COOKIE,
    [string]$OutDir = "",
    [string]$RepoRoot = ""
)

$ErrorActionPreference = "Stop"
if (-not $RepoRoot) { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path }
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot "artifacts/sep061-disciplinary-profiles" }
if (-not $GatewayBaseUrl) { $GatewayBaseUrl = "http://localhost:6200" }
if (-not $KeycloakBaseUrl) { $KeycloakBaseUrl = "http://localhost:6388" }

# A restore is named, profile by profile, with its reason: never "every profile", never without a reason.
$ids = @($ProfileIds | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Apply) {
    if ($ids.Count -eq 0) { throw "-Apply needs -ProfileIds: the profiles to restore, named one by one from the list." }
    if (-not $Reason -or $Reason.Trim().Length -lt 20) { throw "-Apply needs -Reason of 20 characters or more." }
    foreach ($id in $ids) {
        $parsed = [guid]::Empty
        if (-not [guid]::TryParse($id, [ref]$parsed)) { throw "Not a profile id: '$id'." }
    }
}

$token = $AccessToken
if (-not $token -and -not $CookieHeader) {
    if (-not $Username) { $Username = "e2e-payroll-approver" }   # the acceptance persona payroll-approver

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
    if (-not $Password) { throw "No password for '$Username': pass -Password, set SEP061_APPROVER_PASSWORD, or use -CookieHeader." }

    $tokenForm = @{ grant_type = "password"; client_id = $ClientId; username = $Username; password = $Password }
    if ($ClientSecret) { $tokenForm["client_secret"] = $ClientSecret }
    $token = (Invoke-RestMethod -Method Post -Uri "$($KeycloakBaseUrl.TrimEnd('/'))/realms/$Realm/protocol/openid-connect/token" -Body $tokenForm).access_token
    $Password = $null
    $tokenForm = $null
}
$AccessToken = $null

$gateway = $GatewayBaseUrl.TrimEnd('/')
$base = "$gateway/api/payroll/disciplinary-deactivations"
$headers = @{ "X-Correlation-ID" = "sep061-profiles-$([guid]::NewGuid().ToString('N'))" }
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

# PowerShell 7 returns a JSON array as one object: piping it unrolls the items (none for an empty list), as 5.1 does.
$response = Invoke-RestMethod -Method Get -Uri $base -Headers $headers -WebSession $session
$listed = @($response | ForEach-Object { $_ })

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss")
$csv = Join-Path $OutDir "deactivations-$stamp.csv"
$jsonOut = Join-Path $OutDir "deactivations-$stamp.json"
$listed | Select-Object profileId, employeeId, actionId, markedAt, effectiveTo | Export-Csv -Path $csv -NoTypeInformation -Encoding UTF8
ConvertTo-Json -InputObject $listed -Depth 4 | Set-Content -Path $jsonOut -Encoding UTF8

Write-Host ("sep061-disciplinary-profiles: {0} pay profile(s) closed by a dismissal before PLAN-61" -f $listed.Count)
foreach ($item in $listed) {
    Write-Host ("  profile {0} employee {1} action {2} closed {3}" -f $item.profileId, $item.employeeId, $item.actionId, $item.effectiveTo)
}
Write-Host "CSV: $csv"
Write-Host "JSON: $jsonOut"
if (-not $Apply) { exit 0 }

# The restore's antiforgery token. The service scopes its cookie to its UI path and this call goes through /api/payroll, so the cookie
# is put into the session for the gateway itself. The token is sent as a header only: it never reaches the report.
$issued = Invoke-WebRequest -UseBasicParsing -Method Get -Uri "$base/antiforgery" -Headers $headers -WebSession $session
$antiforgery = $issued.Content | ConvertFrom-Json
$cookie = [regex]::Match(($issued.Headers['Set-Cookie'] -join ','), '(\.AspNetCore\.Antiforgery\.[^=;,\s]+)=([^;,\s]+)')
if ($cookie.Success) {
    $session.Cookies.Add([Uri]$gateway, (New-Object Net.Cookie($cookie.Groups[1].Value, $cookie.Groups[2].Value, '/')))
}
$postHeaders = @{}
foreach ($key in $headers.Keys) { $postHeaders[$key] = $headers[$key] }
$postHeaders[[string]$antiforgery.headerName] = [string]$antiforgery.requestToken

$failed = 0
$answers = @()
$body = @{ reason = $Reason.Trim() } | ConvertTo-Json
foreach ($id in $ids) {
    try {
        $answer = Invoke-RestMethod -Method Post -Uri "$base/$id/restore" -Headers $postHeaders -WebSession $session -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes($body))
        Write-Host ("  restore {0}: {1}" -f $id, $answer.outcome)
        $answers += [pscustomobject]@{ profileId = $id; outcome = [string]$answer.outcome; auditEntryId = [string]$answer.auditEntryId }
    }
    catch {
        $failed++
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 0 }
        Write-Host ("  restore {0}: refused (HTTP {1})" -f $id, $status)
        $answers += [pscustomobject]@{ profileId = $id; outcome = "Refused"; status = $status }
    }
}
$applyOut = Join-Path $OutDir "restore-$stamp.json"
ConvertTo-Json -InputObject $answers -Depth 3 | Set-Content -Path $applyOut -Encoding UTF8
Write-Host "Restores: $applyOut"
if ($failed -gt 0) { exit 2 }
