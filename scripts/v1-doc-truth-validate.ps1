#Requires -Version 5.1
# PLAN-65 (section 4, D-V1-1, D-V1-2, D-V1-5, AC-V1-65e): the documents say what the evidence says.
#
# For each card and document of docs/qa/v1-card-scope.json (enforced: the six areas of wave 1 and QA):
#   - a card whose status is Done carries three lines, each checked:
#       "- **<live evidence>:** acceptance-evidence/AC-..."  the folder exists, its scenarios are all Pass, and its commit is in the
#                                                            history of main (origin/main);
#       "- **<CI run>:** <run id>"                           with a token, GitHub says the run exists and succeeded;
#       "- **<signature>:** <name and role> <yyyy-MM-dd>"     a name, a role and a date;
#     otherwise its status must be Blocked with a reason (the repository's own rule: completion-backlog/README.md);
#   - a document whose status is Done carries the same three lines, or is Blocked or Template with a reason;
#   - a UAT pack is Template until it is signed: any other status needs a filled signature table (no empty or ____ cell) and a
#     link to its evidence.
# Everywhere in docs/: no status line or readiness row claims ReadyForSign-off without a signature (D-QA-8).
# -ReportOnly reports and never fails; -All also reports every card and status document outside the scope (D-V1-5).
#
# The labels and states are Arabic; this file is ASCII (the strings are built from their code points). Windows PowerShell 5.1 and 7.
param(
    [string]$RepoRoot = "",
    [string]$Scope = "docs/qa/v1-card-scope.json",
    [string]$DocsDir = "docs",
    [string]$EvidenceDir = "acceptance-evidence",
    [string]$MainRef = "origin/main",
    [string]$Repository = "",
    [string]$ReportPath = "",
    [switch]$ReportOnly,
    [switch]$All,
    # Tests: no GitHub call (the fixtures carry made-up run ids) and no history check (their commits are made up).
    [switch]$SkipRunLookup,
    [switch]$SkipHistory
)

$ErrorActionPreference = "Stop"
$script:canLookup = $null
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Resolve-RepoPath([string]$Path) {
    if ([System.IO.Path]::IsPathRooted($Path)) { return $Path }
    return Join-Path $RepoRoot $Path
}
function U([string]$Escaped) { return [regex]::Unescape($Escaped) }

$labelStatus = U "\u0627\u0644\u062d\u0627\u0644\u0629"                                   # alhala (status)
$labelEvidence = U "\u0627\u0644\u062f\u0644\u064a\u0644 \u0627\u0644\u062d\u064a"        # live evidence
$labelRun = U "\u062a\u0634\u063a\u064a\u0644 CI"                                         # CI run
$labelSignature = U "\u0627\u0644\u062a\u0648\u0642\u064a\u0639"                          # signature
$signatureWord = U "\u062a\u0648\u0642\u064a\u0639"                                       # a signature column

$failures = New-Object System.Collections.Generic.List[string]
$reported = New-Object System.Collections.Generic.List[string]
$scopeFile = Resolve-RepoPath $Scope
$scopeJson = [System.IO.File]::ReadAllText($scopeFile, $utf8) | ConvertFrom-Json

function Read-Text([string]$Path) { return [System.IO.File]::ReadAllText($Path, $utf8) }

