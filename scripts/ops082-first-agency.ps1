<#
.SYNOPSIS
  PLAN-82 (P-12): the first setup of the single agency: its name, short name and logo on the server; and a read-only list of what is ready.

.DESCRIPTION
  A wrapper around scripts/deploy-organization.ps1. It asks before it changes anything and then writes these keys only, in the server's
  shared/.env: HRM_ORGANIZATION_NAME, HRM_ORGANIZATION_SHORT_NAME (with -ShortName) and HRM_ORGANIZATION_LOGO_URL (with -LogoFile, whose
  picture it copies to shared/branding). The deployment then shows the name on every page and on every official document, and HR.Core writes
  it on the agency's own row.

  -CheckOnly changes nothing. It reads the server's databases, each under SET ROLE to the service's own *_app role with the default agency as
  the session's agency, in read-only transactions, so it sees what the service sees under row security. Each line says that the item is
  ready, or what is missing and on which page it is made. Exit 0: everything is ready; 1: something is missing.

  The units and the employees are not applied here: the dry run and the application of a file are two people's acts on the import page
  (docs/runbooks/agency-import.md).

  The checks read from: -SshHost (default hrm-vps); -ComposeProject <name>, a local stack; -RecordedInput <file>, the lines of an earlier
  read (unit tests).

.EXAMPLE
  pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/ops082-first-agency.ps1 -CheckOnly
.EXAMPLE
  pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/ops082-first-agency.ps1 -Name "<name>" -ShortName "<short>" -LogoFile logo.png -Tag <sha12>
