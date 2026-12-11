#Requires -Version 5.1
# PLAN-70 (P-9, AC-34): the live backup-and-restore drill of the prodlike-restore stage, between the two halves of
# AcOps70BackupRestoreTests (scripts/ci/acceptance-job.ps1 runs: the "Before" tests, this script, then the "After" tests,
# Ac34BackupRestoreLiveTests and AC-01 on the restored system). No test class deletes volumes: this script does.
#   1. backup   hrm-backup runs once (the real image and script, docker-compose.acceptance-restore.yml) into a repository on
#               the runner's disk, with a second repository as the off-site copy; its catalog line must say ok + offsite ok.
#   2. loss     the whole project down with every volume deleted (down -v) and its .env.acceptance removed; the proof that no
#               volume of the project is left.
#   3. restore  scripts/ops070-restore.sh from the OFF-SITE copy into the same project name (chain acceptance-prodlike).
#   4. ready    the gateway and the fourteen services answer /health/ready.
#   5. sign-in  a persona's sign-in through Keycloak and the gateway, polled from the restore's start: measured_restore_seconds.
#   6. catalog  the catalog fingerprint (scripts/ops070-catalog-fingerprint.sh, read as hrm_backup: roles and their
#               attributes, memberships, every database's owner and ACL, every relation's owner, ACL, row security and FORCE,
#               every policy, schema and function) equals the one read before the backup, line for line.
#   7. counts   scripts/acceptance-verify.ps1 (-OperationalRun) read just before the backup (once every outbox drained: nothing in
#               flight) and again on the restored system: every DATA-* count equal (DATA-AUTH, DATA-DIRECTORY, DATA-SEPARATION and
#               the others, the Before half's own rows included) and the same checks failing, none more.
#   8. result   drill-result.json: each step's seconds, measured_restore_seconds, the snapshot's id and age, the databases and
#               volumes restored, the restore's own result (restore-result.json), the catalog line, every check.
# The repository's key is made here at run time (HRM_DRILL_RESTIC_PASSWORD), reaches docker through the environment only, and
# is never printed or written. ASCII only; PowerShell 5.1 syntax (run by pwsh 7 on the runners).
param(
    [string]$RepoRoot = "",
    # Where the repositories and the restore's work folder live: outside the project (the loss must not reach them), owned by
    # root once docker made them; default under the runner's temp folder.
    [string]$DrillDir = "",
    [Parameter(Mandatory)][string]$ResultPath,
    [Parameter(Mandatory)][string]$RunId,
    [string]$SourceSha = "",
    [string]$Persona = "central-a",
    [int]$ReadySeconds = 1200
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
Set-Location $RepoRoot
. (Join-Path (Join-Path $RepoRoot "scripts") "acceptance-evidence-lib.ps1")
. (Join-Path (Join-Path $RepoRoot "scripts") "acceptance-local-env.ps1")
. (Join-Path $PSScriptRoot "acceptance-stage-lib.ps1")

if ([string]::IsNullOrWhiteSpace($DrillDir)) {
    $base = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } elseif ($env:TMPDIR) { $env:TMPDIR } else { "/tmp" }
    $DrillDir = Join-Path $base ("hrm-restore-drill-" + $RunId)
}
if ($DrillDir.StartsWith($RepoRoot, [System.StringComparison]::Ordinal)) { throw "The drill folder must be outside the repository (BuildKit cannot read root-owned folders in its context)." }
New-Item -ItemType Directory -Force -Path $DrillDir | Out-Null
$project = "hrm-acceptance"
$files = @("docker-compose.yml", "docker-compose.services.yml", "docker-compose.dev-profiles.yml", "docker-compose.full-stack-gateway.yml",
    "docker-compose.acceptance.yml", "docker-compose.acceptance-prodlike.yml")
$envFile = Join-Path $RepoRoot ".env.acceptance"
$steps = New-Object System.Collections.Generic.List[object]
$checks = [ordered]@{}
$started = (Get-Date).ToUniversalTime()

