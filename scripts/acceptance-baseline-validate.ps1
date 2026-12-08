#Requires -Version 5.1
# PLAN-41 (G-QA-08): checks an acceptance summary against the rules. Exit 1 lists every failure.
#   default     the run's own summary, inside the Acceptance job: every AC has an owner, nothing is counted as proven against
#               the rules, no Pass with an incomplete contract, and summary.json agrees with the evidence folders.
#   -Committed  the committed summary (P-4): also generated in CI, by a run of this repository, and fresh against -Head.
param(
    [string]$RepoRoot = "",
    [string]$EvidenceDir = "acceptance-evidence",
    [string]$Ownership = "tests/acceptance/ac-ownership.json",
    # PLAN-66 (S3): the scope whose rule may leave classes out of a run.
    [string]$Scope = "tests/acceptance/ci-scope.json",
    [string]$Head = "HEAD",
    # A fixed code tree (tests); by default the tree of -Head.
    [string]$CodeTree = "",
    [int]$MaxAgeDays = 30,
    [switch]$Committed,
    # -Committed: the repository the run must belong to. The default comes from GITHUB_REPOSITORY, then the origin remote.
    [string]$Repository = "",
    # Tests only: skip the GitHub call that proves the run exists (the fixtures carry a made-up run id).
    [switch]$SkipRunLookup,
    # Tests only: a JSON file that stands for GitHub's answers about the run (PLAN-68): { "run": { repository: { full_name }, conclusion, event,
    # head_branch, head_sha }, "jobs": [ { name, conclusion } ], "onMain": true|false, "annotations": [ "..." ], "annotationsError": "..." (optional:
    # the annotations call failed) }.
    [string]$RunRecord = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
. (Join-Path (Join-Path $RepoRoot "scripts") "acceptance-evidence-lib.ps1")
. (Join-Path (Join-Path (Join-Path $RepoRoot "scripts") "ci") "acceptance-stage-lib.ps1")

# PLAN-68 (D-68-1): what makes a manual or nightly run evidence of record. Each refusal names its cause.
function Test-AcceptanceInputsEmpty($Inputs) {
    if ($null -eq $Inputs) { return $true }
    foreach ($name in @("classes", "simulate_missing")) {
        if (-not [string]::IsNullOrWhiteSpace([string](Get-AcceptanceProperty $Inputs $name))) { return $false }
    }
    return $true
}

function Get-RunScopeProblems([string]$RunId, [string]$Event, [string]$Ref, $Inputs, [string]$Where) {
    $kind = if ($Event -eq "schedule") { "a nightly run" } else { "a manual run" }
    $problems = @()
    if ($Ref -ne "refs/heads/main") {
        $shown = if ([string]::IsNullOrWhiteSpace($Ref)) { "no ref" } else { $Ref }
        $problems += "Run ${RunId}: $kind on $shown, not on main ($Where)."
    }
    if (-not (Test-AcceptanceInputsEmpty $Inputs)) {
        $problems += ("Run ${RunId}: a narrowed manual run (classes '{0}', simulate_missing '{1}') ({2})." -f `
            [string](Get-AcceptanceProperty $Inputs "classes"), [string](Get-AcceptanceProperty $Inputs "simulate_missing"), $Where)
    }
    return $problems
}

function Get-OnlineRunProblems([string]$RunId, [string]$SummaryEvent, [string]$SummaryRef) {
    $problems = @()
    if ([string]::IsNullOrWhiteSpace($Repository)) { $script:Repository = [string]$env:GITHUB_REPOSITORY }
    if ([string]::IsNullOrWhiteSpace($Repository)) {
        $origin = & git -C $RepoRoot remote get-url origin
        if ($origin -match 'github\.com[:/](.+?)(\.git)?$') { $script:Repository = $Matches[1] }
    }
    $record = $null
    if (-not [string]::IsNullOrWhiteSpace($RunRecord)) { $record = Read-AcceptanceJson -Path $RunRecord }
    if ($null -ne $record) { $run = $record.run }
    else {
        $raw = & gh api "repos/$Repository/actions/runs/$RunId" 2>$null
        $run = if ($LASTEXITCODE -eq 0 -and $raw) { ($raw -join "`n") | ConvertFrom-Json } else { $null }
    }
    if ($null -eq $run -or [string]$run.repository.full_name -ne $Repository) { return @("Run $RunId does not belong to $Repository.") }

    # P-3: the evidence of record comes from a green run.
    if ([string]$run.conclusion -ne "success") { $problems += "Run $RunId concluded '$($run.conclusion)'; the evidence of record comes from a green run." }
    $event = [string]$run.event
    if (-not [string]::IsNullOrWhiteSpace($SummaryEvent) -and $SummaryEvent -ne $event) {
        $problems += "Run ${RunId}: the summary says '$SummaryEvent', the run is a '$event' run."
    }
    if ($event -in @("pull_request", "push")) { return $problems }
    if ($event -notin @("workflow_dispatch", "schedule")) {
        return $problems + "Run $RunId is a '$event' run; the evidence of record comes from a pull request, a push, or a full manual or nightly run on main."
    }

    $kind = if ($event -eq "schedule") { "a nightly run" } else { "a manual run" }
    if ([string]$run.head_branch -ne "main") { $problems += "Run ${RunId}: $kind on $($run.head_branch), not on main." }
    elseif ($SummaryRef -ne "refs/heads/main") { $problems += "Run ${RunId}: the summary says $SummaryRef, the run ran on main." }

    # Its commit is in main's history.
    if ($null -ne $record) { $onMain = [bool]$record.onMain }
    else {
        $status = & gh api "repos/$Repository/compare/$($run.head_sha)...main" --jq '.status' 2>$null
        $onMain = $LASTEXITCODE -eq 0 -and [string]$status -in @("ahead", "identical")
    }
    if (-not $onMain) { $problems += "Run ${RunId}: its commit $([string]$run.head_sha) is not in main's history." }

    # Fullness: every stage job of the scope succeeded in the run's last attempt, none skipped; the merge saw no narrowed scope.
    if ($null -ne $record) {
        $jobs = @($record.jobs); $annotations = @($record.annotations)
        if (@($jobs | Where-Object { [string]$_.name -eq "Acceptance" }).Count -eq 0) { $problems += "Run ${RunId}: no Acceptance job; whether the run was narrowed cannot be read." }
        if ($record.PSObject.Properties.Name -contains "annotationsError") { $problems += "Run ${RunId}: the Acceptance job's annotations could not be read; whether the run was narrowed is unknown." }
    }
    else {
        $jobsRaw = & gh api "repos/$Repository/actions/runs/$RunId/jobs?per_page=100&filter=latest" 2>$null
        $jobs = if ($LASTEXITCODE -eq 0 -and $jobsRaw) { @((($jobsRaw -join "`n") | ConvertFrom-Json).jobs) } else { @() }
        $annotations = @()
        # PLAN-68 (review): an Acceptance job whose annotations cannot be read leaves the run's scope unknown, so it is refused, not passed.
        $acceptanceJobs = @($jobs | Where-Object { [string]$_.name -eq "Acceptance" })
        if ($acceptanceJobs.Count -eq 0) { $problems += "Run ${RunId}: no Acceptance job; whether the run was narrowed cannot be read." }
        foreach ($job in $acceptanceJobs) {
            $notes = & gh api "repos/$Repository/check-runs/$($job.id)/annotations" --jq '.[].message' 2>$null
            if ($LASTEXITCODE -ne 0) { $problems += "Run ${RunId}: the Acceptance job's annotations could not be read; whether the run was narrowed is unknown."; continue }
            if ($notes) { $annotations += @($notes) }
        }
    }
    $scopePathOnline = if ([System.IO.Path]::IsPathRooted($Scope)) { $Scope } else { Join-Path $RepoRoot $Scope }
    $scopeOnline = Read-AcceptanceJson -Path $scopePathOnline
    foreach ($stage in @(Get-AcceptanceStageJobs -ScopeFile $scopeOnline)) {
        $name = "Acceptance stage ($($stage.name))"
        $job = @($jobs | Where-Object { [string]$_.name -eq $name }) | Select-Object -First 1
        if ($null -eq $job) { $problems += "Run ${RunId}: stage job $($stage.name) did not succeed (it did not run)." }
        elseif ([string]$job.conclusion -ne "success") { $problems += "Run ${RunId}: stage job $($stage.name) did not succeed ($($job.conclusion))." }
    }
    foreach ($note in $annotations) {
        if ([string]$note -match "Narrowed run") { $problems += "Run ${RunId}: a narrowed manual run (the Acceptance job says: $note)." }
    }
    return $problems
}

$evidencePath = if ([System.IO.Path]::IsPathRooted($EvidenceDir)) { $EvidenceDir } else { Join-Path $RepoRoot $EvidenceDir }
$ownershipPath = if ([System.IO.Path]::IsPathRooted($Ownership)) { $Ownership } else { Join-Path $RepoRoot $Ownership }
if ([string]::IsNullOrWhiteSpace($CodeTree)) { $CodeTree = Get-AcceptanceCodeTree -RepoRoot $RepoRoot -Commit $Head }

$failures = New-Object System.Collections.Generic.List[string]
$owners = Get-AcceptanceOwnership -Path $ownershipPath
$nowUtc = (Get-Date).ToUniversalTime()

# Ownership: every entry is well formed, and AC-01..37 are all there.
foreach ($name in @($owners.Keys | Sort-Object)) {
    $entry = $owners[$name]
    if ([string]::IsNullOrWhiteSpace([string](Get-AcceptanceProperty $entry "ownerPlan"))) { [void]$failures.Add("$name has no owner plan.") }
    if ((Get-AcceptanceProperty $entry "provesClaim") -isnot [bool]) { [void]$failures.Add("$name has no boolean provesClaim.") }
    if ([string]::IsNullOrWhiteSpace([string](Get-AcceptanceProperty $entry "reason"))) { [void]$failures.Add("$name has no reason for its provesClaim.") }
}
foreach ($number in 1..37) {
    $name = "AC-{0:D2}" -f $number
    if (-not $owners.ContainsKey($name)) { [void]$failures.Add("$name has no entry in the ownership file.") }
}

$summary = Read-AcceptanceJson -Path (Join-Path $evidencePath "summary.json")
if ($null -eq $summary) {
    [void]$failures.Add("summary.json is missing or unreadable in $evidencePath.")
}
else {
    $rows = @(Get-AcceptanceRows -EvidenceDir $evidencePath -Ownership $owners -CodeTree $CodeTree -NowUtc $nowUtc -MaxAgeDays $MaxAgeDays)
    foreach ($row in $rows) {
        if ([string]::IsNullOrWhiteSpace($row.ownerPlan)) { [void]$failures.Add("$($row.ac) has evidence but no owner.") }
        if ($row.status -eq "Pass" -and $row.contract -ne "complete") { [void]$failures.Add("$($row.ac) is a Pass with an incomplete contract.") }
    }

    # The summary must say what the folders say; a hand-edited row or total does not survive this.
    $recorded = @{}
    foreach ($row in @($summary.rows)) { $recorded[[string]$row.ac] = $row }
    foreach ($row in $rows) {
        if (-not $recorded.ContainsKey($row.ac)) {
            [void]$failures.Add("$($row.ac) is missing from summary.json.")
        }
        elseif ([string]$recorded[$row.ac].status -ne $row.status) {
            [void]$failures.Add("$($row.ac): the summary says $($recorded[$row.ac].status), the evidence says $($row.status).")
        }
    }
    foreach ($name in @($recorded.Keys)) {
        if (@($rows | Where-Object { $_.ac -eq $name }).Count -eq 0) { [void]$failures.Add("$name is in summary.json but has neither a folder nor an owner.") }
    }

    $expected = Get-AcceptanceTotals -Rows $rows
    foreach ($key in @($expected.Keys)) {
        $value = Get-AcceptanceProperty $summary.totals $key
        if ([int]$value -ne [int]$expected[$key]) { [void]$failures.Add("Total '$key' is $value in summary.json; the evidence gives $($expected[$key]).") }
    }

    # PLAN-66 (S3): "not run by rule" holds only for the classes the rule of the scope names, and the summary says what the file says.
    $scopePath = if ([System.IO.Path]::IsPathRooted($Scope)) { $Scope } else { Join-Path $RepoRoot $Scope }
    $scopeFile = Read-AcceptanceJson -Path $scopePath
    $ruleClasses = @()
    if ($null -ne $scopeFile) { $ruleClasses = @(Get-AcceptanceRuleClasses -ScopeFile $scopeFile) }
    $declared = @(Get-AcceptanceProperty $summary "notRunByRule" | Where-Object { $_ })
    foreach ($class in $declared) {
        if ([string]$class -notin $ruleClasses) { [void]$failures.Add("$class is recorded as not run by rule, and the rule of the scope does not name it.") }
    }
    $file = Read-AcceptanceJson -Path (Join-Path $evidencePath "not-run-by-rule.json")
    $inFile = @()
    if ($null -ne $file) { $inFile = @($file.classes | Where-Object { $_ }) }
    if ((@($declared | Sort-Object) -join ",") -ne (@($inFile | Sort-Object) -join ",")) {
        [void]$failures.Add("summary.json and not-run-by-rule.json do not name the same classes.")
    }

    # summary.md is what people read.
    $markdownPath = Join-Path $evidencePath "summary.md"
    $totalsLine = Format-AcceptanceTotalsLine -Totals $expected
    if (-not (Test-Path -LiteralPath $markdownPath) -or -not [System.IO.File]::ReadAllText($markdownPath).Contains($totalsLine)) {
        [void]$failures.Add("summary.md does not carry the totals of the evidence: $totalsLine")
    }

    if ($Committed) {
        if ([string]$summary.source -ne "ci") { [void]$failures.Add("The committed summary has source '$($summary.source)'; only a CI run may produce it (D-QA-20).") }
        $runId = [string]$summary.ciRunId
        if ($runId -notmatch '^[0-9]+$') {
            [void]$failures.Add("The committed summary has no CI run id.")
        }
        else {
            # PLAN-68 (D-68-1, P-7), offline: a manual or nightly run is evidence only as a full run on main, and the summary says so by
            # its own fields, as does every folder of that run. With a token (below) the run itself is asked, and the two must agree.
            $ciEvent = [string]$summary.ciEvent
            $ciRef = [string](Get-AcceptanceProperty $summary "ciRef")
            $inputs = Get-AcceptanceProperty $summary "ciInputs"
            # PLAN-68 (review): a committed summary names its run's event; without it no event rule applies, so it is refused.
            if ([string]::IsNullOrWhiteSpace($ciEvent)) {
                [void]$failures.Add("Run ${runId}: the committed summary names no CI event; the evidence of record states the kind of its run.")
            }
            if ($ciEvent -in @("workflow_dispatch", "schedule")) {
                foreach ($problem in @(Get-RunScopeProblems -RunId $runId -Event $ciEvent -Ref $ciRef -Inputs $inputs -Where "the summary")) { [void]$failures.Add($problem) }
                foreach ($folder in @(Get-ChildItem -LiteralPath $evidencePath -Filter "metadata.json" -Recurse -File)) {
                    $meta = Read-AcceptanceJson -Path $folder.FullName
                    if ($null -eq $meta -or [string](Get-AcceptanceProperty $meta "ciRunId") -ne $runId) { continue }
                    $where = "the folder " + $folder.Directory.FullName.Substring($evidencePath.Length).TrimStart('\', '/')
                    # A folder that states its run's ref or inputs must agree with a full run on main (older writers state neither).
                    $folderRef = Get-AcceptanceProperty $meta "ciRef"
                    $folderInputs = Get-AcceptanceProperty $meta "ciInputs"
                    if ($null -eq $folderRef -and $null -eq $folderInputs) { continue }
                    if ($null -eq $folderRef) { $folderRef = "refs/heads/main" }
                    foreach ($problem in @(Get-RunScopeProblems -RunId $runId -Event $ciEvent -Ref ([string]$folderRef) -Inputs $folderInputs -Where $where)) {
                        [void]$failures.Add($problem)
                    }
                }
            }
            elseif (-not [string]::IsNullOrWhiteSpace($ciEvent) -and $ciEvent -notin @("pull_request", "push")) {
                [void]$failures.Add("Run $runId is a '$ciEvent' run; the evidence of record comes from a pull request, a push, or a full manual or nightly run on main.")
            }

            if (-not $SkipRunLookup) {
                foreach ($problem in @(Get-OnlineRunProblems -RunId $runId -SummaryEvent $ciEvent -SummaryRef $ciRef)) { [void]$failures.Add($problem) }
            }
        }
        if ([string]$summary.codeTree -ne $CodeTree) {
            [void]$failures.Add("The committed summary is for code tree $(Get-AcceptanceShort ([string]$summary.codeTree)), the code under test is $(Get-AcceptanceShort $CodeTree).")
        }
        $ofRun = @($rows | Where-Object { $_.ciRunId -eq $runId })
        if ($ofRun.Count -eq 0) { [void]$failures.Add("No evidence folder comes from run $runId.") }
        foreach ($row in @($ofRun | Where-Object { $_.status -eq "Stale" })) {
            [void]$failures.Add("$($row.ac) comes from run $runId and is stale: $($row.staleReasons -join '; ').")
        }
        foreach ($row in @($rows | Where-Object { $_.status -eq "Pass" -and $_.source -ne "ci" })) {
            [void]$failures.Add("$($row.ac) is a Pass from source '$($row.source)' in the committed summary.")
        }
    }
}

if ($failures.Count -gt 0) {
    Write-Host "acceptance-baseline-validate: FAIL ($($failures.Count))"
    foreach ($failure in $failures) { Write-Host "  - $failure" }
    exit 1
}
$mode = if ($Committed) { "committed" } else { "run" }
Write-Host "acceptance-baseline-validate: PASS ($mode summary)"
exit 0