#>
param(
    [string]$Name = "",
    [string]$ShortName = "",
    [string]$LogoFile = "",
    [string]$Tag = "",
    [string]$SshHost = "hrm-vps",
    [string]$RemoteHome = "/opt/hrm",
    [switch]$CheckOnly,
    [string]$ComposeProject = "",
    [string]$RecordedInput = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$agency = "00000000-0000-4000-8000-000000000001"

# ---- what is ready -------------------------------------------------------------------------------------------------------
$sql = @"
\set ON_ERROR_STOP on
\pset footer off
\connect hr_core_db
SET default_transaction_read_only = on;
SET ROLE hr_core_app;
SET app.current_tenant = '$agency';
SELECT 'name|' || "NameAr" FROM "Tenants" WHERE "Id" = '$agency';
SELECT 'roots|' || count(*) FROM "OrgUnits" WHERE "ParentId" IS NULL;
SELECT 'workflows|' || count(*) FROM "WorkflowDefinitions" WHERE "IsPublished" AND "RetiredAt" IS NULL;
SELECT 'policies|' || count(*) FROM "PolicyTemplateVersions" WHERE "Status" = 'Published';
SELECT 'regimes|' || count(*) FROM "LegalRegimes" WHERE "IsActive";
SELECT 'grades|' || count(*) FROM "ReferenceCatalogEntries" WHERE "CatalogKind" = 'Grade' AND "IsActive";
SELECT 'jobs|' || count(*) FROM "JobCatalogEntries" WHERE "IsActive";
SELECT 'unclassified|' || count(DISTINCT "EmployeeId") FROM "EmploymentRecords" WHERE "EndDate" IS NULL AND "LegalRegimeId" IS NULL;
\connect payroll_db
SET default_transaction_read_only = on;
SET ROLE payroll_app;
SET app.current_tenant = '$agency';
SELECT 'scales|' || count(*) FROM "SalaryScales" s WHERE s."IsActive" AND s."EffectiveFrom" <= now() AND (s."EffectiveTo" IS NULL OR s."EffectiveTo" >= now())
  AND EXISTS (SELECT 1 FROM "PayGrades" g WHERE g."SalaryScaleId" = s."Id");
SELECT 'framework|' || count(*) FROM "PayrollConfigurations" WHERE "IsActive" AND "PublicationStatus" = 'Published' AND "EffectiveFrom" <= now();
\connect hr_contracts_db
SET default_transaction_read_only = on;
SET ROLE hr_contracts_app;
SET app.current_tenant = '$agency';
SELECT 'leave|' || count(*) FROM "LeavePolicies";
"@

function Read-State {
    if ($RecordedInput) { return @([System.IO.File]::ReadAllLines((Resolve-Path $RecordedInput).Path)) }
    # The SQL reaches psql on stdin; the administrator's name is the container's own POSTGRES_USER.
    $psql = 'psql -X -q -At -U "$POSTGRES_USER" -d postgres'
    if ($ComposeProject) {
        $container = docker ps --filter "label=com.docker.compose.project=$ComposeProject" --filter "label=com.docker.compose.service=postgresql" --format "{{.Names}}" |
            Select-Object -First 1
        if (-not $container) { throw "No running postgresql service in compose project $ComposeProject." }
        $lines = $sql | & docker exec -i $container sh -c "$psql 2>&1"
    }
    else {
        $lines = $sql | & ssh -o BatchMode=yes $SshHost "docker exec -i hrm-postgresql sh -c '$psql' 2>&1"
    }
    if ($LASTEXITCODE -ne 0) { throw "The databases could not be read: $($lines | Select-Object -Last 1)" }
    return @($lines)
}

function Show-Readiness {
    $state = @{}
    foreach ($line in Read-State) {
        $key, $value = ([string]$line).Split('|', 2)
        if ($value) { $state[$key] = $value }
    }
    $seeded = "تكتبها خدمة الموارد البشرية عند إقلاعها: أعد النشر، وإن بقيت ناقصة فراجع سجل hr-core-web"
    # Key, title, whether nothing must be left (the count is of what is missing), where it is made.
    $counted = @(
        @("workflows", "مسارات الاعتماد الوطنية المنشورة", $false, $seeded),
        @("policies", "السياسات الوطنية المنشورة", $false, $seeded),
        @("regimes", "أنظمة الخدمة", $false, $seeded),
        @("grades", "درجات الوظائف", $false, "الموارد البشرية ← المرجع الوطني ← الدرجات"),
        @("scales", "جدول رواتب نافذ بدرجاته", $false, "الرواتب ← جداول الرواتب، ثم الدرجات الوظيفية"),
        @("framework", "إطار قانوني للرواتب منشور ونافذ", $false, "الرواتب ← الأطر القانونية للرواتب"),
        @("leave", "سياسات الإجازات", $false, "العقود ← سياسات الإجازات"),
        @("jobs", "الوظائف في الدليل", $false, "الموارد البشرية ← دليل الوظائف"),
        @("unclassified", "موظفون بلا نظام خدمة", $true, "الموارد البشرية ← استثناءات نظام الخدمة")
    )
    foreach ($key in @("roots") + ($counted | ForEach-Object { $_[0] })) {
        if (-not $state.ContainsKey($key)) { throw "The read gave no line for '$key'." }
    }

    $line = { param($ready, $title, $detail) if (-not $ready) { $script:gaps++ }; Write-Host ("{0} — {1}{2}" -f $(if ($ready) { "جاهز" } else { "ناقص" }), $title, $detail) }
    $script:gaps = 0
    $named = $state["name"] -and $state["name"] -ne "الجهة الافتراضية"
    & $line $named "اسم الجهة" $(if ($named) { ": " + $state["name"] } else { ". شغّل هذا السكربت بـ ‎-Name" })
    $roots = [int]$state["roots"]
    & $line ($roots -eq 1) "وحدة جذر واحدة" $(
        if ($roots -eq 1) { "" }
        elseif ($roots -eq 0) { ": لا وحدة بعد. الموارد البشرية ← استيراد البيانات الأولية" }
        else { ": الوحدات التي بلا وحدة أعلى $roots. الموارد البشرية ← الهيكل التنظيمي" })
    foreach ($item in $counted) {
        $count = [int]$state[$item[0]]
        $ready = if ($item[2]) { $count -eq 0 } else { $count -gt 0 }
        & $line $ready $item[1] $(if ($ready) { ": $count" } elseif ($item[2]) { ": $count. " + $item[3] } else { ". " + $item[3] })
    }
    Write-Host ""
    if ($script:gaps -eq 0) { Write-Host "كل شيء جاهز. الخطوة التالية: docs/runbooks/agency-import.md"; return 0 }
    Write-Host "الناقص: $($script:gaps). الترتيب ومن يقوم بكل خطوة: docs/runbooks/agency-import.md"
    return 1
}

if ($CheckOnly) { exit (Show-Readiness) }

# ---- the name, the short name and the logo ---------------------------------------------------------------------------------
if (-not $Name.Trim()) { throw "Give -Name (the agency's name), or -CheckOnly." }
foreach ($text in @($Name, $ShortName)) {
    # These characters have a meaning in an env file, or in awk.
    if ($text -match "[\r\n`"'`$#\\``]") { throw "A name is one line without quotes, dollar signs, number signs or backslashes." }
    if ($text.Trim().Length -gt 200) { throw "A name has at most 200 characters." }
}
$keys = New-Object System.Collections.Generic.List[string]
if ($ShortName.Trim()) { $keys.Add("HRM_ORGANIZATION_SHORT_NAME=" + [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($ShortName.Trim()))) }
$picture = ""
if ($LogoFile) {
    $logo = Get-Item -LiteralPath $LogoFile
    $extension = $logo.Extension.ToLowerInvariant()
    if (@(".png", ".jpg", ".jpeg", ".webp") -notcontains $extension) { throw "The logo is a png, jpg or webp picture." }
    if ($logo.Length -gt 1MB) { throw "The logo is larger than 1 MB." }
    # Named by its content, so a browser that kept the old logo asks for the new one.
    $picture = "logo-" + (Get-FileHash -Algorithm SHA256 -LiteralPath $logo.FullName).Hash.Substring(0, 8).ToLowerInvariant() + $extension
    $keys.Add("HRM_ORGANIZATION_LOGO_URL=" + [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes("/branding/$picture")))
}

Write-Host "سيتغير على الخادم $SshHost`:"
Write-Host "  اسم الجهة: $($Name.Trim())"
if ($ShortName.Trim()) { Write-Host "  الاسم المختصر: $($ShortName.Trim())" }
if ($picture) { Write-Host "  الشعار: $($logo.Name) ← /branding/$picture" }
Write-Host "  ثم يُنشر الإصدار $(if ($Tag) { $Tag } else { 'الحالي من المستودع' })، ويعاد تشغيل الخدمات."
if ((Read-Host "اكتب نعم للمتابعة") -ne "نعم") { Write-Host "لم يتغير شيء."; exit 2 }

if ($picture) {
    & ssh -o BatchMode=yes $SshHost "mkdir -p $RemoteHome/shared/branding && chmod 755 $RemoteHome/shared/branding"
    if ($LASTEXITCODE -ne 0) { throw "could not make $RemoteHome/shared/branding on $SshHost" }
    & scp -q -o BatchMode=yes $logo.FullName "${SshHost}:$RemoteHome/shared/branding/$picture"
    if ($LASTEXITCODE -ne 0) { throw "could not copy the logo to $SshHost" }
}
if ($keys.Count -gt 0) {
    # Base64 carries Arabic text intact through ssh; each key is replaced where it stands, or added at the end.
    $set = "set -e; f=$RemoteHome/shared/.env; " + $(if ($picture) { "chmod 644 $RemoteHome/shared/branding/$picture; " } else { "" }) +
        "for pair in $($keys -join ' '); do k=`${pair%%=*}; v=`$(printf %s `"`${pair#*=}`" | base64 -d); " +
        "awk -v k=`"`$k`" -v v=`"`$v`" 'index(`$0, k `"=`") == 1 { if (!d) print k `"=`" v; d = 1; next } { print } END { if (!d) print k `"=`" v }' `"`$f`" > `"`$f.tmp`"; " +
        "chmod 600 `"`$f.tmp`"; mv `"`$f.tmp`" `"`$f`"; done"
    & ssh -o BatchMode=yes $SshHost $set
    if ($LASTEXITCODE -ne 0) { throw "could not write the settings on $SshHost" }
}
$deploy = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", (Join-Path $here "deploy-organization.ps1"),
    "-OrganizationName", $Name.Trim(), "-SshHost", $SshHost, "-RemoteHome", $RemoteHome)
if ($Tag) { $deploy += @("-Tag", $Tag) }
& (Get-Process -Id $PID).Path @deploy
if ($LASTEXITCODE -ne 0) { throw "deployment failed" }
exit (Show-Readiness)