function Add-Step {
    param([string]$Name, [datetime]$From, [string]$Status, [string]$Detail)
    [void]$steps.Add([ordered]@{ name = $Name; status = $Status; seconds = [int][math]::Round(((Get-Date).ToUniversalTime() - $From).TotalSeconds); detail = $Detail })
    Write-Host "== drill step $Name : $Status ($Detail)"
}

function Invoke-Compose {
    param([string[]]$Arguments, [string[]]$Extra = @())
    $all = @("compose", "-p", $project, "--env-file", $envFile) + @(@($files) + @($Extra) | ForEach-Object { "-f", $_ }) + @("--profile", "full-stack") + $Arguments
    # Native stderr (compose's progress) is output here, not an error (Windows PowerShell 5.1 would stop on its first line).
    $ErrorActionPreference = "Continue"
    $output = & docker @all 2>&1 | Out-String
    return @{ Code = $LASTEXITCODE; Output = $output }
}

function Read-CatalogFingerprint {
    # Every database of the project's cluster, read as hrm_backup through the container's local socket (the ops tool, read-only).
    param([string]$Label)
    $ErrorActionPreference = "Continue"
    $pg = @(docker ps -q --filter "label=com.docker.compose.project=$project" --filter "label=com.docker.compose.service=postgresql" | Where-Object { $_ })
    if ($pg.Count -ne 1) { throw "catalog fingerprint ($Label): $($pg.Count) running postgresql container(s) in $project" }
    $file = Join-Path $DrillDir "catalog-$Label.txt"
    $out = & bash (Join-Path $RepoRoot "scripts/ops070-catalog-fingerprint.sh") --container $pg[0] --out $file 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "catalog fingerprint ($Label) failed (exit $LASTEXITCODE): $($out.Trim())" }
    $lines = @(Get-Content -LiteralPath $file | Where-Object { $_ })
    if ($lines.Count -eq 0) { throw "catalog fingerprint ($Label): no line read" }
    return ,$lines
}

