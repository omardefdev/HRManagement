# PLAN-62 (P-15): the static checks of a leaver's access cut off in Keycloak, a hire's identity provisioned, and a real clearance.
#   1. AcSep62AccessClearanceTests is a required prodLike class (group isolated, or identity in a stage job of its own), marked
#      [RequiredAcceptance], and ac-ownership.json owns AC-SEP-62 for PLAN-62 with provesClaim.
#   2. No separation consumer of Admin.Logistics or IT.Infra sets ReturnedAt, an asset's Status or a device's AssignedTo (their party,
#      their SeparationCompletedConsumer, their SeparationClearanceReporting).
#   3. Auth.Directory's separation party calls CutOffAsync, and its compensation (IdentityLeaverService.RestoreAsync) filters on
#      IdpDisabledBySeparationId.
#   4. Production's settings say Keycloak:DirectorySync Enabled and Required true, the default role is hr-employee only, and the
#      prod-like compose file mirrors Enabled, Required and AdminClientId.
#   5. The separation saga sets SchemaVersion = 3, and the four SeparationCompletedConsumers accept 3.
#   6. HR.Health is a mandatory party in the code and in HR.Contracts.Web/appsettings.json; InsuranceClosed is SeparationStep's last value
#      (PLAN-63: but the values later plans appended after it, PendingRequestsClosed).
#   7. reconcile.sh grants no role but manage-users, view-users and query-users, to no account but directory-sync's service account: one
#      add-roles, guarded to that client and realm-management; no remove-roles; no user or group write but the profile.
#   8. The four SEP062 migrations exist, without a byte order mark.
#   9. The three clearance events are in docs/EVENT_PUBLISHER_INVENTORY.md.
#  10. The acceptance tests take the sync's secret only from AcceptanceHarness.ResolveServiceClientSecret (no variable read, no literal).
# -SelfTest plants a defect for each check and expects each to be refused, then checks the repository.
# ASCII only, Windows PowerShell 5.1-compatible syntax; run with: pwsh -NoProfile -File scripts/sep062-validate.ps1 [-SelfTest]
param([switch]$SelfTest)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($root)) { $root = (Get-Location).Path }

function Read-Text([string]$relative) {
    $path = Join-Path $root $relative
    if (-not (Test-Path $path)) { return $null }
    return [System.IO.File]::ReadAllText($path)
}

function Get-Json([string]$text) {
    if ($null -eq $text) { return $null }
    return ($text.TrimStart([char]0xFEFF) | ConvertFrom-Json)
}

function Remove-Comments([string]$text) {
    if ($null -eq $text) { return "" }
    return (($text -replace '(?s)/\*.*?\*/', '') -replace '(?m)//.*$', '')
}

$paths = @{
    Class = "src/Tests/HRManagement.AcceptanceTests/AcSep62AccessClearanceTests.cs"
    Acceptance = "src/Tests/HRManagement.AcceptanceTests"
    Scope = "tests/acceptance/ci-scope.json"
    Ownership = "tests/acceptance/ac-ownership.json"
    AuthParty = "src/Services/AuthDirectory/Auth.Directory.Infrastructure/Consumers/PartyAckConsumers.cs"
    Leaver = "src/Services/AuthDirectory/Auth.Directory.Infrastructure/Services/IdentityLeaverService.cs"
    AuthSettings = "src/Services/AuthDirectory/Auth.Directory.Web/appsettings.json"
    AuthProduction = "src/Services/AuthDirectory/Auth.Directory.Web/appsettings.Production.json"
    ProdLike = "docker-compose.acceptance-prodlike.yml"
    Saga = "src/Services/HRContracts/HR.Contracts.Infrastructure/Sagas/SeparationStateMachine.cs"
    ContractsSettings = "src/Services/HRContracts/HR.Contracts.Web/appsettings.json"
    Step = "src/Services/HRContracts/HR.Contracts.Domain/Enums/SeparationStep.cs"
    Reconcile = "deploy/keycloak/reconcile.sh"
    Inventory = "docs/EVENT_PUBLISHER_INVENTORY.md"
}

