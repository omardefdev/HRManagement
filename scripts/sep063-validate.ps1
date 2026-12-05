# PLAN-63 (P-14): the static checks of a true cancel and compensation of a separation, HR.Core's effects, and rehire.
#   1. AcSep63SagaCompensationTests is a required prodLike class (its own group, compensation, in the prodlike-identity job after
#      AC-SEP-62, or a stage job of its own), marked [RequiredAcceptance]; ac-ownership.json owns AC-SEP-63 for PLAN-63 with provesClaim.
#   2. The saga: a resume sends Compensate = IsCompensating (true while compensating, false otherwise); ISeparationCompleted is published
#      only by PublishFinalCompleted, which refuses a compensating saga, and nothing in Compensating or Cancelled calls it; Cancelled
#      publishes ISeparationSagaFinalized with Cancelled = true.
#   3. Every compensation of IDCard, IT.Infra, Payroll, HR.Core and HR.Contracts filters on its separation's marker; none restores by the
#      employee alone (the pre-PLAN-63 filters are gone).
#   4. Every publisher of ISeparationPartyCompleted sets Compensated.
#   5. The only cancel of a separation after its execution is CancelSeparationCommand: ICancelSeparationSaga is published by
#      MassTransitEventPublisher.CancelSeparationSagaAsync alone, and only CancelSeparationHandler calls it.
#   6. Compensating is an open status (and in the partial unique index), executed-or-later, and known to LegacyStatus.
#   7. HR.Contracts is the first mandatory party, in the code and in HR.Contracts.Web/appsettings.json; Compensating and
#      PendingRequestsClosed are the last values of their enums.
#   8. ISeparationStepCompleted is published nowhere.
#   9. The six SEP063 migrations exist without a byte order mark; each that changes data lifts FORCE on its tables and puts it back.
#  10. No SQL write in AcSep63*.cs or AcceptanceLeaverFixture.cs but the named allowances (P-10).
# -SelfTest plants a defect for each check and expects each to be refused, then checks the repository.
# ASCII only, Windows PowerShell 5.1-compatible syntax; run with: pwsh -NoProfile -File scripts/sep063-validate.ps1 [-SelfTest]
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

# The body of the first method named $name in $text: from its declaration to the closing brace at the declaration's indentation.
function Get-Method([string]$text, [string]$name) {
    if ($null -eq $text) { return "" }
    $m = [regex]::Match($text, "(?m)^(?<indent>[ ]*)(?:public|private|protected|internal)[^\r\n]*\b" + [regex]::Escape($name) + "\(")
    if (-not $m.Success) { return "" }
    $indent = $m.Groups["indent"].Value
    $end = [regex]::Match($text.Substring($m.Index), "(?m)^" + [regex]::Escape($indent) + "\}")
    if (-not $end.Success) { return $text.Substring($m.Index) }
    return $text.Substring($m.Index, $end.Index + $end.Length)
}

$paths = @{
    Class = "src/Tests/HRManagement.AcceptanceTests/AcSep63SagaCompensationTests.cs"
    Fixture = "src/Tests/HRManagement.AcceptanceTests/AcceptanceLeaverFixture.cs"
    Acceptance = "src/Tests/HRManagement.AcceptanceTests"
    Scope = "tests/acceptance/ci-scope.json"
    Ownership = "tests/acceptance/ac-ownership.json"
    Saga = "src/Services/HRContracts/HR.Contracts.Infrastructure/Sagas/SeparationStateMachine.cs"
    Rules = "src/Services/HRContracts/HR.Contracts.Domain/Services/SeparationWorkflowRules.cs"
    Status = "src/Services/HRContracts/HR.Contracts.Domain/Enums/SeparationStatus.cs"
    Step = "src/Services/HRContracts/HR.Contracts.Domain/Enums/SeparationStep.cs"
    Context = "src/Services/HRContracts/HR.Contracts.Infrastructure/Data/ContractsDbContext.cs"
    ContractsSettings = "src/Services/HRContracts/HR.Contracts.Web/appsettings.json"
    Publisher = "src/Services/HRContracts/HR.Contracts.Infrastructure/Messaging/MassTransitEventPublisher.cs"
    Handlers = "src/Services/HRContracts/HR.Contracts.Application/Features/SeparationRecords/SeparationRecordHandlers.cs"
    IdCard = "src/Services/IDCard/IDCard.Infrastructure/Consumers/PartyAckConsumers.cs"
    ItInfra = "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Consumers/PartyAckConsumers.cs"
    Payroll = "src/Services/Payroll/Payroll.Application/Features/InboundEvents/SeparationCompensation.cs"
    PayrollHandlers = "src/Services/Payroll/Payroll.Application/Features/InboundEvents/InboundEventHandlers.cs"
    HrCore = "src/Services/HRCore/HR.Core.Infrastructure/Services/Separation/SeparationHrCoreEffectsService.cs"
    Contracts = "src/Services/HRContracts/HR.Contracts.Infrastructure/Consumers/SagaSupportConsumers.cs"
}

