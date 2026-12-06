# PLAN-64 (P-14): the static checks of the final settlement of a separation.
#   1. AcSep64FinalSettlementTests is a required prodLike class in a group of its own with a stage job that runs it, marked
#      [RequiredAcceptance]; ac-ownership.json owns AC-SEP-64 for PLAN-64 with provesClaim; its months are in the payroll months
#      registry, on a stack the registry lists.
#   2. The old paths are gone: no EndOfServiceCalculation, CalculateEndOfServiceReal, CalculateEndOfServiceCommand,
#      MarkEosSettlementPaidCommand, no EndOfService/Create view or action; no "new EndOfServiceSettlement" outside the separation's
#      handler and the seeds.
#   3. The calculator holds no legal number: no numeric literal but 0, 1 and 100 (a percentage) in EndOfServiceCalculator.cs; the four
#      old end-of-service fields of a version are read only by the version's own content (its entity, hash, versioning, seed, pack
#      validator, field sources and the framework pages).
#   4. No AdvanceFinalRecovery is created; the run's loader excludes an installment a settlement took (SettledBySettlementId).
#   5. Paid is set only by SettlePaymentBatchHandler; the issuer has two callers (the posting and the settlement's payment request).
#   6. Every Interim rule of the packs cites an exception the STR-002 catalog holds; the parity tests of the packs, the seed and the
#      migration exist.
#   7. The two SEP064 migrations exist without a byte order mark; the data step lifts FORCE on each table it updates and puts it back.
#   8. No SQL write in AcSep64*.cs but the named allowances (P-10), and none in the shared fixture but its earlier ones.
# -SelfTest plants a defect for each check and expects each to be refused, then checks the repository.
# ASCII only, Windows PowerShell 5.1-compatible syntax; run with: pwsh -NoProfile -File scripts/sep064-validate.ps1 [-SelfTest]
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

function Remove-Strings([string]$text) {
    if ($null -eq $text) { return "" }
    return ($text -replace '(?s)\$?@?"(?:[^"\\]|\\.)*"', '""')
}

# The body of the first type or method named $name in $text: from its declaration to the closing brace at its indentation.
function Get-Block([string]$text, [string]$name) {
    if ($null -eq $text) { return "" }
    $m = [regex]::Match($text, "(?m)^(?<indent>[ ]*)(?:public|private|protected|internal)[^\r\n]*\b" + [regex]::Escape($name) + "\b")
    if (-not $m.Success) { return "" }
    $indent = $m.Groups["indent"].Value
    $end = [regex]::Match($text.Substring($m.Index), "(?m)^" + [regex]::Escape($indent) + "\}")
    if (-not $end.Success) { return $text.Substring($m.Index) }
    return $text.Substring($m.Index, $end.Index + $end.Length)
}

$class = "AcSep64FinalSettlementTests"
$paths = @{
    Class = "src/Tests/HRManagement.AcceptanceTests/AcSep64FinalSettlementTests.cs"
    Fixture = "src/Tests/HRManagement.AcceptanceTests/AcceptanceLeaverFixture.cs"
    Scope = "tests/acceptance/ci-scope.json"
    Ownership = "tests/acceptance/ac-ownership.json"
    Months = "testdata/acceptance/payroll-months.json"
    Calculator = "src/Services/Payroll/Payroll.Domain/Services/EndOfService/EndOfServiceCalculator.cs"
    Loader = "src/Services/Payroll/Payroll.Application/Services/PayrollPartitionInputLoader.cs"
    Batches = "src/Services/Payroll/Payroll.Application/Features/PayrollRuns/PaymentBatchHandlers.cs"
    Catalog = "docs/str-legal/control-catalog.json"
    Packs = "docs/syr/payroll-framework-packs"
    PackTests = "src/Tests/HRManagement.UnitTests/Sep064EosRulePackTests.cs"
    Data = "src/Services/Payroll/Payroll.Infrastructure/Migrations/Sep064SettlementGovernanceData.cs"
}