$clearanceSources = @(
    "src/Services/AdminLogistics/Admin.Logistics.Infrastructure/Consumers/PartyAckConsumers.cs",
    "src/Services/AdminLogistics/Admin.Logistics.Infrastructure/Consumers/SeparationCompletedConsumer.cs",
    "src/Services/AdminLogistics/Admin.Logistics.Infrastructure/Consumers/SeparationClearanceReporting.cs",
    "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Consumers/PartyAckConsumers.cs",
    "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Consumers/SeparationCompletedConsumer.cs",
    "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Consumers/SeparationClearanceReporting.cs"
)

$versionConsumers = @(
    "src/Services/AdminLogistics/Admin.Logistics.Infrastructure/Consumers/SeparationCompletedConsumer.cs",
    "src/Services/IDCard/IDCard.Infrastructure/Consumers/SeparationCompletedConsumer.cs",
    "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Consumers/SeparationCompletedConsumer.cs",
    "src/Services/AuthDirectory/Auth.Directory.Infrastructure/Consumers/SeparationCompletedConsumer.cs"
)

$migrations = @(
    @{ Dir = "src/Services/AuthDirectory/Auth.Directory.Infrastructure/Migrations"; Name = "SEP062_IdentityLifecycle" },
    @{ Dir = "src/Services/AdminLogistics/Admin.Logistics.Infrastructure/Migrations"; Name = "SEP062_AssetPendingSeparation" },
    @{ Dir = "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Migrations"; Name = "SEP062_DevicePendingSeparation" },
    @{ Dir = "src/Services/HRContracts/HR.Contracts.Infrastructure/Migrations"; Name = "SEP062_ClearanceItems" }
)

$events = @("ISeparationClearanceItemsReported", "ISeparationClearanceItemClosed", "ISeparationClearanceStatusChanged")

function Test-Scope($scope, $ownership, [string]$classText) {
    $problems = @()
    $entry = @($scope.prodLike | Where-Object { $_.class -eq "AcSep62AccessClearanceTests" })
    if ($entry.Count -ne 1) { return @("AcSep62AccessClearanceTests is not listed once in ci-scope.json prodLike") }
    if ($entry[0].required -ne $true) { $problems += "AcSep62AccessClearanceTests is not required" }
    if (@("isolated", "identity") -notcontains [string]$entry[0].group) { $problems += "AcSep62AccessClearanceTests is in group '$($entry[0].group)', not isolated or identity" }
    if ($null -eq $classText -or $classText -notmatch '\[RequiredAcceptance\]') { $problems += "AcSep62AccessClearanceTests is not marked [RequiredAcceptance]" }
    $own = $ownership.acs."AC-SEP-62"
    if ($null -eq $own) { $problems += "ac-ownership.json does not own AC-SEP-62" }
    elseif ($own.ownerPlan -ne "PLAN-62" -or $own.provesClaim -ne $true) { $problems += "AC-SEP-62 is not owned by PLAN-62 with provesClaim" }
    return $problems
}

function Test-NoReturnOrDetach($sources) {
    $problems = @()
    foreach ($source in $sources) {
        $code = Remove-Comments $source.Text
        if ($code -match '\.ReturnedAt\s*=(?!=)') { $problems += "$($source.Path) sets ReturnedAt" }
        if ($code -match '\.Status\s*=(?!=)\s*AssetStatus\.') { $problems += "$($source.Path) sets an asset's Status" }
        if ($code -match '\.AssignedTo\s*=(?!=)') { $problems += "$($source.Path) sets a device's AssignedTo" }
    }
    return $problems
}