$migrations = @(
    @{ Dir = "src/Services/HRCore/HR.Core.Infrastructure/Migrations"; Name = "SEP063_SeparationEffects" },
    @{ Dir = "src/Services/HRContracts/HR.Contracts.Infrastructure/Migrations"; Name = "SEP063_SeparationSagaCompensation" },
    @{ Dir = "src/Services/HRContracts/HR.Contracts.Infrastructure/Migrations"; Name = "SEP063_ContractsCompensationMarkers" },
    @{ Dir = "src/Services/IDCard/IDCard.Infrastructure/Migrations"; Name = "SEP063_CardSeparationMarkers" },
    @{ Dir = "src/Services/ITInfrastructure/IT.Infra.Infrastructure/Migrations"; Name = "SEP063_PermissionSeparationMarker" },
    @{ Dir = "src/Services/Payroll/Payroll.Infrastructure/Migrations"; Name = "SEP063_PayProfileSeparationMarker" }
)

# The named SQL allowances of the class and the fixture (P-10): the methods allowed to write, each with its reason.
$allowances = @{
    "OccupyPositionAllowanceAsync" = "a copy's funded position: no screen assigns an existing employee to a funded position (only the hire closure does)"
    "RetiredAllowanceAsync" = "AC-SEP-63d: an employee already Retired before his separation executes (the plan's documented SQL set-up)"
    "SomeoneElseAllowanceAsync" = "AC-SEP-63g: the vacated position given to someone else, undone in the scenario's clean-up"
    "UndoSomeoneElseAllowanceAsync" = "AC-SEP-63g's clean-up: the other assignment undone and the position vacant again"
    "ReleasePositionAllowanceAsync" = "AC-SEP-63g's clean-up: the position the class gave the copy vacant again (P-11: no position left taken)"
}

function Test-Scope($scope, $ownership, [string]$classText) {
    $problems = @()
    $entry = @($scope.prodLike | Where-Object { $_.class -eq "AcSep63SagaCompensationTests" })
    if ($entry.Count -ne 1) { return @("AcSep63SagaCompensationTests is not listed once in prodLike[]") }
    if ($entry[0].required -ne $true) { $problems += "AcSep63SagaCompensationTests is not required" }
    if (@("main", "journey", "isolated", "s2s42", "final", "pol49", "cycle", "leastpriv") -contains [string]$entry[0].group) {
        $problems += "AcSep63SagaCompensationTests is in group '$($entry[0].group)': it stops services and recreates hr-contracts-web, so it runs in a group of its own"
    }
    $group = "prodLike:" + [string]$entry[0].group
    $jobs = @($scope.stageJobs | Where-Object { @($_.stages) -contains $group })
    if ($jobs.Count -ne 1) { $problems += "no stage job runs $group" }
    if ($classText -notmatch '\[RequiredAcceptance\]') { $problems += "AcSep63SagaCompensationTests is not marked [RequiredAcceptance]" }
    $own = $ownership.acs."AC-SEP-63"
    if ($null -eq $own -or $own.ownerPlan -ne "PLAN-63" -or $own.provesClaim -ne $true) { $problems += "ac-ownership.json does not own AC-SEP-63 for PLAN-63 with provesClaim" }
    return $problems
}