# The value of a "- **<label>:** value" line of a block, or $null.
function Get-FieldValue([string]$Block, [string]$Label) {
    $m = [regex]::Match($Block, "(?m)^\s*-\s*\*\*" + [regex]::Escape($Label) + ":\*\*\s*(.+?)\s*$")
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

# The status of a document: a "**<status>:** x" or "**Status:** x" or "Status: x" line near its top.
function Get-DocumentStatus([string]$Text) {
    foreach ($pattern in @(
            ("(?m)^\s*\*\*" + [regex]::Escape($labelStatus) + ":\*\*\s*(.+?)\s*$"),
            "(?m)^\s*\*\*Status:\*\*\s*(.+?)\s*$",
            "(?m)^\s*Status:\s*(.+?)\s*$")) {
        $m = [regex]::Match($Text, $pattern)
        if ($m.Success) { return $m.Groups[1].Value }
    }
    return $null
}

function Test-Done([string]$Status) { return $null -ne $Status -and $Status -match '^\**\s*Done\b' }
function Test-Blocked([string]$Status) { return $null -ne $Status -and $Status -match '^\**\s*Blocked\b' }

# The three lines of a Done card or document: each checked; the problems returned.
function Get-ClosureProblems([string]$Block, [string[]]$Acs = @()) {
    $problems = New-Object System.Collections.Generic.List[string]
    # The CI runs that recorded the named folders (metadata.json ciRunId): the run line must be that run (checked offline, P-7).
    $folderRuns = New-Object System.Collections.Generic.List[string]
    $evidence = Get-FieldValue $Block $labelEvidence
    $run = Get-FieldValue $Block $labelRun
    $signature = Get-FieldValue $Block $labelSignature
    if ([string]::IsNullOrWhiteSpace($evidence)) { [void]$problems.Add("no live evidence line") }
    else {
        foreach ($m in [regex]::Matches($evidence, 'acceptance-evidence/([A-Za-z0-9/_.-]+)')) {
            $folder = Join-Path (Resolve-RepoPath $EvidenceDir) ($m.Groups[1].Value.Trim('/', '.'))
            $result = Join-Path $folder "result.json"
            $metadata = Join-Path $folder "metadata.json"
            # The card's own ACs (docs/qa/v1-card-scope.json "acs"): its evidence is one of them, not any passing folder.
            $topAc = ($m.Groups[1].Value.Trim('/', '.') -split '/')[0]
            if (@($Acs).Count -gt 0 -and @($Acs) -notcontains $topAc) { [void]$problems.Add("$($m.Value): not one of the card's ACs ($(@($Acs) -join ', '))") }
            if (-not (Test-Path -LiteralPath $result)) { [void]$problems.Add("$($m.Value): no result.json"); continue }
            $recordedRun = if (Test-Path -LiteralPath $metadata) { [string](Read-Text $metadata | ConvertFrom-Json).ciRunId } else { "" }
            if ([string]::IsNullOrWhiteSpace($recordedRun)) { [void]$problems.Add("$($m.Value): recorded by no CI run (no ciRunId)") }
            else { [void]$folderRuns.Add($recordedRun) }
            $json = Read-Text $result | ConvertFrom-Json
            $statuses = @()
            if ($json.PSObject.Properties["scenarios"]) { $statuses = @($json.scenarios.PSObject.Properties | ForEach-Object { [string]$_.Value.status }) }
            else { $statuses = @([string]$json.status) }
            if ($statuses.Count -eq 0 -or @($statuses | Where-Object { $_ -ne "Pass" }).Count -gt 0) { [void]$problems.Add("$($m.Value): not Pass ($($statuses -join ','))") }
            if (-not $SkipHistory) {
                $sha = if (Test-Path -LiteralPath $metadata) { [string](Read-Text $metadata | ConvertFrom-Json).sourceSha } else { "" }
                if ([string]::IsNullOrWhiteSpace($sha)) { [void]$problems.Add("$($m.Value): no source commit") }
                else {
                    $previous = $ErrorActionPreference
                    $ErrorActionPreference = "Continue"
                    & git -C $RepoRoot merge-base --is-ancestor $sha $MainRef 2>$null
                    $inMain = $LASTEXITCODE -eq 0
                    $ErrorActionPreference = $previous
                    if (-not $inMain) { [void]$problems.Add("$($m.Value): commit $sha is not in the history of $MainRef") }
                }
            }
        }
        if (-not ($evidence -match 'acceptance-evidence/')) { [void]$problems.Add("the live evidence line names no acceptance-evidence folder") }
    }
    $id = ""
    if ([string]::IsNullOrWhiteSpace($run) -or -not ($run -match '(\d{6,})')) { [void]$problems.Add("no CI run line with a run id") }
    else { $id = $Matches[1] }
    foreach ($recorded in @($folderRuns | Sort-Object -Unique)) {
        if ($id -and $recorded -ne $id) { [void]$problems.Add("CI run ${id}: the evidence was recorded by run $recorded") }
    }
    if ($id -and -not $SkipRunLookup) {
        $repo = $Repository
        if ([string]::IsNullOrWhiteSpace($repo)) { $repo = $env:GITHUB_REPOSITORY }
        if ([string]::IsNullOrWhiteSpace($repo)) {
            $origin = (& git -C $RepoRoot remote get-url origin 2>$null)
            if ($origin -match 'github\.com[:/](.+?)(\.git)?$') { $repo = $Matches[1] }
        }
        if ($null -eq $script:canLookup) {
            # P-7: the run is checked with gh api when a token is there (GH_TOKEN, GITHUB_TOKEN or a signed-in gh).
            $script:canLookup = $false
            if ($null -ne (Get-Command gh -ErrorAction SilentlyContinue)) {
                $previous = $ErrorActionPreference
                $ErrorActionPreference = "Continue"
                & gh auth status *> $null
                $script:canLookup = ($LASTEXITCODE -eq 0) -or -not [string]::IsNullOrWhiteSpace($env:GH_TOKEN) -or -not [string]::IsNullOrWhiteSpace($env:GITHUB_TOKEN)
                $ErrorActionPreference = $previous
            }
            if (-not $script:canLookup) { Write-Host "v1-doc-truth-validate: no GitHub token; CI run ids are not looked up." }
        }
        if ($script:canLookup -and $repo) {
            $previous = $ErrorActionPreference
            $ErrorActionPreference = "Continue"
            $conclusion = (& gh api "repos/$repo/actions/runs/$id" --jq '.conclusion' 2>$null)
            $ErrorActionPreference = $previous
            if ($LASTEXITCODE -ne 0) { [void]$problems.Add("CI run ${id}: not found in $repo") }
            elseif ([string]$conclusion -ne "success") { [void]$problems.Add("CI run ${id}: $conclusion") }
        }
    }
    if ([string]::IsNullOrWhiteSpace($signature)) { [void]$problems.Add("no signature line") }
    elseif (-not ($signature -match '\d{4}-\d{2}-\d{2}') -or ($signature -replace '\d{4}-\d{2}-\d{2}', '').Trim().Length -lt 6) {
        [void]$problems.Add("the signature names no person, role and date")
    }
    return $problems
}

# The cards of a completion-backlog file: "## ID - title" up to the next "## ".
function Get-Cards([string]$Path) {
    $text = Read-Text $Path
    $cards = @{}
    $matches = [regex]::Matches($text, "(?m)^## ([A-Z0-9]{2,8}-\d{3})\b[^\n]*\n")
    for ($i = 0; $i -lt $matches.Count; $i++) {
        $start = $matches[$i].Index
        $end = if ($i + 1 -lt $matches.Count) { $matches[$i + 1].Index } else { $text.Length }
        $cards[$matches[$i].Groups[1].Value] = $text.Substring($start, $end - $start)
    }
    return $cards
}

function Test-Card([string]$Id, [string]$File, [bool]$Enforced, [string[]]$Acs = @()) {
    $path = Resolve-RepoPath $File
    if (-not (Test-Path -LiteralPath $path)) { [void]$failures.Add("${Id}: $File is missing"); return }
    $cards = Get-Cards $path
    if (-not $cards.ContainsKey($Id)) { [void]$failures.Add("${Id}: no such card in $File"); return }
    $block = $cards[$Id]
    $status = Get-FieldValue $block $labelStatus
    $problems = @()
    if (Test-Done $status) { $problems = @(Get-ClosureProblems $block $Acs) }
    elseif (Test-Blocked $status) {
        if (($status -replace '^\**\s*Blocked\**', '').Trim(" -()*`t").Length -lt 4) { $problems = @("Blocked without a reason") }
    }
    else { $problems = @("status '$status' is neither Done with its evidence nor Blocked with a reason") }
    foreach ($p in $problems) {
        if ($Enforced) { [void]$failures.Add("${Id} ($File): $p") } else { [void]$reported.Add("${Id} ($File): $p") }
    }
}

function Test-Document([string]$File, [string]$Kind, [bool]$Enforced) {
    $path = Resolve-RepoPath $File
    if (-not (Test-Path -LiteralPath $path)) { [void]$failures.Add("${File}: missing"); return }
    $text = Read-Text $path
    $status = Get-DocumentStatus $text
    $problems = New-Object System.Collections.Generic.List[string]
    if ($Kind -eq "uat-pack") {
        if ($null -eq $status) { [void]$problems.Add("no status line") }
        elseif ($status -notmatch '^\**\s*Template\b') {
            $rows = @([regex]::Matches($text, '(?m)^\|[^\n]*\|\s*$') | ForEach-Object { $_.Value })
            $header = @($rows | Where-Object { $_ -match [regex]::Escape($signatureWord) -or $_ -match '(?i)signature|sign-off' }) | Select-Object -First 1
            if ($null -eq $header) { [void]$problems.Add("status '$status' without a signature table") }
            else {
                $cells = @($header.Trim('|').Split('|') | ForEach-Object { $_.Trim() })
                $column = [array]::FindIndex([string[]]$cells, [Predicate[string]] { param($c) $c -match [regex]::Escape($signatureWord) -or $c -match '(?i)signature|sign-off' })
                $headerIndex = [array]::IndexOf($rows, $header)
                $body = @($rows | Select-Object -Skip ($headerIndex + 2) | Where-Object { $_ -notmatch '^\|\s*-' })
                $empty = @($body | Where-Object {
                        $c = @($_.Trim('|').Split('|') | ForEach-Object { $_.Trim() })
                        $column -ge $c.Count -or [string]::IsNullOrWhiteSpace($c[$column]) -or $c[$column] -match '^_+$'
                    })
                if ($body.Count -eq 0 -or $empty.Count -gt 0) { [void]$problems.Add("status '$status' with an unsigned signature table") }
                if ($text -notmatch 'acceptance-evidence/') { [void]$problems.Add("status '$status' without a link to its evidence") }
            }
        }
    }
    elseif (Test-Done $status) {
        foreach ($p in @(Get-ClosureProblems $text)) { [void]$problems.Add($p) }
    }
    foreach ($p in $problems) {
        if ($Enforced) { [void]$failures.Add("${File}: $p") } else { [void]$reported.Add("${File}: $p") }
    }
}

# 1. The scope (enforced).
$scopedCards = @{}
foreach ($card in @($scopeJson.cards)) {
    $scopedCards["$($card.id)|$($card.file)"] = $true
    Test-Card -Id ([string]$card.id) -File ([string]$card.file) -Enforced (-not $ReportOnly) -Acs @($card.acs | Where-Object { $_ })
}
$scopedDocs = @{}
foreach ($doc in @($scopeJson.documents)) {
    $scopedDocs[[string]$doc.path] = $true
    Test-Document -File ([string]$doc.path) -Kind ([string]$doc.kind) -Enforced (-not $ReportOnly)
}

# 2. ReadyForSign-off without a signature, in every document: a status line, a heading or a readiness row that claims it. A mention
#    inside guillemets (a study quoting the old claim) is not a claim.
$docsRoot = Resolve-RepoPath $DocsDir
$claimPatterns = @(
    ("^\s*(-\s*)?(\*\*)?(" + [regex]::Escape($labelStatus) + "|Status)(:\*\*|\*\*:|:)\s*.*ReadyForSign-off"),
    ("^\|\s*(\*\*)?(" + [regex]::Escape($labelStatus) + "|Status)(\*\*)?\s*\|[^|]*ReadyForSign-off"),
    '^#.*ReadyForSign-off',
    '^\|\s*UAT ReadyForSign-off\s*\|\s*Yes\s*\|')
$quoted = (U "\u00ab") + "[^" + (U "\u00bb") + "]*" + (U "\u00bb")
foreach ($file in @(Get-ChildItem -LiteralPath $docsRoot -Recurse -File -Filter "*.md")) {
    $relative = $file.FullName.Substring($RepoRoot.TrimEnd('/', '\').Length + 1) -replace '\\', '/'
    if ($relative -like "docs/acceptance-plans/*") { continue }
    $lines = (Read-Text $file.FullName) -split "`n"
    for ($n = 0; $n -lt $lines.Count; $n++) {
        if ($lines[$n] -notmatch 'ReadyForSign-off') { continue }
        $plain = ($lines[$n] -replace $quoted, '').TrimStart([char]0xFEFF)
        foreach ($pattern in $claimPatterns) {
            if ($plain -match $pattern) {
                $message = "${relative}:$($n + 1): claims ReadyForSign-off without a signature (D-V1-2: Template until signed)"
                if ($ReportOnly) { [void]$reported.Add($message) } else { [void]$failures.Add($message) }
                break
            }
        }
    }
}

# 3. -All: what is outside the scope, reported only (D-V1-5).
$counts = [ordered]@{ cards = 0; done = 0; doneWithoutLines = 0; blocked = 0; other = 0 }
if ($All) {
    foreach ($file in @(Get-ChildItem -LiteralPath (Join-Path $docsRoot "completion-backlog") -File -Filter "*.md")) {
        $relative = "docs/completion-backlog/$($file.Name)"
        $cards = Get-Cards $file.FullName
        foreach ($id in @($cards.Keys | Sort-Object)) {
            $counts.cards++
            $status = Get-FieldValue $cards[$id] $labelStatus
            if (Test-Done $status) {
                $counts.done++
                if (@(Get-ClosureProblems $cards[$id]).Count -gt 0) { $counts.doneWithoutLines++ }
            }
            elseif (Test-Blocked $status) { $counts.blocked++ }
            else { $counts.other++ }
            if (-not $scopedCards.ContainsKey("$id|$relative")) { Test-Card -Id $id -File $relative -Enforced $false }
        }
    }
}

$verdict = if ($failures.Count -eq 0) { "PASS" } else { "FAIL" }
if ($ReportOnly) { $verdict = "REPORT" }
if (-not [string]::IsNullOrWhiteSpace($ReportPath)) {
    $out = Resolve-RepoPath $ReportPath
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $out) | Out-Null
    $json = [ordered]@{ verdict = $verdict; scopeCards = @($scopeJson.cards).Count; scopeDocuments = @($scopeJson.documents).Count; counts = $counts; failures = $failures.ToArray(); reported = $reported.ToArray() } | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($out, $json + "`n", $utf8)
}
foreach ($f in $failures) { Write-Host "FAIL: $f" }
if ($All -or $ReportOnly) { foreach ($r in $reported) { Write-Host "REPORT: $r" } }
if ($All) { Write-Host ("backlog: {0} cards, {1} Done ({2} without their three lines), {3} Blocked, {4} other" -f $counts.cards, $counts.done, $counts.doneWithoutLines, $counts.blocked, $counts.other) }
Write-Host "v1-doc-truth-validate: $verdict ($($failures.Count) failure(s), $($reported.Count) reported)"
if ($failures.Count -gt 0 -and -not $ReportOnly) { exit 1 }
exit 0
