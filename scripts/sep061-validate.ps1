# PLAN-61 (P-14): the static checks of one catalog of separation types per regime, and one entry to ending a service.
#   1. AcSep61LegalTypesSingleEntryTests is a required prodLike class of the group main, marked [RequiredAcceptance], and
#      ac-ownership.json owns AC-SEP-61 for PLAN-61 with provesClaim.
#   2. The legal pack's separation_rules are v2 for every regime: every type has its code and its six fields (notice_days, approval,
#      evidence, legal_source_id, article, status); no article is filled while its source has no certified text in
#      legislation-register.json (or has no source); and D-SEP-1's values hold (the types, the notice, the approval, the evidence, the
#      source, ApprovedInterim).
#   3. No call of TryChangeStatus is without a StatusChangeSource.
#   4. HandleDisciplinaryActionHandler writes no pay profile (no IsActive or EffectiveTo assignment).
#   5. LegalCasesController.Close publishes nothing.
#   6. The two SEP061 migrations exist, without a byte order mark; the data one lifts FORCE and puts it back on each table it touches.
#   7. No SQL write in AcSep61*.cs or AcceptanceLeaverFixture.cs but the named allowances, each once: the fixture's two
#      (AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync, AcceptancePayrollRegime.ClassifyEmployeeRecordAsync) and the
#      class's two (AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync before AC-SEP-61e's calculation,
#      AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync for AC-SEP-61h).
#   8. Separation:LegalCatalog:AllowPendingLegalReview is false in HR.Contracts.Web/appsettings.json.
# -SelfTest plants a defect for each check and expects each to be refused, then checks the repository.
# ASCII only, Windows PowerShell 5.1-compatible syntax; run with: pwsh -NoProfile -File scripts/sep061-validate.ps1 [-SelfTest]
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
    Class = "src/Tests/HRManagement.AcceptanceTests/AcSep61LegalTypesSingleEntryTests.cs"
    Fixture = "src/Tests/HRManagement.AcceptanceTests/AcceptanceLeaverFixture.cs"
    Acceptance = "src/Tests/HRManagement.AcceptanceTests"
    Scope = "tests/acceptance/ci-scope.json"
    Ownership = "tests/acceptance/ac-ownership.json"
    Pack = "docs/syr/service-regimes.json"
    Register = "docs/syr/legislation-register.json"
    Services = "src/Services"
    Shared = "src/Shared"
    PayrollHandlers = "src/Services/Payroll/Payroll.Application/Features/InboundEvents/InboundEventHandlers.cs"
    Compliance = "src/Services/Compliance/Compliance.Web/Controllers/ComplianceExtendedControllers.cs"
    Migrations = "src/Services/HRContracts/HR.Contracts.Infrastructure/Migrations"
    Settings = "src/Services/HRContracts/HR.Contracts.Web/appsettings.json"
}

# D-SEP-1: the types of every regime, law53's contract_end, the resignation's notice, the sources.
$commonTypes = @("resignation", "retirement", "termination", "medical", "disciplinary", "judicial", "death")
$expected = @{
    "law50" = @{ Types = $commonTypes; Notice = 30; Source = "SYR-LAW-50-2004" }
    "law53" = @{ Types = $commonTypes + @("contract_end"); Notice = 30; Source = "SYR-LAW-53-2021" }
    "special_banking" = @{ Types = $commonTypes; Notice = 30; Source = $null }
    "special_judiciary" = @{ Types = $commonTypes; Notice = 60; Source = $null }
}
$evidenceOf = @{
    "resignation" = "resignation_letter"; "disciplinary" = "decision_ref"; "judicial" = "judgment_ref"; "medical" = "medical_report_ref"
    "death" = "death_certificate"; "retirement" = $null; "termination" = $null; "contract_end" = $null
}
$typeFields = @("code", "notice_days", "approval", "evidence", "legal_source_id", "article", "status")