function Wait-OutboxesDrained {
    # Every OutboxMessage/OutboxState table of the cluster empty (read as hrm_backup), up to five minutes: nothing in flight.
    param([string]$Label)
    $ErrorActionPreference = "Continue"
    $pg = @(docker ps -q --filter "label=com.docker.compose.project=$project" --filter "label=com.docker.compose.service=postgresql" | Where-Object { $_ })[0]
    $dbs = @(& docker exec $pg psql -X -At -U hrm_backup -d postgres -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY 1" | Where-Object { $_ })
    $deadline = (Get-Date).AddMinutes(5)
    do {
        $pending = 0
        foreach ($db in $dbs) {
            $exists = [string](& docker exec $pg psql -X -At -U hrm_backup -d $db -c "SELECT to_regclass('public.""OutboxMessage""') IS NOT NULL")
            if ($exists.Trim() -ne "t") { continue }
            $pending += [int]([string](& docker exec $pg psql -X -At -U hrm_backup -d $db -c 'SELECT count(*) FROM public."OutboxMessage"')).Trim()
        }
        if ($pending -gt 0) { Start-Sleep -Seconds 5 }
    } while ($pending -gt 0 -and (Get-Date) -lt $deadline)
    if ($pending -gt 0) { throw "outbox messages still waiting $Label after five minutes: $pending" }
}

function Invoke-Verification {
    # scripts/acceptance-verify.ps1 -OperationalRun on the project: its DATA-* counts and the ids of its failed checks.
    param([string]$Label)
    $dir = Join-Path $DrillDir "verify-$Label"
    $ErrorActionPreference = "Continue"
    $out = & pwsh -NoProfile -File (Join-Path $RepoRoot "scripts/acceptance-verify.ps1") -ComposeProjectName $project -OperationalRun -OutputDirectory $dir 2>&1 | Out-String
    Set-Content -LiteralPath (Join-Path $DrillDir "verify-$Label.log") -Value $out -Encoding UTF8
    $file = Join-Path $dir "acceptance-v2-verification.json"
    if (-not (Test-Path -LiteralPath $file)) { throw "scripts/acceptance-verify.ps1 ($Label) wrote no result: $(($out -split "`n" | Select-Object -Last 3) -join ' ; ')" }
    $report = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $counts = [ordered]@{}
    foreach ($check in @($report.checks)) { if ([string]$check.id -like "DATA-*") { $counts[[string]$check.id] = [string]$check.actual } }
    return [pscustomobject]@{ Counts = $counts; Failed = @(@($report.checks) | Where-Object { -not $_.passed } | ForEach-Object { [string]$_.id }) }
}

function Get-Sha256Hex([string[]]$Lines) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $hash = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes(($Lines -join "`n")))
    return -join ($hash | ForEach-Object { $_.ToString("x2") })
}

function Write-Result {
    param([bool]$Ok, [hashtable]$Extra)
    $result = [ordered]@{
        schema = "ops070-drill-1"
        writer = "scripts/ci/acceptance-restore-drill.ps1"
        runId = $RunId
        sourceSha = $SourceSha
        ok = $Ok
        startedUtc = $started.ToString("yyyy-MM-ddTHH:mm:ssZ")
        finishedUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
        steps = $steps.ToArray()
        checks = $checks
    }
    foreach ($key in $Extra.Keys) { $result[$key] = $Extra[$key] }
    Write-AcceptanceJsonFile -Path $ResultPath -Value $result
}

# The repository's key for this drill: the job's (ACCEPTANCE_RESTORE_DRILL_KEY, so the After half can restore the same copy),
# else random; in the environment of the docker calls only.
if ($env:ACCEPTANCE_RESTORE_DRILL_KEY) { $env:HRM_DRILL_RESTIC_PASSWORD = $env:ACCEPTANCE_RESTORE_DRILL_KEY }
else {
    $bytes = New-Object byte[] 32
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $env:HRM_DRILL_RESTIC_PASSWORD = [Convert]::ToBase64String($bytes)
}
$env:HRM_DRILL_DIR = $DrillDir
$env:HRM_DRILL_RELEASE_TAG = if ($SourceSha) { $SourceSha.Substring(0, [Math]::Min(12, $SourceSha.Length)) } else { "local" }
$extra = @{}
try {
    # ------------------------------------------------------------------------------------------------------------- 1 backup
    $t = (Get-Date).ToUniversalTime()
    # The counts just before the backup: first every outbox drained (the Before half's messages delivered), then the verification.
    Wait-OutboxesDrained -Label "before the backup"
    $verificationBefore = Invoke-Verification -Label "before"
    $fingerprintBefore = Read-CatalogFingerprint -Label "before"
    $backup = Invoke-Compose -Arguments @("run", "--rm", "--no-deps", "--entrypoint", "/opt/hrm-backup/ops070-backup.sh", "hrm-backup") -Extra @("docker-compose.acceptance-restore.yml")
    Set-Content -LiteralPath (Join-Path $DrillDir "backup.log") -Value $backup.Output -Encoding ASCII
    if ($backup.Code -ne 0) { throw "the backup failed (exit $($backup.Code)): $(($backup.Output -split "`n" | Select-String 'FAILED' | Select-Object -Last 1))" }
    $catalogText = & docker run --rm --network none -v "${DrillDir}/backup:/b:ro" --entrypoint sh hr-backup:local -c "tail -1 /b/backup-catalog.jsonl"
    $catalog = $catalogText | ConvertFrom-Json
    if ([string]$catalog.status -ne "ok" -or [string]$catalog.offsite -ne "ok") { throw "the catalog's line says status=$($catalog.status) offsite=$($catalog.offsite)" }
    $checks.backupCatalogLine = $catalog
    Add-Step -Name "backup" -From $t -Status "ok" -Detail "snapshot $($catalog.snapshotId.Substring(0,8)), $($catalog.databases) databases, $($catalog.volumes) volumes, off-site copy $($catalog.offsiteSnapshotId.Substring(0,8))"

    # --------------------------------------------------------------------------------------------------------------- 2 loss
    $t = (Get-Date).ToUniversalTime()
    $down = Invoke-Compose -Arguments @("down", "--volumes", "--remove-orphans")
    if ($down.Code -ne 0) { throw "down -v failed: $($down.Output)" }
    $left = @(docker volume ls -q --filter "label=com.docker.compose.project=$project" | Where-Object { $_ })
    $containersLeft = @(docker ps -aq --filter "label=com.docker.compose.project=$project" | Where-Object { $_ })
    if ($left.Count -gt 0 -or $containersLeft.Count -gt 0) { throw "the loss left $($left.Count) volume(s) and $($containersLeft.Count) container(s) of $project" }
    Remove-Item -LiteralPath $envFile -Force
    $checks.loss = [ordered]@{ volumesLeft = 0; containersLeft = 0; envFileRemoved = -not (Test-Path -LiteralPath $envFile) }
    Add-Step -Name "loss" -From $t -Status "ok" -Detail "project down with every volume deleted (0 volumes, 0 containers left), .env.acceptance removed"

    # ------------------------------------------------------------------------------------------------------------ 3 restore
    $restoreStart = (Get-Date).ToUniversalTime()
    $env:RESTIC_PASSWORD = $env:HRM_DRILL_RESTIC_PASSWORD
    $restoreResult = Join-Path $DrillDir "restore-result.json"
    $restoreLog = Join-Path $DrillDir "restore.log"
    $workDir = Join-Path $DrillDir "restore-work"
    $ErrorActionPreference = "Continue"
    $restore = & bash scripts/ops070-restore.sh --chain acceptance-prodlike --repository "${DrillDir}/offsite/repository" --project $project `
        --target-env $envFile --work-dir $workDir --result $restoreResult --release-tag $env:HRM_DRILL_RELEASE_TAG 2>&1 | Out-String
    $restoreCode = $LASTEXITCODE
    $ErrorActionPreference = "Stop"
    Remove-Item -Path Env:RESTIC_PASSWORD -ErrorAction SilentlyContinue
    Set-Content -LiteralPath $restoreLog -Value $restore -Encoding UTF8
    if (Test-Path -LiteralPath $restoreResult) { $extra.restoreResult = Get-Content -LiteralPath $restoreResult -Raw | ConvertFrom-Json }
    if ($restoreCode -ne 0) { throw "ops070-restore.sh failed (exit $restoreCode): $(($restore -split "`n" | Select-String 'ERROR' | Select-Object -Last 1))" }
    Add-Step -Name "restore" -From $restoreStart -Status "ok" -Detail "ops070-restore.sh from the off-site copy into $project"

    # -------------------------------------------------------------------------------------------------------------- 4 ready
    $t = (Get-Date).ToUniversalTime()
    $apps = @(6200, 6210, 6220, 6230, 6240, 6250, 6260, 6270, 6280, 6290, 6300, 6310, 6320, 6330, 6340)
    $deadline = (Get-Date).AddSeconds($ReadySeconds)
    $notReady = @($apps)
    while ($notReady.Count -gt 0 -and (Get-Date) -lt $deadline) {
        $notReady = @($notReady | Where-Object {
                try { [int](Invoke-WebRequest -Uri "http://localhost:$_/health/ready" -UseBasicParsing -TimeoutSec 5).StatusCode -ne 200 } catch { $true }
            })
        if ($notReady.Count -gt 0) { Start-Sleep -Seconds 5 }
    }
    if ($notReady.Count -gt 0) { throw "not ready after the restore: ports $($notReady -join ', ')" }
    Add-Step -Name "ready" -From $t -Status "ok" -Detail "the gateway and 14 services answer /health/ready"

    # ------------------------------------------------------------------------------------------------------------ 5 sign-in
    $t = (Get-Date).ToUniversalTime()
    Import-AcceptanceLocalEnvironment -RepoRoot $RepoRoot
    $personas = (Get-Content -LiteralPath (Join-Path $RepoRoot "testdata/acceptance/personas.json") -Raw | ConvertFrom-Json).personas
    $who = @($personas | Where-Object { $_.id -eq $Persona })[0]
    $password = [Environment]::GetEnvironmentVariable([string]$who.passwordEnv)
    if (-not $password) {
        $credentials = Get-Content -LiteralPath (Join-Path $RepoRoot ".acceptance/credentials.json") -Raw | ConvertFrom-Json
        $password = [string]$credentials.passwords.($who.username)
    }
    $clientSecret = Get-HrmDotEnvValue -RepoRoot $RepoRoot -Name "KEYCLOAK_HR_GATEWAY_CLIENT_SECRET"
    if (-not $clientSecret) { $clientSecret = $env:KEYCLOAK_HR_GATEWAY_CLIENT_SECRET }
    $signedIn = $null
    $signDeadline = (Get-Date).AddSeconds(300)
    while ($null -eq $signedIn -and (Get-Date) -lt $signDeadline) {
        try {
            $token = Invoke-RestMethod -Method Post -Uri "http://localhost:6388/realms/hrmanagement/protocol/openid-connect/token" -TimeoutSec 15 -Body @{
                grant_type = "password"; client_id = "hr-gateway-client"; client_secret = $clientSecret; username = [string]$who.username; password = $password
            }
            # HR.Core's employee lookup through the gateway; a redirect to a sign-in page is not a sign-in.
            $me = Invoke-WebRequest -Uri "http://localhost:6200/api/hr-core/api/lookup/employees?page=1&pageSize=1" -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 15 -Headers @{ Authorization = "Bearer $($token.access_token)" }
            if ([int]$me.StatusCode -eq 200) { $signedIn = (Get-Date).ToUniversalTime() }
        }
        catch { Start-Sleep -Seconds 3 }
    }
    if ($null -eq $signedIn) { throw "no sign-in of $Persona succeeded within 300 s after the restore" }
    $measured = [int][math]::Round(($signedIn - $restoreStart).TotalSeconds)
    Add-Step -Name "sign-in" -From $t -Status "ok" -Detail "$Persona signed in and read HR.Core through the gateway"
    $checks.signIn = [ordered]@{ persona = $Persona; firstSuccessUtc = $signedIn.ToString("yyyy-MM-ddTHH:mm:ssZ") }

    # ------------------------------------------------------------------------------------------------------------ 6 catalog
    $t = (Get-Date).ToUniversalTime()
    $fingerprintAfter = Read-CatalogFingerprint -Label "after"
    $differences = @(Compare-Object -ReferenceObject $fingerprintBefore -DifferenceObject $fingerprintAfter -CaseSensitive |
            ForEach-Object { "$(if ($_.SideIndicator -eq '<=') { 'before-only' } else { 'after-only' }) $($_.InputObject)" })
    $checks.catalogFingerprint = [ordered]@{
        linesBefore = $fingerprintBefore.Count; linesAfter = $fingerprintAfter.Count
        roles = @($fingerprintAfter | Where-Object { $_.StartsWith("role|") }).Count
        policies = @($fingerprintAfter | Where-Object { $_.StartsWith("policy|") }).Count
        forcedRelations = @($fingerprintAfter | Where-Object { $_.StartsWith("relation|") -and $_.Contains("|force=true|") }).Count
        sha256Before = Get-Sha256Hex $fingerprintBefore; sha256After = Get-Sha256Hex $fingerprintAfter
        equal = ($differences.Count -eq 0); differences = @($differences | Select-Object -First 40)
    }
    if ($differences.Count -gt 0) { throw "the catalog after the restore differs from the one before the backup in $($differences.Count) line(s): $(($differences | Select-Object -First 3) -join ' ; ')" }
    Add-Step -Name "catalog" -From $t -Status "ok" -Detail "$($fingerprintAfter.Count) catalog lines (roles, memberships, owners, ACLs, row security, FORCE, policies, functions) equal to the ones before the backup"

    # ------------------------------------------------------------------------------------------------------------- 7 counts
    $t = (Get-Date).ToUniversalTime()
    Wait-OutboxesDrained -Label "after the restore"
    $verificationAfter = Invoke-Verification -Label "after"
    $countDifferences = @($verificationBefore.Counts.Keys | Where-Object { $verificationAfter.Counts[$_] -ne $verificationBefore.Counts[$_] } |
            ForEach-Object { "$($_): $($verificationBefore.Counts[$_]) -> $($verificationAfter.Counts[$_])" })
    $newFailures = @($verificationAfter.Failed | Where-Object { $verificationBefore.Failed -notcontains $_ })
    $checks.seededCounts = [ordered]@{
        compared = $verificationBefore.Counts.Count; equal = ($countDifferences.Count -eq 0 -and $verificationBefore.Counts.Count -gt 0); differences = $countDifferences
        auth = $verificationAfter.Counts["DATA-AUTH"]; directory = $verificationAfter.Counts["DATA-DIRECTORY"]; separation = $verificationAfter.Counts["DATA-SEPARATION"]
        failedBefore = $verificationBefore.Failed; failedAfter = $verificationAfter.Failed; newFailures = $newFailures
    }
    if ($verificationBefore.Counts.Count -eq 0) { throw "the verification before the backup holds no DATA-* count" }
    if ($countDifferences.Count -gt 0) { throw "the seeded counts differ after the restore: $($countDifferences -join '; ')" }
    if ($newFailures.Count -gt 0) { throw "checks of scripts/acceptance-verify.ps1 that passed before the backup fail on the restored system: $($newFailures -join ', ')" }
    Add-Step -Name "counts" -From $t -Status "ok" -Detail "$($verificationBefore.Counts.Count) DATA-* counts (DATA-AUTH $($verificationAfter.Counts['DATA-AUTH']), DATA-DIRECTORY $($verificationAfter.Counts['DATA-DIRECTORY']), DATA-SEPARATION $($verificationAfter.Counts['DATA-SEPARATION'])) equal to the ones just before the backup, no new failed check"

    # pwsh 7's ConvertFrom-Json already made a DateTime of the ISO time; Windows PowerShell 5.1 leaves the string ("...Z").
    $snapshotValue = $extra.restoreResult.snapshotTimeUtc
    $snapshotTime = if ($snapshotValue -is [datetime]) { $snapshotValue.ToUniversalTime() } else {
        [datetime]::Parse([string]$snapshotValue, [System.Globalization.CultureInfo]::InvariantCulture,
            [System.Globalization.DateTimeStyles]::AdjustToUniversal -bor [System.Globalization.DateTimeStyles]::AssumeUniversal) }
    $extra.measured_restore_seconds = $measured
    $extra.restoreStartedUtc = $restoreStart.ToString("yyyy-MM-ddTHH:mm:ssZ")
    $extra.snapshotId = [string]$extra.restoreResult.snapshotId
    $extra.snapshotAgeSeconds = [int][math]::Round(($restoreStart - $snapshotTime).TotalSeconds)
    $extra.databasesRestored = [int]$extra.restoreResult.databasesRestored
    $extra.volumesRestored = [int]$extra.restoreResult.volumesRestored
    Write-Result -Ok $true -Extra $extra
    Write-Host "== drill: ok, measured_restore_seconds=$measured, result $ResultPath"
    exit 0
}
catch {
    Add-Step -Name "failed" -From $started -Status "failed" -Detail $_.Exception.Message
    Write-Result -Ok $false -Extra $extra
    Write-Host "::error::the restore drill failed: $($_.Exception.Message)"
    exit 1
}
finally {
    Remove-Item -Path Env:HRM_DRILL_RESTIC_PASSWORD -ErrorAction SilentlyContinue
    Remove-Item -Path Env:RESTIC_PASSWORD -ErrorAction SilentlyContinue
}