function Test-AuthParty([string]$party, [string]$leaver) {
    $problems = @()
    $code = Remove-Comments $party
    if ($code -notmatch 'class SeparationPartyAckConsumer[\s\S]*?CutOffAsync\(') { $problems += "Auth.Directory's separation party does not call CutOffAsync" }
    if ($code -notmatch 'RestoreAsync\(') { $problems += "Auth.Directory's compensation does not call RestoreAsync" }
    $restore = [regex]::Match((Remove-Comments $leaver), 'public async Task<int> RestoreAsync[\s\S]*?\n    \}')
    if (-not $restore.Success -or $restore.Value -notmatch 'IdpDisabledBySeparationId\s*==\s*separationRecordId') {
        $problems += "the compensation does not filter on IdpDisabledBySeparationId"
    }
    return $problems
}

function Test-Settings([string]$settings, [string]$production, [string]$prodLike) {
    $problems = @()
    $base = Get-Json $settings
    $prod = Get-Json $production
    $sync = $prod.Keycloak.DirectorySync
    if ($null -eq $sync -or $sync.Enabled -ne $true) { $problems += "Production does not enable the directory sync" }
    if ($null -eq $sync -or $sync.Required -ne $true) { $problems += "Production does not require the directory sync" }
    $roles = @($base.Keycloak.DirectorySync.DefaultRealmRoles)
    if ($roles.Count -ne 1 -or $roles[0] -ne "hr-employee") { $problems += "the default realm role is not hr-employee only" }
    $allowed = @($base.Keycloak.DirectorySync.AllowedDefaultRoles)
    if ($allowed.Count -ne 1 -or $allowed[0] -ne "hr-employee") { $problems += "the allowed default roles are not hr-employee only" }
    foreach ($line in @('Keycloak__DirectorySync__Enabled: "true"', 'Keycloak__DirectorySync__Required: "true"', 'Keycloak__DirectorySync__AdminClientId: "directory-sync"')) {
        if ($null -eq $prodLike -or -not $prodLike.Contains($line)) { $problems += "the prod-like file does not mirror $line" }
    }
    return $problems
}

function Test-Version([string]$saga, $consumers) {
    $problems = @()
    if ((Remove-Comments $saga) -notmatch 'Publish<ISeparationCompleted>\(new[\s\S]*?SchemaVersion\s*=\s*3') { $problems += "the saga does not set SchemaVersion = 3" }
    foreach ($consumer in $consumers) {
        if ((Remove-Comments $consumer.Text) -notmatch 'supportedMax:\s*3') { $problems += "$($consumer.Path) does not accept SchemaVersion 3" }
    }
    return $problems
}

function Test-Health([string]$saga, [string]$settings, [string]$step) {
    $problems = @()
    $options = [regex]::Match((Remove-Comments $saga), 'MandatoryParties \{ get; set; \} =\s*\[[\s\S]*?\];')
    if (-not $options.Success -or $options.Value -notmatch 'ProcessParties\.Health') { $problems += "HR.Health is not a mandatory party in SeparationSagaOptions" }
    $parties = @((Get-Json $settings).Sagas.Separation.MandatoryParties)
    if ($parties -notcontains "HR.Health") { $problems += "HR.Health is not in Sagas:Separation:MandatoryParties" }
    $body = [regex]::Match((Remove-Comments $step), 'enum SeparationStep\s*\{([\s\S]*?)\}')
    $values = @([regex]::Matches(($body.Groups[1].Value -replace '\[[^\]]*\]', ''), '\b([A-Z][A-Za-z]+)\b') | ForEach-Object { $_.Groups[1].Value })
    # PLAN-63 appended PendingRequestsClosed after it: InsuranceClosed stays appended, never inserted - only the values later plans
    # appended may follow it.
    $index = [array]::IndexOf($values, "InsuranceClosed")
    $after = @($values | Select-Object -Skip ($index + 1) | Where-Object { @("PendingRequestsClosed") -notcontains $_ })
    if ($values.Count -eq 0 -or $index -lt 0 -or $after.Count -gt 0) { $problems += "InsuranceClosed is not SeparationStep's last value (but the values later plans appended)" }
    return $problems
}