# 1. the class, its group and its owner
function Test-Scope($scope, $ownership, [string]$classText) {
    $problems = @()
    if ($null -eq $scope) { return @("ci-scope.json is missing") }
    $entry = @($scope.prodLike | Where-Object { $_.class -eq "AcSep61LegalTypesSingleEntryTests" })
    if ($entry.Count -ne 1 -or -not $entry[0].required -or $entry[0].group -ne "main") {
        $problems += "AcSep61LegalTypesSingleEntryTests is not a required prodLike class of the group main"
    }
    $owned = if ($null -eq $ownership) { $null } else { $ownership.acs."AC-SEP-61" }
    if ($null -eq $owned -or $owned.ownerPlan -ne "PLAN-61" -or -not $owned.provesClaim) {
        $problems += "ac-ownership.json does not own AC-SEP-61 for PLAN-61 with provesClaim"
    }
    if ($null -eq $classText -or (Remove-Comments $classText) -notmatch '\[RequiredAcceptance\]\s*(\r?\n\s*)*public\s+class\s+AcSep61LegalTypesSingleEntryTests') {
        $problems += "AcSep61LegalTypesSingleEntryTests is not marked [RequiredAcceptance]"
    }
    return $problems
}

# 2. the pack
function Test-Pack($pack, $register) {
    $problems = @()
    if ($null -eq $pack) { return @("service-regimes.json is missing") }
    $certified = @{}
    foreach ($law in @($register.register)) {
        if ($null -eq $law -or -not $law.legalSourceId) { continue }
        $certified[[string]$law.legalSourceId] = ($law.certifiedTextHash -and [string]$law.certifiedTextHash -notlike "PLACEHOLDER*")
    }
    foreach ($source in @("SYR-LAW-50-2004", "SYR-LAW-53-2021")) {
        if (-not $certified.ContainsKey($source)) { $problems += "legislation-register.json has no $source" }
    }
    $rules = @($pack.separation_rules)
    foreach ($regime in $expected.Keys) {
        $rule = @($rules | Where-Object { $_.regime -eq $regime })
        if ($rule.Count -ne 1) { $problems += "separation_rules has no single entry for $regime"; continue }
        $types = @($rule[0].types)
        if ($types.Count -eq 0) { $problems += "$regime is not v2 (no types[])"; continue }
        if ($null -ne $rule[0].allowed_types) { $problems += "$regime still carries v1's allowed_types in the shipped pack" }
        $codes = @($types | ForEach-Object { [string]$_.code }) | Sort-Object
        $want = @($expected[$regime].Types) | Sort-Object
        if (($codes -join ",") -ne ($want -join ",")) { $problems += "$regime's types are [$($codes -join ',')], not D-SEP-1's [$($want -join ',')]" }
        foreach ($type in $types) {
            $names = @($type.PSObject.Properties | ForEach-Object { $_.Name })
            foreach ($field in $typeFields) {
                if ($names -notcontains $field) { $problems += "$regime/$($type.code) has no field $field" }
            }
            $code = [string]$type.code
            $notice = if ($code -eq "resignation") { $expected[$regime].Notice } else { 0 }
            if ([int]$type.notice_days -ne $notice) { $problems += "$regime/$code's notice is $($type.notice_days), not $notice" }
            $approval = if ($code -in @("disciplinary", "judicial")) { "sensitive" } else { "standard" }
            if ([string]$type.approval -ne $approval) { $problems += "$regime/$code's approval is $($type.approval), not $approval" }
            if ($evidenceOf.ContainsKey($code) -and [string]$type.evidence -ne [string]$evidenceOf[$code]) { $problems += "$regime/$code's evidence is '$($type.evidence)', not '$($evidenceOf[$code])'" }
            if ([string]$type.legal_source_id -ne [string]$expected[$regime].Source) { $problems += "$regime/$code's source is '$($type.legal_source_id)', not '$($expected[$regime].Source)'" }
            if ([string]$type.status -ne "ApprovedInterim") { $problems += "$regime/$code's status is $($type.status), not ApprovedInterim" }
            $source = [string]$type.legal_source_id
            $hasText = $source -and $certified.ContainsKey($source) -and $certified[$source]
            if ($null -ne $type.article -and [string]$type.article -ne "" -and -not $hasText) {
                $problems += "$regime/$code names an article ($($type.article)) while its source has no certified text: no article is invented"
            }
        }
    }
    return $problems
}