function Test-Saga([string]$saga) {
    $problems = @()
    $code = Remove-Comments $saga
    if ($code -notmatch 'compensating\s*=>\s*compensating\.IfElse' -or $code -notmatch 'DispatchPendingParties\(ctx,\s*compensate:\s*true\)') {
        $problems += "the resume does not send Compensate = true while compensating"
    }
    if ($code -notmatch '(?s)When\(Resume\)\s*\.Then\(.*?\.IfElse\(\s*ctx\s*=>\s*ctx\.Saga\.IsCompensating') {
        $problems += "the resume does not branch on IsCompensating"
    }
    $final = Get-Method $code "PublishFinalCompleted"
    if ($final -notmatch 'if\s*\(ctx\.Saga\.IsCompensating\)\s*throw') { $problems += "PublishFinalCompleted does not refuse a compensating saga" }
    $publishers = [regex]::Matches($code, 'Publish<ISeparationCompleted>').Count
    if ($publishers -ne 1) { $problems += "ISeparationCompleted is published $publishers time(s) in the saga, not once (in PublishFinalCompleted)" }
    foreach ($state in @("Compensating", "Cancelled")) {
        $block = [regex]::Match($code, "(?s)During\($state,(.*?)\);\s*(?:During\(|\})")
        if (-not $block.Success) { $problems += "no During($state) block"; continue }
        if ($block.Groups[1].Value -match 'PublishFinalCompleted') { $problems += "During($state) publishes the completion" }
    }
    $cancelled = Get-Method $code "PublishCancelled"
    if ($cancelled -notmatch 'ISeparationSagaFinalized' -or $cancelled -notmatch 'Cancelled\s*=\s*true') { $problems += "Cancelled does not publish its finalization with Cancelled = true" }
    return $problems
}

function Test-Compensations($texts) {
    $problems = @()
    $id = Get-Method (Remove-Comments $texts.IdCard) "CompensateAsync"
    if ($id -notmatch 'RevokedBySeparationId\s*==\s*m\.SeparationRecordId') { $problems += "IDCard's compensation does not filter on RevokedBySeparationId" }
    if ($id -match 'c\.UrgentRevoke\)' -or $id -match 'Status\s*=\s*CardStatus\.Active') { $problems += "IDCard's compensation still restores by the employee alone (Active)" }
    $it = Get-Method (Remove-Comments $texts.ItInfra) "CompensateAsync"
    if ($it -notmatch 'RevokedBySeparationId\s*==\s*m\.SeparationRecordId') { $problems += "IT.Infra's compensation does not filter on RevokedBySeparationId" }
    if ($it -match 'p\.RevokedAt\s*!=\s*null') { $problems += "IT.Infra's compensation still restores every revoked permission of the employee" }
    $pay = Remove-Comments $texts.Payroll
    $payProfile = Get-Method (Remove-Comments $texts.PayrollHandlers) "ReactivateClosedProfileAsync"
    if ($payProfile -notmatch 'DeactivatedBySeparationId\s*==\s*separationRecordId') { $problems += "Payroll's profile compensation does not filter on DeactivatedBySeparationId" }
    if ($pay -notmatch 'SourceReference\s*==\s*marker' -or $pay -notmatch 'SeparationRecordId\s*==\s*request\.SeparationRecordId') { $problems += "Payroll's compensation does not filter its deductions and settlement on the separation" }
    $core = Get-Method (Remove-Comments $texts.HrCore) "CompensateAsync"
    if ($core -notmatch 'e\.SeparationRecordId\s*==\s*separationRecordId') { $problems += "HR.Core's compensation does not read its SeparationEffect by the separation" }
    $contracts = Get-Method (Remove-Comments $texts.Contracts) "CompensateAsync"
    if ($contracts -notmatch 'TerminatedBySeparationId\s*==\s*m\.SeparationRecordId' -or ([regex]::Matches($contracts, 'CancelledBySeparationId\s*==\s*m\.SeparationRecordId').Count -lt 2)) {
        $problems += "HR.Contracts' compensation does not filter the contract and the requests on their markers"
    }
    return $problems
}