function Test-Reconcile([string]$text) {
    $problems = @()
    $code = (($text -split "`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
    $adds = [regex]::Matches($code, '\badd-roles\b').Count
    if ($adds -ne 1) { $problems += "reconcile.sh has $adds add-roles calls, not one" }
    if ($code -match '\bremove-roles\b') { $problems += "reconcile.sh removes a role mapping" }
    if ($code -match '\bkc (create|update|delete) (users(?!/profile)|groups)') { $problems += "reconcile.sh writes a user or a group" }
    if ($code -notmatch '\[ "\$client" = "directory-sync" \] \|\| die') { $problems += "reconcile.sh grants roles to another account than directory-sync's" }
    if ($code -notmatch '\[ "\$roleclient" = "realm-management" \] \|\| die') { $problems += "reconcile.sh grants another client's roles" }
    if ($code -notmatch 'case " manage-users view-users query-users " in') { $problems += "reconcile.sh grants another role than the three" }
    return $problems
}

function Test-Migrations($specs) {
    $problems = @()
    foreach ($spec in $specs) {
        $dir = Join-Path $root $spec.Dir
        $files = @(Get-ChildItem -Path $dir -Filter "*_$($spec.Name)*.cs" -ErrorAction SilentlyContinue)
        if ($files.Count -lt 2) { $problems += "migration $($spec.Name) is missing in $($spec.Dir)"; continue }
        foreach ($file in $files) {
            $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $problems += "$($file.Name) has a byte order mark" }
        }
    }
    return $problems
}

function Test-Inventory([string]$text) {
    $problems = @()
    foreach ($event in $events) {
        if ($null -eq $text -or -not $text.Contains("``$event``")) { $problems += "$event has no row in EVENT_PUBLISHER_INVENTORY.md" }
    }
    return $problems
}

function Get-AcceptanceSources {
    $dir = Join-Path $root $paths.Acceptance
    return @(Get-ChildItem -Path $dir -Filter "*.cs" | Where-Object { $_.Name -like "AcSep62*" -or $_.Name -eq "AcceptanceLeaverFixture.cs" } | ForEach-Object {
        @{ Path = $_.Name; Text = [System.IO.File]::ReadAllText($_.FullName) }
    })
}

function Test-Secret($sources) {
    $problems = @()
    $resolved = $false
    foreach ($source in $sources) {
        $code = Remove-Comments $source.Text
        if ($code -match 'KEYCLOAK_DIRECTORY_SYNC_SECRET|DirectorySync__AdminClientSecret') { $problems += "$($source.Path) reads the sync's secret from a variable" }
        if ($code -match '"client_secret"\]\s*=\s*"[^"]+"') { $problems += "$($source.Path) holds a client secret literal" }
        if ($code -match 'ResolveServiceClientSecret\("directory-sync"\)') { $resolved = $true }
    }
    if (-not $resolved) { $problems += "no acceptance source takes the sync's secret from ResolveServiceClientSecret" }
    return $problems
}

function Get-Sources($list) { return @($list | ForEach-Object { @{ Path = $_; Text = (Read-Text $_) } }) }

function Invoke-All {
    $problems = @()
    $problems += Test-Scope (Get-Json (Read-Text $paths.Scope)) (Get-Json (Read-Text $paths.Ownership)) (Read-Text $paths.Class)
    $problems += Test-NoReturnOrDetach (Get-Sources $clearanceSources)
    $problems += Test-AuthParty (Read-Text $paths.AuthParty) (Read-Text $paths.Leaver)
    $problems += Test-Settings (Read-Text $paths.AuthSettings) (Read-Text $paths.AuthProduction) (Read-Text $paths.ProdLike)
    $problems += Test-Version (Read-Text $paths.Saga) (Get-Sources $versionConsumers)
    $problems += Test-Health (Read-Text $paths.Saga) (Read-Text $paths.ContractsSettings) (Read-Text $paths.Step)
    $problems += Test-Reconcile (Read-Text $paths.Reconcile)
    $problems += Test-Migrations $migrations
    $problems += Test-Inventory (Read-Text $paths.Inventory)
    $problems += Test-Secret (Get-AcceptanceSources)
    return $problems
}

if ($SelfTest) {
    $failures = @()
    $planted = 0

    # 1.
    $scope = Get-Json (Read-Text $paths.Scope); $own = Get-Json (Read-Text $paths.Ownership); $class = Read-Text $paths.Class
    $copy = Get-Json (Read-Text $paths.Scope); foreach ($e in $copy.prodLike) { if ($e.class -eq "AcSep62AccessClearanceTests") { $e.required = $false } }
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class not required was not refused" }
    $copy = Get-Json (Read-Text $paths.Scope); foreach ($e in $copy.prodLike) { if ($e.class -eq "AcSep62AccessClearanceTests") { $e.group = "main" } }
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class in the main group was not refused" }
    $own2 = Get-Json (Read-Text $paths.Ownership); $own2.acs."AC-SEP-62".provesClaim = $false
    $planted++; if ((Test-Scope $scope $own2 $class).Count -eq 0) { $failures += "AC-SEP-62 not proving its claim was not refused" }
    $planted++; if ((Test-Scope $scope $own ($class -replace '\[RequiredAcceptance\]', '')).Count -eq 0) { $failures += "a class without [RequiredAcceptance] was not refused" }

    # 2.
    foreach ($line in @('a.ReturnedAt = DateTime.UtcNow;', 'asset.Status = AssetStatus.InStorage;', 'd.AssignedTo = null;')) {
        $planted++; if ((Test-NoReturnOrDetach @(@{ Path = "planted.cs"; Text = "class X { void M() { $line } }" })).Count -eq 0) { $failures += "a consumer's '$line' was not refused" }
    }
    $planted++; if ((Test-NoReturnOrDetach @(@{ Path = "planted.cs"; Text = "class X { bool M() => a.ReturnedAt == null; } // a.ReturnedAt = x" })).Count -ne 0) { $failures += "a comparison or a comment was taken for a write" }

    # 3.
    $party = Read-Text $paths.AuthParty; $leaver = Read-Text $paths.Leaver
    $planted++; if ((Test-AuthParty ($party -replace 'leaver\.CutOffAsync\(', 'leaver.DeactivateAsync(') $leaver).Count -eq 0) { $failures += "a party without CutOffAsync was not refused" }
    $planted++; if ((Test-AuthParty $party ($leaver -replace 'u\.IdpDisabledBySeparationId == separationRecordId', 'true')).Count -eq 0) { $failures += "a compensation without its filter was not refused" }

    # 4.
    $settings = Read-Text $paths.AuthSettings; $production = Read-Text $paths.AuthProduction; $prodLike = Read-Text $paths.ProdLike
    $planted++; if ((Test-Settings $settings ($production -replace '"Required":\s*true', '"Required":  false') $prodLike).Count -eq 0) { $failures += "Production not requiring the sync was not refused" }
    $planted++; if ((Test-Settings ($settings -replace '"hr-employee"\s*\]\s*,\s*"AllowedDefaultRoles"', '"hr-core" ], "AllowedDefaultRoles"') $production $prodLike).Count -eq 0) { $failures += "a default role hr-core was not refused" }
    $planted++; if ((Test-Settings $settings $production ($prodLike -replace 'Keycloak__DirectorySync__Required: "true"', 'Keycloak__DirectorySync__Required: "false"')).Count -eq 0) { $failures += "a prod-like file that does not mirror Required was not refused" }

    # 5.
    $saga = Read-Text $paths.Saga
    $planted++; if ((Test-Version ($saga -replace 'SchemaVersion = 3', 'Planted = 3') (Get-Sources $versionConsumers)).Count -eq 0) { $failures += "a saga without SchemaVersion 3 was not refused" }
    $consumers = Get-Sources $versionConsumers; $consumers[1] = @{ Path = $consumers[1].Path; Text = ($consumers[1].Text -replace 'supportedMax: 3', 'supportedMax: 2') }
    $planted++; if ((Test-Version $saga $consumers).Count -eq 0) { $failures += "a consumer accepting 2 was not refused" }

    # 6.
    $contracts = Read-Text $paths.ContractsSettings; $step = Read-Text $paths.Step
    $planted++; if ((Test-Health ($saga -replace 'ProcessParties\.Archive,\s*ProcessParties\.Health', 'ProcessParties.Archive') $contracts $step).Count -eq 0) { $failures += "HR.Health missing from the code was not refused" }
    $planted++; if ((Test-Health $saga ($contracts -replace '"HR.Health"', '"HR.Planted"') $step).Count -eq 0) { $failures += "HR.Health missing from the settings was not refused" }
    $planted++; if ((Test-Health $saga $contracts ($step -replace 'InsuranceClosed,', "InsuranceClosed,`n    Planted,")).Count -eq 0) { $failures += "InsuranceClosed not last was not refused" }

    # 7.
    $reconcile = Read-Text $paths.Reconcile
    $planted++; if ((Test-Reconcile ($reconcile + "`nkc remove-roles -r x --uid y --rolename z")).Count -eq 0) { $failures += "a removed role mapping was not refused" }
    $planted++; if ((Test-Reconcile ($reconcile + "`nkc add-roles -r x --uusername hradmin --rolename realm-admin")).Count -eq 0) { $failures += "a second grant was not refused" }
    $planted++; if ((Test-Reconcile ($reconcile -replace 'case " manage-users view-users query-users " in', 'case " manage-users view-users query-users realm-admin " in')).Count -eq 0) { $failures += "a fourth role was not refused" }
    $planted++; if ((Test-Reconcile ($reconcile + "`nkc update users/abc -r x -s enabled=false")).Count -eq 0) { $failures += "a user write was not refused" }

    # 8.
    $planted++; if ((Test-Migrations @(@{ Dir = "src/Services/HRContracts/HR.Contracts.Domain"; Name = "SEP062_ClearanceItems" })).Count -eq 0) { $failures += "a missing migration was not refused" }

    # 9.
    $inventory = Read-Text $paths.Inventory
    $planted++; if ((Test-Inventory ($inventory -replace 'ISeparationClearanceStatusChanged', 'IPlanted')).Count -eq 0) { $failures += "an event without its row was not refused" }

    # 10.
    $sources = Get-AcceptanceSources
    $copy = @($sources | ForEach-Object { if ($_.Path -like "AcSep62Journey*") { @{ Path = $_.Path; Text = $_.Text + "`nclass Planted { string S() => Environment.GetEnvironmentVariable(""KEYCLOAK_DIRECTORY_SYNC_SECRET""); }" } } else { $_ } })
    $planted++; if ((Test-Secret $copy).Count -eq 0) { $failures += "a secret read from a variable was not refused" }
    $copy = @($sources | ForEach-Object { @{ Path = $_.Path; Text = ($_.Text -replace 'ResolveServiceClientSecret\("directory-sync"\)', 'ResolveServiceClientSecret("svc-any")') } })
    $planted++; if ((Test-Secret $copy).Count -eq 0) { $failures += "no resolved secret was not refused" }

    $repository = Invoke-All
    if ($repository.Count -gt 0) { $failures += $repository | ForEach-Object { "repository: $_" } }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Host "[FAIL] $_" }
        Write-Host "[FAIL] sep062-validate self-test"
        exit 1
    }
    Write-Host "[PASS] sep062-validate self-test: $planted planted defects refused, the repository passes"
    exit 0
}

$problems = Invoke-All
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "[FAIL] $_" }
    Write-Host "[FAIL] sep062-validate: $($problems.Count) problem(s)"
    exit 1
}
Write-Host "[PASS] sep062-validate: AC-SEP-62 is a required prodLike class and owned; no separation consumer returns custody or detaches a device; the Auth.Directory party cuts off in Keycloak and its compensation gives back only its separation's logins; Production requires the sync with hr-employee only and the prod-like stack mirrors it; the saga publishes version 3 and the four consumers accept it; HR.Health is the eighth party and InsuranceClosed the last step; reconcile grants only directory-sync's three roles; the four SEP062 migrations exist without a BOM; the three events are inventoried; the tests take the sync's secret only from ResolveServiceClientSecret"
exit 0