# 3. TryChangeStatus's callers
function Get-Calls([string]$code, [string]$name) {
    $calls = @()
    $index = 0
    while (($index = $code.IndexOf("$name(", $index)) -ge 0) {
        $start = $index + $name.Length
        $depth = 0
        $end = $start
        for ($i = $start; $i -lt $code.Length; $i++) {
            if ($code[$i] -eq '(') { $depth++ } elseif ($code[$i] -eq ')') { $depth--; if ($depth -eq 0) { $end = $i; break } }
        }
        $calls += $code.Substring($start, $end - $start + 1)
        $index = $end
    }
    return $calls
}

function Test-StatusSources($sources) {
    $problems = @()
    foreach ($source in $sources) {
        $code = Remove-Comments $source.Text
        foreach ($call in (Get-Calls $code "TryChangeStatus")) {
            if ($call -match '^\(\s*Employee\s+employee') { continue }   # the definition
            if ($call -notmatch 'StatusChangeSource\.\w+') { $problems += "$($source.Path): TryChangeStatus without a StatusChangeSource: TryChangeStatus$($call -replace '\s+', ' ')" }
        }
    }
    return $problems
}

# 4. Payroll's disciplinary handler
function Test-PayrollHandler([string]$text) {
    if ($null -eq $text) { return @("InboundEventHandlers.cs is missing") }
    $code = Remove-Comments $text
    $match = [regex]::Match($code, '(?s)class\s+HandleDisciplinaryActionHandler\b.*?(?=\r?\n(public|internal)\s+(sealed\s+)?(class|record)\s)')
    if (-not $match.Success) { return @("HandleDisciplinaryActionHandler is missing") }
    if ($match.Value -match '\.(IsActive|EffectiveTo)\s*=[^=]') { return @("HandleDisciplinaryActionHandler writes a pay profile ($($Matches[0]))") }
    return @()
}

# 5. the case's close
function Test-Close([string]$text) {
    if ($null -eq $text) { return @("ComplianceExtendedControllers.cs is missing") }
    $code = Remove-Comments $text
    $match = [regex]::Match($code, '(?s)public\s+async\s+Task<IActionResult>\s+Close\s*\(\s*Guid\s+id\s*\)\s*\{.*?\r?\n    \}')
    if (-not $match.Success) { return @("LegalCasesController.Close is missing") }
    if ($match.Value -match 'Publish|Send\s*\(') { return @("LegalCasesController.Close publishes a message") }
    return @()
}

# 6. the migrations
function Test-Migrations([string]$dir) {
    $problems = @()
    $full = Join-Path $root $dir
    foreach ($name in @("SEP061_SeparationSourceAndEvidence", "SEP061_CancelEmptyEmployeeSeparations")) {
        $file = @(Get-ChildItem -Path $full -Filter "*_$name.cs" -ErrorAction SilentlyContinue)
        if ($file.Count -ne 1) { $problems += "migration $name is missing"; continue }
        $bytes = [System.IO.File]::ReadAllBytes($file[0].FullName)
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $problems += "migration $name carries a byte order mark" }
    }
    $data = @(Get-ChildItem -Path $full -Filter "*_SEP061_CancelEmptyEmployeeSeparations.cs" -ErrorAction SilentlyContinue)
    if ($data.Count -eq 1) {
        $problems += Test-ForceText ([System.IO.File]::ReadAllText($data[0].FullName))
    }
    return $problems
}

function Test-ForceText([string]$text) {
    $problems = @()
    foreach ($table in @("SeparationRecords", "ServiceTransactions", "ServiceTransactionStateHistories")) {
        $q = [regex]::Escape('"' + $table + '"')
        if ($text -notmatch ("ALTER TABLE " + $q + " NO FORCE ROW LEVEL SECURITY")) { $problems += "the cleanup does not lift FORCE on $table" }
        if ($text -notmatch ("ALTER TABLE " + $q + " FORCE ROW LEVEL SECURITY")) { $problems += "the cleanup does not put FORCE back on $table" }
    }
    return $problems
}