$migrations = @(
    @{ Dir = "src/Services/HRContracts/HR.Contracts.Infrastructure/Migrations"; Name = "SEP064_SeparationServiceSnapshot" },
    @{ Dir = "src/Services/Payroll/Payroll.Infrastructure/Migrations"; Name = "SEP064_SettlementGovernance" }
)

# The files allowed to create a settlement: the separation's handler and the seeds.
$settlementMakers = @("InboundEventHandlers.cs", "DemoPayrollSeeder.cs", "AcceptancePayrollSeeder.cs")
# The files allowed to read the four old end-of-service fields: the version's own content.
$oldFieldReaders = @("PayrollConfiguration.cs", "PayrollConfigurationHashService.cs", "PayrollConfigurationVersioning.cs", "PayrollRegimeSeed.cs",
    "PayrollFrameworkPackValidator.cs", "PayrollConfigurationFieldSource.cs", "PayrollFrameworkViewModels.cs", "PayrollFrameworkPackMapper.cs")
$oldFields = @("EosGratuityRateFirstPeriod", "EosGratuityFirstYearsThreshold", "EosGratuityRateAfterThreshold", "EosLeaveDailyDivisor")

# The named SQL allowances of the class (P-10): the methods allowed to write, each with its reason.
$allowances = @{
    "RuleKeyAllowanceAsync" = "AC-SEP-64g: the copy's rule taken out of the governing legacy version by a reversible change of its key (never a delete); publishing a rule-less version would govern every later date of every class on the stack"
    "UndoRuleKeyAllowanceAsync" = "AC-SEP-64g's clean-up: the rule's key put back, in finally"
    "InstallmentsDueAllowanceAsync" = "AC-SEP-64a/h (D6): the copy's advance installments' due dates moved back so the posted month applies some of them; no screen back-dates an advance (the installments are due from the approval day)"
}
$fixtureAllowances = @("ClassifyEmployeeRecordAsync")

function Test-Scope($scope, $ownership, $months, [string]$classText) {
    $problems = @()
    $entry = @($scope.prodLike | Where-Object { $_.class -eq $class })
    if ($entry.Count -ne 1) { return @("$class is not listed once in prodLike[]") }
    if ($entry[0].required -ne $true) { $problems += "$class is not required" }
    $group = [string]$entry[0].group
    $others = @($scope.prodLike | Where-Object { $_.group -eq $group -and $_.class -ne $class })
    if ($others.Count -gt 0) { $problems += "$class shares its group '$group' with $($others.Count) other class(es): it posts a month and runs nine separations, so it runs in a group of its own" }
    $jobs = @($scope.stageJobs | Where-Object { @($_.stages) -contains ("prodLike:" + $group) })
    if ($jobs.Count -ne 1) { $problems += "no stage job runs prodLike:$group" }
    if ($null -eq $classText -or $classText -notmatch '\[RequiredAcceptance\]') { $problems += "$class is not marked [RequiredAcceptance]" }
    $own = $ownership.acs."AC-SEP-64"
    if ($null -eq $own -or $own.ownerPlan -ne "PLAN-64" -or $own.provesClaim -ne $true) { $problems += "ac-ownership.json does not own AC-SEP-64 for PLAN-64 with provesClaim" }
    $month = @($months.entries | Where-Object { $_.owner -eq "AC-SEP-64" -and $_.class -eq $class })
    if ($month.Count -lt 1) { $problems += "the payroll months registry has no entry for AC-SEP-64" }
    foreach ($m in $month) {
        foreach ($stack in @($m.stacks)) {
            if (@($months.stacks) -notcontains $stack) { $problems += "AC-SEP-64's months are on the stack '$stack', which the registry does not list" }
        }
    }
    return $problems
}