function Get-ServiceSources {
    $dirs = @("src/Services", "src/Shared")
    $files = @()
    foreach ($d in $dirs) {
        $files += Get-ChildItem -Path (Join-Path $root $d) -Recurse -Filter *.cs |
            Where-Object { $_.FullName -notmatch '[\\/](obj|bin|Migrations)[\\/]' }
    }
    return @($files | ForEach-Object { @{ Path = $_.FullName.Substring($root.Length + 1); Text = [System.IO.File]::ReadAllText($_.FullName) } })
}

function Test-CompensatedFlag($sources) {
    $problems = @()
    foreach ($s in $sources) {
        $code = Remove-Comments $s.Text
        foreach ($m in [regex]::Matches($code, '(?s)Publish<ISeparationPartyCompleted>\(new\s*\{(.*?)\}\s*\)')) {
            if ($m.Groups[1].Value -notmatch 'Compensated') { $problems += "$($s.Path): a publish of ISeparationPartyCompleted without Compensated" }
        }
    }
    return $problems
}

function Test-OneCancelPath($sources) {
    $problems = @()
    foreach ($s in $sources) {
        $code = Remove-Comments $s.Text
        if ($code -match 'Publish<[A-Za-z.]*ICancelSeparationSaga>' -and $s.Path -notmatch 'MassTransitEventPublisher\.cs$') {
            $problems += "$($s.Path) publishes ICancelSeparationSaga (the one path is CancelSeparationCommand)"
        }
        if ($code -match '\.CancelSeparationSagaAsync\(' -and $s.Path -notmatch 'SeparationRecordHandlers\.cs$') {
            $problems += "$($s.Path) calls CancelSeparationSagaAsync (only CancelSeparationHandler may)"
        }
    }
    return $problems
}

function Test-Compensating([string]$rules, [string]$context) {
    $problems = @()
    $code = Remove-Comments $rules
    $open = [regex]::Match($code, '(?s)OpenStatuses\s*\{\s*get;\s*\}\s*=\s*\[(.*?)\];')
    if (-not $open.Success -or $open.Groups[1].Value -notmatch 'SeparationStatus\.Compensating') { $problems += "Compensating is not an open status" }
    $executed = [regex]::Match($code, '(?s)bool IsExecutedOrLater\(SeparationStatus status\)\s*=>(.*?);')
    if (-not $executed.Success -or $executed.Groups[1].Value -notmatch 'SeparationStatus\.Compensating') { $problems += "Compensating is not executed-or-later" }
    if ($code -notmatch '"Compensating"\s*=>\s*SeparationStatus\.Compensating') { $problems += "LegacyStatus does not map a compensating saga to Compensating" }
    if ($context -notmatch "SeparationRecordOpenIndexFilter\s*=\s*[^;]*'Compensating'") { $problems += "the open records' index does not count Compensating" }
    return $problems
}

function Test-Parties([string]$saga, [string]$settings, [string]$status, [string]$step) {
    $problems = @()
    if ((Remove-Comments $saga) -notmatch '(?s)MandatoryParties\s*\{\s*get;\s*set;\s*\}\s*=\s*\[\s*ProcessParties\.Contracts,') { $problems += "HR.Contracts is not the first mandatory party in the code" }
    $json = Get-Json $settings
    $parties = @($json.Sagas.Separation.MandatoryParties)
    if ($parties.Count -lt 1 -or $parties[0] -ne "HR.Contracts") { $problems += "HR.Contracts is not the first mandatory party in HR.Contracts.Web/appsettings.json" }
    if ((Remove-Comments $status) -notmatch '(?s)\bCompensating\s*\}\s*$') { $problems += "Compensating is not SeparationStatus's last value" }
    if ((Remove-Comments $step) -notmatch '(?s)\bPendingRequestsClosed\s*\}\s*$') { $problems += "PendingRequestsClosed is not SeparationStep's last value" }
    return $problems
}