# 7. SQL writes and the named allowances
$sqlWritingHelpers = '\b(AcceptancePayrollRegime\.\w+|AcceptanceLegacyDeactivation\.\w+|InsertAssetAsync|Pol047Pg\.ExecAsync)\s*\('
$allowances = @{
    "AcceptanceLeaverFixture.cs" = @("AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(", "AcceptancePayrollRegime.ClassifyEmployeeRecordAsync(")
    "AcSep61LegalTypesSingleEntryTests.cs" = @("AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(", "AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync(")
}

function Get-AcceptanceSources {
    $dir = Join-Path $root $paths.Acceptance
    return @(Get-ChildItem -Path $dir -File -Filter "*.cs" | Where-Object { $_.Name -like "AcSep61*" -or $_.Name -eq "AcceptanceLeaverFixture.cs" } | ForEach-Object {
        @{ Path = $_.Name; Text = [System.IO.File]::ReadAllText($_.FullName) }
    })
}

function Test-NoSqlWrite($sources) {
    $problems = @()
    if (@($sources).Count -lt 2) { $problems += "the AC-SEP-61 class or the leaver fixture is missing" }
    foreach ($source in $sources) {
        $code = Remove-Comments $source.Text
        if ($code -cmatch '\b(UPDATE\s+\\?"?\w|INSERT\s+INTO|DELETE\s+FROM|TRUNCATE\b)') { $problems += "$($source.Path) writes SQL: $($Matches[0])" }
        $allowed = @()
        $file = Split-Path -Leaf $source.Path
        if ($allowances.ContainsKey($file)) { $allowed = $allowances[$file] }
        $counts = @{}
        foreach ($call in [regex]::Matches($code, $sqlWritingHelpers)) {
            $name = $call.Value -replace '\s+', ''
            if ($allowed -contains $name) { $counts[$name] = 1 + [int]$counts[$name]; continue }
            $problems += "$($source.Path) calls a helper that writes SQL: $($call.Value)"
        }
        foreach ($name in $counts.Keys) {
            if ($counts[$name] -gt 1) { $problems += "$($source.Path) calls $name more than once (each named allowance once)" }
        }
    }
    return $problems
}

# 8. the setting
function Test-Setting([string]$text) {
    $settings = Get-Json $text
    if ($null -eq $settings) { return @("HR.Contracts.Web/appsettings.json is missing") }
    $value = $settings.Separation.LegalCatalog.AllowPendingLegalReview
    if ($value -ne $false) { return @("Separation:LegalCatalog:AllowPendingLegalReview is not false in appsettings.json (it is '$value')") }
    return @()
}

function Get-CodeSources {
    $files = @()
    foreach ($dir in @($paths.Services, $paths.Shared)) {
        $files += @(Get-ChildItem -Path (Join-Path $root $dir) -Recurse -File -Filter "*.cs" | Where-Object {
            $_.FullName -notmatch '[\\/](obj|bin|Migrations)[\\/]' })
    }
    return @($files | ForEach-Object { @{ Path = $_.FullName.Substring($root.Length + 1); Text = [System.IO.File]::ReadAllText($_.FullName) } })
}

function Invoke-All {
    $problems = @()
    $problems += Test-Scope (Get-Json (Read-Text $paths.Scope)) (Get-Json (Read-Text $paths.Ownership)) (Read-Text $paths.Class)
    $problems += Test-Pack (Get-Json (Read-Text $paths.Pack)) (Get-Json (Read-Text $paths.Register))
    $problems += Test-StatusSources (@(Get-CodeSources | Where-Object { $_.Text -match 'TryChangeStatus\(' }))
    $problems += Test-PayrollHandler (Read-Text $paths.PayrollHandlers)
    $problems += Test-Close (Read-Text $paths.Compliance)
    $problems += Test-Migrations $paths.Migrations
    $problems += Test-NoSqlWrite (Get-AcceptanceSources)
    $problems += Test-Setting (Read-Text $paths.Settings)
    return $problems
}

