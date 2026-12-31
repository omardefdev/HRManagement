#Requires -Version 5.1
<#
.SYNOPSIS
  PLAN-82 (P-15): the files of an agency that does not exist, for a rehearsal: units, employees, salaries with accounts, opening
  balances and a bank's answer. ASCII only.

.DESCRIPTION
  The files are filled into the four templates the system issued, so every code in them is the agency's own. Download them first, from the
  agency that will be filled, and keep them in one folder under these names:

    agency.xlsx    HR.Core, the page of the units' and employees' import
    pay.xlsx       Payroll, the page of the salaries' and accounts' import
    balances.xlsx  HR.Contracts, the page of the opening leave balances
    bank.xlsx      Payroll, the page of the bank's confirmation

  The people are made up: names from the demo's list, national numbers that begin with 0820, accounts that no bank gave. The same
  arguments give the same people. The work is done by tools/SyntheticAgency (net10, no network), with the class the acceptance uses.
  Nothing here is ever committed: the default folder is under artifacts/.

.PARAMETER Templates
  The folder with the four templates.

.PARAMETER Under
  The code of the unit the new ones stand under. Default: the first unit of the template's list (a new agency has its root alone).

.PARAMETER WithFaults
  Adds wrong rows, one for each reason, and prints where they are and what the report must say of them.

.EXAMPLE
  pwsh -NoProfile -File scripts/ops082-make-synthetic-agency.ps1 -Templates artifacts/plan82/templates -Employees 2000 -Units 120
#>
param(
    [Parameter(Mandatory = $true)][string]$Templates,
    [ValidateRange(20, 5000)][int]$Employees = 2000,
    [ValidateRange(10, 1000)][int]$Units = 120,
    [string]$Out = "artifacts/plan82/",
    [string]$Under = "",
    [switch]$WithFaults
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
foreach ($name in @("agency", "pay", "balances", "bank")) {
    if (-not (Test-Path -LiteralPath (Join-Path $Templates "$name.xlsx"))) { throw "The template $name.xlsx is not in $Templates (see the help of this script)." }
}

$templatesPath = (Resolve-Path -LiteralPath $Templates).Path
$outPath = if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }
$parent = if ([string]::IsNullOrWhiteSpace($Under)) { "-" } else { $Under }
$faults = if ($WithFaults) { "true" } else { "false" }
$project = Join-Path (Join-Path $root "tools") "SyntheticAgency"
& dotnet run --project $project -- $templatesPath $outPath $Employees $Units $parent $faults
if ($LASTEXITCODE -ne 0) { throw "tools/SyntheticAgency failed." }
Write-Host "Written to $outPath. The files are made up; they are not to be committed."