function Test-StepRetired($sources) {
    $problems = @()
    foreach ($s in $sources) {
        if ((Remove-Comments $s.Text) -match 'Publish<[A-Za-z.]*ISeparationStepCompleted>') { $problems += "$($s.Path) publishes ISeparationStepCompleted" }
    }
    return $problems
}

function Test-Migrations($specs) {
    $problems = @()
    foreach ($spec in $specs) {
        $dir = Join-Path $root $spec.Dir
        $file = @(Get-ChildItem -Path $dir -Filter "*_$($spec.Name).cs" -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "*.Designer.cs" })
        if ($file.Count -ne 1) { $problems += "migration $($spec.Name) is missing"; continue }
        $bytes = [System.IO.File]::ReadAllBytes($file[0].FullName)
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $problems += "migration $($spec.Name) has a byte order mark" }
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
        if ($text -match '(?i)\b(UPDATE\s+"|INSERT\s+INTO\s+")') {
            foreach ($table in ([regex]::Matches($text, "ALTER TABLE ""(?<t>[A-Za-z]+)"" NO FORCE ROW LEVEL SECURITY") | ForEach-Object { $_.Groups["t"].Value } | Select-Object -Unique)) {
                if ($text -notmatch "ALTER TABLE ""$table"" FORCE ROW LEVEL SECURITY") { $problems += "migration $($spec.Name) lifts FORCE on $table and does not put it back" }
            }
            foreach ($written in ([regex]::Matches($text, '(?i)(?:UPDATE|INSERT\s+INTO)\s+"(?<t>[A-Za-z]+)"') | ForEach-Object { $_.Groups["t"].Value } | Select-Object -Unique)) {
                if ($text -notmatch "ALTER TABLE ""$written"" NO FORCE ROW LEVEL SECURITY") { $problems += "migration $($spec.Name) writes $written without lifting FORCE" }
            }
        }
    }
    return $problems
}

function Test-Allowances([string]$classText, [string]$fixtureText, $allowed) {
    $problems = @()
    foreach ($pair in @(@{ Name = "AcSep63SagaCompensationTests.cs"; Text = $classText }, @{ Name = "AcceptanceLeaverFixture.cs"; Text = $fixtureText })) {
        $code = Remove-Comments $pair.Text
        foreach ($m in [regex]::Matches($code, '(?i)"[^"\r\n]*\b(INSERT\s+INTO|UPDATE\s+\\?"|DELETE\s+FROM)')) {
            $before = $code.Substring(0, $m.Index)
            $method = [regex]::Matches($before, '(?m)^\s*(?:public|private|internal|protected)[^\r\n(]*\s(?<n>[A-Za-z0-9_]+)\(') | Select-Object -Last 1
            $name = if ($method) { $method.Groups["n"].Value } else { "?" }
            if (-not $allowed.ContainsKey($name) -and $name -ne "ClassifyEmployeeRecordAsync") {
                $problems += "$($pair.Name): a SQL write in $name, which is no named allowance"
            }
        }
    }
    return $problems
}

function Invoke-All {
    $sources = Get-ServiceSources
    $problems = @()
    $problems += Test-Scope (Get-Json (Read-Text $paths.Scope)) (Get-Json (Read-Text $paths.Ownership)) (Read-Text $paths.Class)
    $problems += Test-Saga (Read-Text $paths.Saga)
    $problems += Test-Compensations @{ IdCard = (Read-Text $paths.IdCard); ItInfra = (Read-Text $paths.ItInfra); Payroll = (Read-Text $paths.Payroll); PayrollHandlers = (Read-Text $paths.PayrollHandlers); HrCore = (Read-Text $paths.HrCore); Contracts = (Read-Text $paths.Contracts) }
    $problems += Test-CompensatedFlag $sources
    $problems += Test-OneCancelPath $sources
    $problems += Test-Compensating (Read-Text $paths.Rules) (Read-Text $paths.Context)
    $problems += Test-Parties (Read-Text $paths.Saga) (Read-Text $paths.ContractsSettings) (Read-Text $paths.Status) (Read-Text $paths.Step)
    $problems += Test-StepRetired $sources
    $problems += Test-Migrations $migrations
    $problems += Test-Allowances (Read-Text $paths.Class) (Read-Text $paths.Fixture) $allowances
    return $problems
}