if ($SelfTest) {
    $failures = @()
    $planted = 0

    # 1.
    $scope = Get-Json (Read-Text $paths.Scope); $own = Get-Json (Read-Text $paths.Ownership); $class = Read-Text $paths.Class
    $copy = Get-Json (Read-Text $paths.Scope); foreach ($e in $copy.prodLike) { if ($e.class -eq "AcSep61LegalTypesSingleEntryTests") { $e.required = $false } }
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class not required was not refused" }
    $copy = Get-Json (Read-Text $paths.Scope); foreach ($e in $copy.prodLike) { if ($e.class -eq "AcSep61LegalTypesSingleEntryTests") { $e.group = "isolated" } }
    $planted++; if ((Test-Scope $copy $own $class).Count -eq 0) { $failures += "a class in another group was not refused" }
    $own2 = Get-Json (Read-Text $paths.Ownership); $own2.acs."AC-SEP-61".provesClaim = $false
    $planted++; if ((Test-Scope $scope $own2 $class).Count -eq 0) { $failures += "AC-SEP-61 not proving its claim was not refused" }
    $planted++; if ((Test-Scope $scope $own ($class -replace '\[RequiredAcceptance\]', '')).Count -eq 0) { $failures += "a class without [RequiredAcceptance] was not refused" }

    # 2.
    $register = Get-Json (Read-Text $paths.Register)
    $pack = Get-Json (Read-Text $paths.Pack); ($pack.separation_rules | Where-Object { $_.regime -eq "law50" }).types[0].article = "Article 99"
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "an invented article was not refused" }
    $pack = Get-Json (Read-Text $paths.Pack); $law50 = $pack.separation_rules | Where-Object { $_.regime -eq "law50" }; $law50.types = @($law50.types | Where-Object { $_.code -ne "death" })
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "a missing death type was not refused" }
    $pack = Get-Json (Read-Text $paths.Pack); ($pack.separation_rules | Where-Object { $_.regime -eq "law50" }).types[0].status = "Certified"
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "a rule marked Certified was not refused" }
    $pack = Get-Json (Read-Text $paths.Pack); $law53 = $pack.separation_rules | Where-Object { $_.regime -eq "law53" }; ($law53.types | Where-Object { $_.code -eq "resignation" }).notice_days = 10
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "a wrong notice was not refused" }
    $pack = Get-Json (Read-Text $paths.Pack); $t = ($pack.separation_rules | Where-Object { $_.regime -eq "special_judiciary" }).types[0]; $t.PSObject.Properties.Remove("evidence")
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "a type without its evidence field was not refused" }
    $pack = Get-Json (Read-Text $paths.Pack); $b = $pack.separation_rules | Where-Object { $_.regime -eq "special_banking" }; $b.PSObject.Properties.Remove("types"); $b | Add-Member -NotePropertyName allowed_types -NotePropertyValue @("resignation")
    $planted++; if ((Test-Pack $pack $register).Count -eq 0) { $failures += "a v1 regime in the shipped pack was not refused" }

    # 3.
    $planted++; if ((Test-StatusSources @(@{ Path = "planted.cs"; Text = "class X { void M() { EmployeeLifecycleService.TryChangeStatus(e, EmploymentStatus.Retired, ""r"", null, h); } }" })).Count -eq 0) { $failures += "a call without a source was not refused" }
    $planted++; if ((Test-StatusSources @(@{ Path = "planted.cs"; Text = "class X { void M() { EmployeeLifecycleService.TryChangeStatus(e, s, ""r"", null, h, StatusChangeSource.Medical); } }" })).Count -ne 0) { $failures += "a call with its source was refused" }

    # 4.
    $handlers = Read-Text $paths.PayrollHandlers
    $planted++; if ((Test-PayrollHandler ($handlers -replace '(var marker = \$"DisciplinaryAction-\{request\.ActionId\}";)', '$1 if (profile is not null) { profile.IsActive = false; }')).Count -eq 0) { $failures += "a deactivation in the disciplinary handler was not refused" }

    # 5.
    $compliance = Read-Text $paths.Compliance
    $planted++; if ((Test-Close ($compliance -replace '(model\.Status = CaseStatus\.Closed;)', '$1 await publish.Publish<ILegalJudgmentIssued>(new { });')).Count -eq 0) { $failures += "a publication in the close was not refused" }

    # 6.
    $dataMigration = @(Get-ChildItem -Path (Join-Path $root $paths.Migrations) -Filter "*_SEP061_CancelEmptyEmployeeSeparations.cs")[0]
    $text = [System.IO.File]::ReadAllText($dataMigration.FullName)
    $planted++; if ((Test-ForceText ($text -replace 'IF force_records THEN EXECUTE ''ALTER TABLE "SeparationRecords" FORCE ROW LEVEL SECURITY''; END IF;', '')).Count -eq 0) { $failures += "FORCE left lifted was not refused" }
    $planted++; if ((Test-ForceText ($text -replace 'NO FORCE ROW LEVEL SECURITY', 'ENABLE ROW LEVEL SECURITY')).Count -eq 0) { $failures += "FORCE never lifted was not refused" }
    $planted++; if ((Test-Migrations "src/Services/HRContracts/HR.Contracts.Domain").Count -eq 0) { $failures += "missing migrations were not refused" }

    # 7.
    $sources = Get-AcceptanceSources
    foreach ($sql in @('var q = "UPDATE \"SeparationRecords\" SET \"Status\" = 1";', 'var q = "INSERT INTO x VALUES (1)";', 'var q = "DELETE FROM x";')) {
        $copy = @($sources | ForEach-Object { if ($_.Path -like "AcSep61*") { @{ Path = $_.Path; Text = $_.Text + "`nclass Planted { void M() { $sql } }" } } else { $_ } })
        $planted++; if ((Test-NoSqlWrite $copy).Count -eq 0) { $failures += "a SQL write in the class was not refused: $sql" }
    }
    $copy = @($sources | ForEach-Object { if ($_.Path -like "AcSep61*") { @{ Path = $_.Path; Text = $_.Text + "`nclass Planted { async Task M() { await AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync(t, e, a); } }" } } else { $_ } })
    $planted++; if ((Test-NoSqlWrite $copy).Count -eq 0) { $failures += "a second legacy deactivation in the class was not refused" }
    $copy = @($sources | ForEach-Object { if ($_.Path -like "AcSep61*") { @{ Path = $_.Path; Text = $_.Text + "`nclass Planted { async Task M() { await AcceptancePayrollRegime.ClassifyEmployeeRecordAsync(t, e, r); } }" } } else { $_ } })
    $planted++; if ((Test-NoSqlWrite $copy).Count -eq 0) { $failures += "the fixture's law53 allowance called from the class was not refused" }
    $copy = @($sources | ForEach-Object { if ($_.Path -eq "AcceptanceLeaverFixture.cs") { @{ Path = $_.Path; Text = $_.Text + "`nclass Planted { async Task M() { await AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync(t, e, a); } }" } } else { $_ } })
    $planted++; if ((Test-NoSqlWrite $copy).Count -eq 0) { $failures += "the class's allowance called from the fixture was not refused" }
    $copy = @($sources | ForEach-Object { if ($_.Path -like "AcSep61*") { @{ Path = $_.Path; Text = $_.Text + "`n// UPDATE nothing: a comment" } } else { $_ } })
    $planted++; if ((Test-NoSqlWrite $copy).Count -ne 0) { $failures += "a comment was taken for a SQL write" }

    # 8.
    $settings = Read-Text $paths.Settings
    $planted++; if ((Test-Setting ($settings -replace '"AllowPendingLegalReview":\s*false', '"AllowPendingLegalReview":  true')).Count -eq 0) { $failures += "AllowPendingLegalReview true was not refused" }

    $repository = Invoke-All
    if ($repository.Count -gt 0) { $failures += $repository | ForEach-Object { "repository: $_" } }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Host "[FAIL] $_" }
        Write-Host "[FAIL] sep061-validate self-test"
        exit 1
    }
    Write-Host "[PASS] sep061-validate self-test: $planted planted defects refused, the repository passes"
    exit 0
}

$problems = Invoke-All
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "[FAIL] $_" }
    Write-Host "[FAIL] sep061-validate: $($problems.Count) problem(s)"
    exit 1
}
Write-Host "[PASS] sep061-validate: AC-SEP-61 is a required prodLike class of main and owned; the pack is v2 with D-SEP-1's values and no invented article; every TryChangeStatus names its source; Payroll's disciplinary handler writes no profile; the case's close publishes nothing; the SEP061 migrations exist without a BOM and the cleanup lifts and restores FORCE; the class and the fixture write SQL only through their four named allowances; AllowPendingLegalReview is false"
exit 0