function Get-ServiceSources {
    $files = Get-ChildItem -Path (Join-Path $root "src/Services") -Recurse -Include *.cs, *.cshtml |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin|Migrations)[\\/]' }
    return @($files | ForEach-Object { @{ Path = $_.FullName.Substring($root.Length + 1).Replace('\', '/'); Text = [System.IO.File]::ReadAllText($_.FullName) } })
}

function Test-OldPaths($sources) {
    $problems = @()
    foreach ($s in $sources) {
        $code = Remove-Comments $s.Text
        foreach ($name in @('\bEndOfServiceCalculation\b', '\bCalculateEndOfServiceReal\b', '\bCalculateEndOfServiceCommand\b', '\bMarkEosSettlementPaidCommand\b')) {
            if ($code -match $name) { $problems += "$($s.Path) still names $($name -replace '\\b', '')" }
        }
        if ($s.Path -match 'Views/EndOfService/Create\.cshtml$') { $problems += "$($s.Path): the typed settlement's form is back" }
        if ($s.Path -match 'EndOfServiceController\.cs$' -and $code -match 'public\s+(?:async\s+)?[A-Za-z<>]+\s+(Create|MarkPaid)\s*\(') { $problems += "$($s.Path): a Create or MarkPaid action is back" }
        $file = [System.IO.Path]::GetFileName($s.Path)
        if ($code -match 'new\s+EndOfServiceSettlement\s*(\{|\()' -and $settlementMakers -notcontains $file) { $problems += "$($s.Path) creates a settlement (only the separation's handler and the seeds do)" }
    }
    return $problems
}

function Test-Calculator([string]$calculator, $sources) {
    $problems = @()
    $code = Remove-Strings (Remove-Comments $calculator)
    foreach ($m in [regex]::Matches($code, '(?<![A-Za-z0-9_.])\d+(?:\.\d+)?[mMdDfFL]?(?![A-Za-z0-9_])')) {
        if (@("0", "1", "0m", "1m", "100m") -notcontains $m.Value) { $problems += "EndOfServiceCalculator.cs holds the literal $($m.Value) (a legal number belongs to the rule)" }
    }
    foreach ($s in $sources) {
        $file = [System.IO.Path]::GetFileName($s.Path)
        if ($oldFieldReaders -contains $file -or $s.Path -match 'Views/PayrollConfigurations/') { continue }
        $c = Remove-Comments $s.Text
        foreach ($f in $oldFields) {
            if ($c -match "\b$f\b") { $problems += "$($s.Path) reads the old field $f (only the version's own content does)" }
        }
    }
    return $problems
}

function Test-Ledger([string]$loader, $sources) {
    $problems = @()
    if ((Remove-Comments $loader) -notmatch 'SettledBySettlementId\s*==\s*null') { $problems += "the run's loader does not exclude SettledBySettlementId" }
    foreach ($s in $sources) {
        $c = Remove-Comments $s.Text
        if ($c -match 'DeductionType\s*=\s*"AdvanceFinalRecovery"') { $problems += "$($s.Path) creates an AdvanceFinalRecovery deduction" }
    }
    return $problems
}

function Test-Paid([string]$batches, $sources) {
    $problems = @()
    foreach ($s in $sources) {
        $c = Remove-Comments $s.Text
        $sets = [regex]::Matches($c, '\.Status\s*=\s*EosStatus\.Paid\b|MoveStage\([^)]*EosStatus\.Paid\)')
        if ($sets.Count -eq 0) { continue }
        $file = [System.IO.Path]::GetFileName($s.Path)
        if ($file -eq "DemoPayrollSeeder.cs") { continue }
        if ($file -ne "PaymentBatchHandlers.cs") { $problems += "$($s.Path) sets a settlement Paid (only SettlePaymentBatchHandler does)"; continue }
        $handler = Get-Block $c "SettlePaymentBatchHandler"
        $inHandler = [regex]::Matches($handler, '\.Status\s*=\s*EosStatus\.Paid\b|MoveStage\([^)]*EosStatus\.Paid\)').Count
        if ($inHandler -ne $sets.Count) { $problems += "PaymentBatchHandlers.cs sets Paid outside SettlePaymentBatchHandler" }
    }
    $callers = @()
    foreach ($s in $sources) {
        if ($s.Path -match 'PaymentBatchIssuer\.cs$') { continue }
        if ((Remove-Comments $s.Text) -match '\b[A-Za-z_]*[iI]ssuer\.IssueAsync\(') { $callers += [System.IO.Path]::GetFileName($s.Path) }
    }
    $callers = @($callers | Sort-Object -Unique)
    if ($callers.Count -ne 2) { $problems += "the issuer has $($callers.Count) caller file(s) ($($callers -join ', ')), not two (the posting and the settlement's payment request)" }
    return $problems
}

function Test-Packs($packs, $catalog, [string]$packTests) {
    $problems = @()
    $held = @($catalog.exceptions | ForEach-Object { $_.exceptionId })
    foreach ($p in $packs) {
        foreach ($r in @($p.Json.eosRules | Where-Object { $null -ne $_ })) {
            if ($r.legalStatus -eq "Interim" -and $held -notcontains [string]$r.interimExceptionId) {
                $problems += "$($p.Name): the rule $($r.regimeCode)/$($r.separationType) cites $($r.interimExceptionId), which the catalog does not hold"
            }
        }
    }
    if ($packTests -notmatch 'The_packs_the_seed_and_the_migration_hold_the_same_interim_rules' -or $packTests -notmatch 'Sep064SettlementGovernanceData\.InterimRules' -or $packTests -notmatch 'EosInterimRules\.For') {
        $problems += "the parity test of the packs, the seed and the migration is missing"
    }
    return $problems
}

function Get-Packs {
    $dir = Join-Path $root $paths.Packs
    return @(Get-ChildItem -Path $dir -Filter *.json | Where-Object { $_.Name -ne "schema.v1.json" } |
        ForEach-Object { @{ Name = $_.Name; Json = ([System.IO.File]::ReadAllText($_.FullName).TrimStart([char]0xFEFF) | ConvertFrom-Json) } })
}

function Test-Migrations($specs, [string]$data) {
    $problems = @()
    foreach ($spec in $specs) {
        $dir = Join-Path $root $spec.Dir
        $file = @(Get-ChildItem -Path $dir -Filter "*_$($spec.Name).cs" -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "*.Designer.cs" })
        if ($file.Count -ne 1) { $problems += "migration $($spec.Name) is missing (or there are $($file.Count))"; continue }
        foreach ($f in @($file[0].FullName, ($file[0].FullName -replace '\.cs$', '.Designer.cs'))) {
            if (-not (Test-Path $f)) { continue }
            $bytes = [System.IO.File]::ReadAllBytes($f)
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $problems += "$([System.IO.Path]::GetFileName($f)) has a byte order mark" }
        }
    }
    $code = Remove-Comments $data
    $tables = [regex]::Match($code, 'Tables\s*=\s*\[(?<t>[^\]]*)\]')
    $lifted = @()
    if ($tables.Success) { $lifted = @([regex]::Matches($tables.Groups["t"].Value, '"(?<n>[A-Za-z]+)"') | ForEach-Object { $_.Groups["n"].Value }) }
    if ($code -notmatch 'NO FORCE ROW LEVEL SECURITY' -or $code -notmatch "'ALTER TABLE \\""\{Tables\[i\]\}\\"" FORCE ROW LEVEL SECURITY'") { $problems += "the data step does not lift FORCE and put it back" }
    foreach ($written in ([regex]::Matches($code, 'UPDATE\s+\\"(?<t>[A-Za-z]+)\\"') | ForEach-Object { $_.Groups["t"].Value } | Select-Object -Unique)) {
        if ($lifted -notcontains $written) { $problems += "the data step updates $written without lifting FORCE on it" }
    }
    return $problems
}

function Test-Allowances([string]$classText, [string]$fixtureText, $allowed) {
    $problems = @()
    foreach ($pair in @(@{ Name = "AcSep64FinalSettlementTests.cs"; Text = $classText; Allowed = @($allowed.Keys) }, @{ Name = "AcceptanceLeaverFixture.cs"; Text = $fixtureText; Allowed = $fixtureAllowances })) {
        $code = Remove-Comments $pair.Text
        foreach ($m in [regex]::Matches($code, '(?i)"[^"\r\n]*\b(INSERT\s+INTO|UPDATE\s+\\?"|DELETE\s+FROM)')) {
            $before = $code.Substring(0, $m.Index)
            $method = [regex]::Matches($before, '(?m)^\s*(?:public|private|internal|protected)[^\r\n(]*\s(?<n>[A-Za-z0-9_]+)\(') | Select-Object -Last 1
            $name = if ($method) { $method.Groups["n"].Value } else { "?" }
            if ($pair.Allowed -notcontains $name) { $problems += "$($pair.Name): a SQL write in $name, which is no named allowance" }
        }
    }
    return $problems
}

function Invoke-All {
    $sources = Get-ServiceSources
    $problems = @()
    $problems += Test-Scope (Get-Json (Read-Text $paths.Scope)) (Get-Json (Read-Text $paths.Ownership)) (Get-Json (Read-Text $paths.Months)) (Read-Text $paths.Class)
    $problems += Test-OldPaths $sources
    $problems += Test-Calculator (Read-Text $paths.Calculator) $sources
    $problems += Test-Ledger (Read-Text $paths.Loader) $sources
    $problems += Test-Paid (Read-Text $paths.Batches) $sources
    $problems += Test-Packs (Get-Packs) (Get-Json (Read-Text $paths.Catalog)) (Read-Text $paths.PackTests)
    $problems += Test-Migrations $migrations (Read-Text $paths.Data)
    $problems += Test-Allowances (Read-Text $paths.Class) (Read-Text $paths.Fixture) $allowances
    return $problems
}

if ($SelfTest) {
    $failures = @()
    $planted = 0
    $scope = Get-Json (Read-Text $paths.Scope)
    $own = Get-Json (Read-Text $paths.Ownership)
    $months = Get-Json (Read-Text $paths.Months)
    $classText = Read-Text $paths.Class
    $copy = Get-Json (Read-Text $paths.Scope); ($copy.prodLike | Where-Object { $_.class -eq $class }).required = $false
    $planted++; if ((Test-Scope $copy $own $months $classText).Count -eq 0) { $failures += "a class not required was not refused" }
    $copy = Get-Json (Read-Text $paths.Scope); ($copy.prodLike | Where-Object { $_.class -eq $class }).group = "main"
    $planted++; if ((Test-Scope $copy $own $months $classText).Count -eq 0) { $failures += "a class in the main group was not refused" }
    $own2 = Get-Json (Read-Text $paths.Ownership); $own2.acs."AC-SEP-64".provesClaim = $false
    $planted++; if ((Test-Scope $scope $own2 $months $classText).Count -eq 0) { $failures += "AC-SEP-64 not proving its claim was not refused" }
    $planted++; if ((Test-Scope $scope $own $months ($classText -replace '\[RequiredAcceptance\]', '')).Count -eq 0) { $failures += "a class without [RequiredAcceptance] was not refused" }
    $months2 = Get-Json (Read-Text $paths.Months); $months2.entries = @($months2.entries | Where-Object { $_.owner -ne "AC-SEP-64" })
    $planted++; if ((Test-Scope $scope $own $months2 $classText).Count -eq 0) { $failures += "AC-SEP-64 without months was not refused" }

    $planted++; if ((Test-OldPaths @(@{ Path = "src/Services/Payroll/X.cs"; Text = "class X { void M() => m.Send(new MarkEosSettlementPaidCommand(id)); }" })).Count -eq 0) { $failures += "MarkEosSettlementPaidCommand back was not refused" }
    $planted++; if ((Test-OldPaths @(@{ Path = "src/Services/Payroll/Payroll.Web/Views/EndOfService/Create.cshtml"; Text = "<form></form>" })).Count -eq 0) { $failures += "the Create view back was not refused" }
    $planted++; if ((Test-OldPaths @(@{ Path = "src/Services/Payroll/Payroll.Web/Controllers/EosX.cs"; Text = "class X { void M() { var s = new EndOfServiceSettlement { NetSettlement = 5 }; } }" })).Count -eq 0) { $failures += "a settlement made outside the handler was not refused" }

    $calc = Read-Text $paths.Calculator
    $planted++; if ((Test-Calculator ($calc -replace 'var order = 0;', 'var order = 0; var gratuity = 0.5m * 30;') @()).Count -eq 0) { $failures += "a legal number in the calculator was not refused" }
    $planted++; if ((Test-Calculator $calc @(@{ Path = "src/Services/Payroll/Engine.cs"; Text = "class X { decimal M(PayrollConfiguration c) => c.EosGratuityRateFirstPeriod; }" })).Count -eq 0) { $failures += "a reader of an old field was not refused" }

    $loader = Read-Text $paths.Loader
    $planted++; if ((Test-Ledger ($loader -replace 'SettledBySettlementId\s*==\s*null', 'true') @()).Count -eq 0) { $failures += "a loader that takes a settled installment was not refused" }
    $planted++; if ((Test-Ledger $loader @(@{ Path = "src/Services/Payroll/X.cs"; Text = "class X { object M() => new DeductionRecord { DeductionType = ""AdvanceFinalRecovery"" }; }" })).Count -eq 0) { $failures += "an AdvanceFinalRecovery created was not refused" }

    $batches = Read-Text $paths.Batches
    $planted++; if ((Test-Paid $batches @(@{ Path = "src/Services/Payroll/Payroll.Web/Controllers/X.cs"; Text = "class X { void M(EndOfServiceSettlement s) { s.Status = EosStatus.Paid; } }" })).Count -eq 0) { $failures += "Paid set outside the settle handler was not refused" }
    $planted++; if ((Test-Paid $batches @(@{ Path = "src/Services/Payroll/A.cs"; Text = "class A { Task M() => issuer.IssueAsync(run, ct); }" })).Count -eq 0) { $failures += "an issuer with one caller was not refused" }

    $catalog = Get-Json (Read-Text $paths.Catalog)
    $packTests = Read-Text $paths.PackTests
    $bad = @(@{ Name = "planted.json"; Json = ('{"eosRules":[{"regimeCode":"law50","separationType":"*","legalStatus":"Interim","interimExceptionId":"EX-STR2-PLANTED"}]}' | ConvertFrom-Json) })
    $planted++; if ((Test-Packs $bad $catalog $packTests).Count -eq 0) { $failures += "a rule citing an unknown exception was not refused" }
    $planted++; if ((Test-Packs @() $catalog ($packTests -replace 'The_packs_the_seed_and_the_migration_hold_the_same_interim_rules', 'Planted')).Count -eq 0) { $failures += "a missing parity test was not refused" }

    $data = Read-Text $paths.Data
    $planted++; if ((Test-Migrations @(@{ Dir = "src/Services/Payroll/Payroll.Infrastructure/Migrations"; Name = "SEP064_Planted" }) $data).Count -eq 0) { $failures += "a missing migration was not refused" }
    $planted++; if ((Test-Migrations @() ($data -replace '"DeductionRecords"\]', ']')).Count -eq 0) { $failures += "an update without lifting FORCE was not refused" }

    $planted++; if ((Test-Allowances ($classText + "`nclass Y { private static Task WriteAsync() => Sql(""UPDATE \""EndOfServiceSettlements\"" SET x=1""); }") (Read-Text $paths.Fixture) $allowances).Count -eq 0) { $failures += "an unnamed SQL write was not refused" }

    Write-Host ("sep064-validate -SelfTest: {0} planted defects" -f $planted)
    if ($failures.Count -gt 0) {
        foreach ($f in $failures) { Write-Host "SELFTEST FAIL: $f" }
        exit 1
    }
    Write-Host "sep064-validate -SelfTest: every planted defect was refused"
}

$found = Invoke-All
if ($found.Count -gt 0) {
    foreach ($p in $found) { Write-Host "FAIL: $p" }
    Write-Host ("sep064-validate: FAIL ({0})" -f $found.Count)
    exit 1
}
Write-Host "sep064-validate: PASS"