if ($SelfTest) {
    $failures = @()
    $planted = 0
    $scope = Get-Json (Read-Text $paths.Scope)
    $own = Get-Json (Read-Text $paths.Ownership)
    $class = Read-Text $paths.Class
    $copy = Get-Json (Read-Text $paths.Scope); ($copy.prodLike | Where-Object { $_.class -eq "AcSep63SagaCompensationTests" }).required = $false
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class not required was not refused" }
    $copy = Get-Json (Read-Text $paths.Scope); ($copy.prodLike | Where-Object { $_.class -eq "AcSep63SagaCompensationTests" }).group = "main"
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class in the main group was not refused" }
    $own2 = Get-Json (Read-Text $paths.Ownership); $own2.acs."AC-SEP-63".provesClaim = $false
    $planted++; if ((Test-Scope $scope $own2 $class).Count -eq 0) { $failures += "AC-SEP-63 not proving its claim was not refused" }
    $planted++; if ((Test-Scope $scope $own ($class -replace '\[RequiredAcceptance\]', '')).Count -eq 0) { $failures += "a class without [RequiredAcceptance] was not refused" }

    $saga = Read-Text $paths.Saga
    $planted++; if ((Test-Saga ($saga -replace 'DispatchPendingParties\(ctx,\s*compensate:\s*true\)', 'DispatchPendingParties(ctx, compensate: false)')).Count -eq 0) { $failures += "a resume sending Compensate=false was not refused" }
    $planted++; if ((Test-Saga ($saga -replace 'if \(ctx\.Saga\.IsCompensating\)\s*throw', 'if (false) throw')).Count -eq 0) { $failures += "a completion that does not refuse a compensating saga was not refused" }
    $planted++; if ((Test-Saga ($saga -replace 'Cancelled = true', 'Cancelled = false')).Count -eq 0) { $failures += "a Cancelled end without its finalization was not refused" }
    $planted++; if ((Test-Saga ($saga -replace 'Ignore\(Cancel\),\s*Ignore\(TimeoutSchedule\.Received\)\);', 'When(Cancel).ThenAsync(PublishFinalCompleted), Ignore(TimeoutSchedule.Received));')).Count -eq 0) { $failures += "a completion published from Cancelled was not refused" }

    $texts = @{ IdCard = (Read-Text $paths.IdCard); ItInfra = (Read-Text $paths.ItInfra); Payroll = (Read-Text $paths.Payroll); PayrollHandlers = (Read-Text $paths.PayrollHandlers); HrCore = (Read-Text $paths.HrCore); Contracts = (Read-Text $paths.Contracts) }
    $t = $texts.Clone(); $t.IdCard = $t.IdCard -replace 'c\.RevokedBySeparationId == m\.SeparationRecordId', 'c.UrgentRevoke'
    $planted++; if ((Test-Compensations $t).Count -eq 0) { $failures += "IDCard restoring by the employee alone was not refused" }
    $t = $texts.Clone(); $t.ItInfra = $t.ItInfra -replace 'p\.RevokedBySeparationId == m\.SeparationRecordId', 'p.RevokedAt != null'
    $planted++; if ((Test-Compensations $t).Count -eq 0) { $failures += "IT.Infra restoring every revoked permission was not refused" }
    $t = $texts.Clone(); $t.PayrollHandlers = $t.PayrollHandlers -replace 'p\.DeactivatedBySeparationId == separationRecordId', '!p.IsActive'
    $planted++; if ((Test-Compensations $t).Count -eq 0) { $failures += "Payroll reactivating any closed profile was not refused" }
    $t = $texts.Clone(); $t.HrCore = $t.HrCore -replace 'e\.SeparationRecordId == separationRecordId && ', ''
    $planted++; if ((Test-Compensations $t).Count -eq 0) { $failures += "HR.Core compensating by the employee alone was not refused" }
    $t = $texts.Clone(); $t.Contracts = $t.Contracts -replace 'c\.TerminatedBySeparationId == m\.SeparationRecordId', 'c.Status == ContractStatus.Terminated'
    $planted++; if ((Test-Compensations $t).Count -eq 0) { $failures += "HR.Contracts restoring any terminated contract was not refused" }

    $planted++; if ((Test-CompensatedFlag @(@{ Path = "planted.cs"; Text = "class X { Task M() => c.Publish<ISeparationPartyCompleted>(new { a, b }); }" })).Count -eq 0) { $failures += "an acknowledgement without Compensated was not refused" }
    $planted++; if ((Test-OneCancelPath @(@{ Path = "src/Services/X/Controller.cs"; Text = "class X { Task M() => p.Publish<ICancelSeparationSaga>(new { a }); }" })).Count -eq 0) { $failures += "a second cancel path was not refused" }
    $planted++; if ((Test-OneCancelPath @(@{ Path = "src/Services/X/Other.cs"; Text = "class X { Task M() => events.CancelSeparationSagaAsync(id, r, ct); }" })).Count -eq 0) { $failures += "another caller of CancelSeparationSagaAsync was not refused" }

    $rules = Read-Text $paths.Rules
    $context = Read-Text $paths.Context
    $planted++; if ((Test-Compensating ($rules -replace '"Compensating" => SeparationStatus\.Compensating,', '') $context).Count -eq 0) { $failures += "LegacyStatus without Compensating was not refused" }
    $planted++; if ((Test-Compensating $rules ($context -replace ", 'Compensating'", '')).Count -eq 0) { $failures += "an open index without Compensating was not refused" }

    $settings = Read-Text $paths.ContractsSettings
    $status = Read-Text $paths.Status
    $step = Read-Text $paths.Step
    $planted++; if ((Test-Parties ($saga -replace 'ProcessParties\.Contracts,\s*ProcessParties\.Payroll', 'ProcessParties.Payroll') $settings $status $step).Count -eq 0) { $failures += "HR.Contracts missing from the code was not refused" }
    $planted++; if ((Test-Parties $saga ($settings -replace '"HR.Contracts",', '') $status $step).Count -eq 0) { $failures += "HR.Contracts missing from the settings was not refused" }
    $planted++; if ((Test-Parties $saga $settings ($status -replace 'Compensating\s*\}', "Compensating,`n    Planted`n}") $step).Count -eq 0) { $failures += "Compensating not last was not refused" }
    $planted++; if ((Test-Parties $saga $settings $status ($step -replace 'PendingRequestsClosed\s*\}', "PendingRequestsClosed,`n    Planted`n}")).Count -eq 0) { $failures += "PendingRequestsClosed not last was not refused" }

    $planted++; if ((Test-StepRetired @(@{ Path = "planted.cs"; Text = "class X { Task M() => p.Publish<ISeparationStepCompleted>(new { a }); }" })).Count -eq 0) { $failures += "a publish of ISeparationStepCompleted was not refused" }

    $planted++; if ((Test-Migrations @(@{ Dir = "src/Services/HRCore/HR.Core.Infrastructure/Migrations"; Name = "SEP063_Planted" })).Count -eq 0) { $failures += "a missing migration was not refused" }

    $planted++; if ((Test-Allowances ($class + "`nclass Y { private static Task WriteAsync() => Sql(""UPDATE \""SeparationRecords\"" SET x=1""); }") (Read-Text $paths.Fixture) $allowances).Count -eq 0) { $failures += "an unnamed SQL write was not refused" }

    Write-Host ("sep063-validate -SelfTest: {0} planted defects" -f $planted)
    if ($failures.Count -gt 0) {
        foreach ($f in $failures) { Write-Host "SELFTEST FAIL: $f" }
        exit 1
    }
    Write-Host "sep063-validate -SelfTest: every planted defect was refused"
}

$found = Invoke-All
if ($found.Count -gt 0) {
    foreach ($p in $found) { Write-Host "FAIL: $p" }
    Write-Host ("sep063-validate: FAIL ({0})" -f $found.Count)
    exit 1
}
Write-Host "sep063-validate: PASS"
