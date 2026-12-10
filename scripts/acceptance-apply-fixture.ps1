#Requires -Version 5.1
# PLAN-68 (D-68-4, AC-V1T-68d): the one way an acceptance scenario writes a state no interface makes on purpose. It applies one
# fixture of tests/acceptance/fixtures/ that tests/acceptance/fixtures/index.json lists, after checking its SHA-256 against the
# index, as the role that migrates that database on the stack (the caller passes it: <service>_migrator on every stack since
# PLAN-69, which put the applications on their roles under forced row-level security; a fixture sets its row's agency). Every value reaches the SQL as a psql variable (psql -v name=value, read as
# :'name' in the fixture), never pasted into it. The fixture's name, file, hash, database and role go into the scenario's evidence
# as fixture-<name>.json. AcceptanceScriptSqlWriteTests knows this runner by name: no other acceptance script holds a SQL write
# or reads a .sql file.
#
#   pwsh -NoProfile -File scripts/acceptance-apply-fixture.ps1 -Fixture AC-19-read-model-drift -Database analytics_db `
#        -PostgresContainer <container> -PostgresUser <role> -Variables @{ read_model_id = '<guid>'; tenant_id = '<guid>' } `
#        -EvidenceDir <folder of the AC>
param(
    [Parameter(Mandatory = $true)][string]$Fixture,
    [string]$Database = "",
    [hashtable]$Variables = @{},
    # Either a container (docker exec -i <container> psql ...) or a host connection.
    [string]$PostgresContainer = "",
    [string]$PostgresHost = "",
    [int]$PostgresPort = 5432,
    [string]$PostgresUser = "",
    [string]$PostgresPassword = "",
    [string]$EvidenceDir = "",
    [string]$Index = "tests/acceptance/fixtures/index.json",
    [string]$RepoRoot = "",
    # Tests only: check the fixture and its variables, apply nothing.
    [switch]$CheckOnly
)

$ErrorActionPreference = "Stop"
# A refusal is one plain line on stderr and exit code 1, so a caller (and a test) reads it whole.
function Stop-Fixture([string]$Message) {
    [Console]::Error.WriteLine("acceptance-apply-fixture: " + $Message)
    exit 1
}
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$indexPath = if ([System.IO.Path]::IsPathRooted($Index)) { $Index } else { Join-Path $RepoRoot $Index }
if (-not (Test-Path -LiteralPath $indexPath)) { Stop-Fixture "the index $Index is missing." }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$indexDoc = [System.IO.File]::ReadAllText($indexPath, $utf8) | ConvertFrom-Json

$entry = $null
foreach ($candidate in @($indexDoc.fixtures)) {
    if ([string]$candidate.name -ceq $Fixture) { $entry = $candidate }
}
if ($null -eq $entry) { Stop-Fixture "'$Fixture' is not a fixture of $Index; only a listed fixture is applied." }

$file = [string]$entry.file
if (-not $file.StartsWith("tests/acceptance/fixtures/") -or -not $file.EndsWith(".sql")) {
    Stop-Fixture "'$Fixture' points outside tests/acceptance/fixtures/ ($file)."
}
$fixturePath = Join-Path $RepoRoot $file
if (-not (Test-Path -LiteralPath $fixturePath)) { Stop-Fixture "$file is missing." }

# The hash of the text with LF line ends, so a checkout's line ends do not change it.
$text = [System.IO.File]::ReadAllText($fixturePath, $utf8).Replace("`r`n", "`n")
$sha = [System.Security.Cryptography.SHA256]::Create()
try { $hash = -join ($sha.ComputeHash($utf8.GetBytes($text)) | ForEach-Object { $_.ToString("x2") }) }
finally { $sha.Dispose() }
if ($hash -ne [string]$entry.sha256) {
    Stop-Fixture "$file has SHA-256 $hash and the index records $($entry.sha256); the index and the fixture change together."
}

$expected = @($entry.variables | ForEach-Object { [string]$_ } | Sort-Object)
$given = @($Variables.Keys | ForEach-Object { [string]$_ } | Sort-Object)
if (($expected -join ",") -ne ($given -join ",")) {
    Stop-Fixture "'$Fixture' takes the variables [$($expected -join ', ')]; given [$($given -join ', ')]."
}
foreach ($name in $given) {
    $value = [string]$Variables[$name]
    if ($value -notmatch '^[A-Za-z0-9._:-]{1,128}$') { Stop-Fixture "the value of '$name' is not a plain identifier." }
}
if ([string]::IsNullOrWhiteSpace($Database)) { $Database = [string]$entry.database }
if ($Database -ne [string]$entry.database) { Stop-Fixture "'$Fixture' belongs to $($entry.database), not $Database." }

if ($CheckOnly) {
    Write-Output ("{0} {1} ok (check only)" -f $Fixture, $hash)
    exit 0
}
if ([string]::IsNullOrWhiteSpace($PostgresUser)) { Stop-Fixture "-PostgresUser (the role that migrates $Database on this stack) is required." }

$psqlArgs = New-Object System.Collections.Generic.List[string]
foreach ($a in @("-X", "-q", "-v", "ON_ERROR_STOP=1", "-U", $PostgresUser, "-d", $Database)) { $psqlArgs.Add($a) }
foreach ($name in $given) { $psqlArgs.Add("-v"); $psqlArgs.Add(("{0}={1}" -f $name, [string]$Variables[$name])) }
$psqlArgs.Add("-f"); $psqlArgs.Add("-")

if (-not [string]::IsNullOrWhiteSpace($PostgresContainer)) {
    $output = $text | & docker exec -i $PostgresContainer psql @psqlArgs 2>&1
}
else {
    if ([string]::IsNullOrWhiteSpace($PostgresHost)) { Stop-Fixture "-PostgresContainer or -PostgresHost is required." }
    $previous = $env:PGPASSWORD
    if (-not [string]::IsNullOrWhiteSpace($PostgresPassword)) { $env:PGPASSWORD = $PostgresPassword }
    try { $output = $text | & psql -h $PostgresHost -p $PostgresPort @psqlArgs 2>&1 }
    finally { $env:PGPASSWORD = $previous }
}
if ($LASTEXITCODE -ne 0) { Stop-Fixture "$Fixture failed on $Database (psql exit $LASTEXITCODE): $($output | Out-String)" }

$record = [ordered]@{
    fixture = $Fixture
    file = $file
    sha256 = $hash
    database = $Database
    role = $PostgresUser
    variables = $given
    appliedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
}
if (-not [string]::IsNullOrWhiteSpace($EvidenceDir)) {
    if (-not (Test-Path -LiteralPath $EvidenceDir)) { New-Item -ItemType Directory -Force -Path $EvidenceDir | Out-Null }
    $json = $record | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $EvidenceDir ("fixture-{0}.json" -f $Fixture)), $json, $utf8)
}
Write-Output ($record | ConvertTo-Json -Compress -Depth 4)
exit 0
