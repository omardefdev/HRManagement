<#
.SYNOPSIS
  PLAN-69 (P-14): read-only readiness of a PostgreSQL estate for the least-privilege database posture under enforced row-level
  security. It reads, it never writes, and it prints no value of any env file.

.DESCRIPTION
  For every application database (deploy/bootstrap/postgres-roles.conf):
    - every table with a "TenantId" column: rows per agency, rows with an empty agency, rows whose agency is not in the registry
      of agencies (hr_core_db."Tenants");
    - tables with "TenantId" and no tenant_isolation policy, without FORCE, or without WITH CHECK, apart from the tables
      excluded from row-level security by name (TEN-002C's list);
    - every policy that is not one of the named ones (tenant_isolation, national_shared_read, careers_public_read);
    - application roles that own an object; SECURITY DEFINER functions outside the named list (empty).
  For the cluster: roles with SUPERUSER or BYPASSRLS apart from the administrator and hrm_backup; each *_app role exists,
  logs in, and can connect to its own application database only (from pg_roles, pg_database and the grants; no password
  is read).

  Verdict: any row with an empty or unknown agency in a table under row-level security, any unprotected table, any unnamed
  policy, any wrong role -> NOT READY (exit 1), each problem named with its table and count. The named technical exception:
  receipts the integration inbox wrote with the empty agency before PLAN-69 (table IntegrationMessageReceipts) are counted and
  reported, never a stop, never changed.

  Targets:
    -Target hrm-vps          over SSH (the server's PostgreSQL container, default hrm-postgresql), as the administrator the
                             container's POSTGRES_USER names (the operator's read);
    -ComposeProject <name>   a local stack (its postgresql service); with -User hrm_backup, the stack's read-only role reads it
                             (an acceptance test never reads as the administrator, PLAN-69 P-9);
    -Container <name>        a local container by name;
    -RecordedInput <file>    the raw lines of an earlier read (unit tests).

.EXAMPLE
  pwsh -NoProfile -File scripts/ops069-rls-readiness.ps1 -Target hrm-vps -OutFile artifacts/plan69/readiness-demo.json
#>
param(
    [string]$Target = "",
    [string]$Container = "",
    [string]$ComposeProject = "",
    [string]$RecordedInput = "",
    # The role that reads (default: the container's POSTGRES_USER, the operator's read). hrm_backup reads every database
    # (pg_read_all_data, BYPASSRLS) and writes nothing.
    [ValidatePattern('^$|^[a-z_][a-z0-9_]*$')][string]$User = "",
    [string]$OutFile = "",
    [string]$RawOutFile = ""
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here

# TEN-002C: tables excluded from row-level security by name (global by design), and MassTransit's own tables.
$excludedTables = @("Tenants", "TenantAssignmentRules", "TenantQuarantineEntries", "SodRules", "ConflictingRolePairs",
    "AuditLogs", "EntityAuditLogs")
$excludedPrefixes = @("InboxState", "OutboxState", "OutboxMessage")
# The named policies; any other is an unnamed policy. The two SELECT-only reads belong to named tables of hr_core_db.
$namedPolicies = @("tenant_isolation", "national_shared_read", "careers_public_read")
$nationalTables = @("PolicyTemplates", "PolicyTemplateVersions", "PolicyRules", "PolicyFactsSchemas", "PolicyWorkflowBindings",
    "WorkflowDefinitions", "CodePolicyTemplates", "CodePolicyVersions", "CodePolicyRules", "ReferenceCatalogEntries")
$careersTables = @("RecruitmentCompetitions", "CompetitionLines", "CompetitionResultVersions", "CompetitionResults", "OrgUnits",
    "RecruitmentRequisitions", "PublicJobPostings")
# The named SECURITY DEFINER functions (D-69-1: none without the owner's recorded approval).
$namedSecurityDefiner = @()
# The named technical exception (P-14): receipts written with the empty agency before PLAN-69.
$technicalEmptyTables = @("IntegrationMessageReceipts")
$emptyTenantValues = @("", "00000000-0000-0000-0000-000000000000")
$backupRole = "hrm_backup"
$keycloakDatabase = "keycloak_db"

function Test-Excluded([string]$Table) {
    if ($excludedTables -contains $Table) { return $true }
    foreach ($prefix in $excludedPrefixes) { if ($Table.StartsWith($prefix)) { return $true } }
    return $false
}

# The application databases and their role bases, from the one file the bootstrap reads.
$rolesConf = Join-Path (Join-Path (Join-Path $root "deploy") "bootstrap") "postgres-roles.conf"
$applications = @()
foreach ($line in [System.IO.File]::ReadAllLines($rolesConf)) {
    $trimmed = $line.Trim()
    if ($trimmed -eq "" -or $trimmed.StartsWith("#")) { continue }
    $parts = $trimmed.Split("|")
    if ($parts.Count -lt 4) { continue }
    $applications += New-Object psobject -Property @{ Bundle = $parts[0]; RoleBase = $parts[1]; Database = $parts[2] }
}
$applicationDatabases = @($applications | ForEach-Object { $_.Database })
$allApplicationDatabases = @($applicationDatabases) + $keycloakDatabase

# ---- the SQL of the two passes -------------------------------------------------------------------------------------------
$clusterSql = @"
\pset footer off
SELECT 'admin|' || rolname FROM pg_roles WHERE oid = 10;
SELECT 'database|' || datname FROM pg_database WHERE NOT datistemplate ORDER BY datname;
SELECT 'role|' || rolname || '|' || rolsuper::text || '|' || rolbypassrls::text || '|' || rolcanlogin::text
FROM pg_roles WHERE rolname !~ '^pg_' ORDER BY rolname;
SELECT 'connect|' || r.rolname || '|' || d.datname || '|' || has_database_privilege(r.rolname, d.datname, 'CONNECT')::text
FROM pg_roles r CROSS JOIN pg_database d
WHERE r.rolname LIKE '%\_app' AND NOT d.datistemplate
ORDER BY r.rolname, d.datname;
"@

function Get-DatabaseSql([string[]]$Databases) {
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.AppendLine('\pset footer off')
    foreach ($db in $Databases) {
        [void]$builder.AppendLine("\connect $db")
        if ($db -eq "hr_core_db") {
            [void]$builder.AppendLine(@'
SELECT 'registry|' || "Id"::text || '|' || "IsActive"::text FROM "Tenants" ORDER BY "Id";
'@)
        }
        [void]$builder.AppendLine(@'
SELECT 'table|' || current_database() || '|' || c.relname || '|' || c.relrowsecurity::text || '|' || c.relforcerowsecurity::text
       || '|' || EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'tenant_isolation'
                         AND p.polqual IS NOT NULL AND p.polwithcheck IS NOT NULL)::text
       || '|' || pg_catalog.pg_get_userbyid(c.relowner)
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
JOIN pg_attribute a ON a.attrelid = c.oid
WHERE n.nspname = 'public' AND c.relkind = 'r' AND a.attname = 'TenantId' AND a.attnum > 0 AND NOT a.attisdropped
ORDER BY c.relname;
SELECT format('SELECT %L || ''|'' || coalesce("TenantId"::text, '''') || ''|'' || count(*)::text FROM public.%I GROUP BY "TenantId"',
              'rows|' || current_database() || '|' || c.relname, c.relname)
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
JOIN pg_attribute a ON a.attrelid = c.oid
WHERE n.nspname = 'public' AND c.relkind = 'r' AND a.attname = 'TenantId' AND a.attnum > 0 AND NOT a.attisdropped
ORDER BY c.relname
\gexec
SELECT 'policy|' || current_database() || '|' || c.relname || '|' || p.polname || '|' || p.polpermissive::text || '|' || p.polcmd::text
       || '|' || (p.polwithcheck IS NOT NULL)::text
       || '|' || (pg_get_expr(p.polqual, p.polrelid) LIKE '%"TenantId"%'
                  AND pg_get_expr(p.polqual, p.polrelid) LIKE '%current_setting(''app.current_tenant''%'
                  AND coalesce(pg_get_expr(p.polwithcheck, p.polrelid), '') = pg_get_expr(p.polqual, p.polrelid))::text
FROM pg_policy p JOIN pg_class c ON c.oid = p.polrelid
ORDER BY c.relname, p.polname;
SELECT 'owner|' || current_database() || '|' || pg_catalog.pg_get_userbyid(c.relowner) || '|' || count(*)::text
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
GROUP BY pg_catalog.pg_get_userbyid(c.relowner);
SELECT 'secdef|' || current_database() || '|' || n.nspname || '.' || p.proname
FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_toast%';
SELECT 'done|' || current_database();
'@)
    }
    return $builder.ToString()
}

function Invoke-ReadOnlySql([string]$Sql) {
    # The SQL reaches psql on stdin; the administrator's name is the container's own POSTGRES_USER (never printed here).
    $psql = if ([string]::IsNullOrWhiteSpace($User)) { 'psql -X -q -At -v ON_ERROR_STOP=0 -U "$POSTGRES_USER" -d postgres' } else { "psql -X -q -At -v ON_ERROR_STOP=0 -U $User -d postgres" }
    # PLAN-69 (review): stderr is read too; any psql error (a failed \connect, a failed count) is a problem, never silence.
    if (-not [string]::IsNullOrWhiteSpace($Target)) {
        $remoteContainer = if ([string]::IsNullOrWhiteSpace($Container)) { "hrm-postgresql" } else { $Container }
        $output = $Sql | & ssh -o BatchMode=yes $Target "docker exec -i $remoteContainer sh -c '$psql' 2>&1"
    }
    else {
        $output = $Sql | & docker exec -i $script:localContainer sh -c "$psql 2>&1"
    }
    if ($LASTEXITCODE -ne 0) { throw "psql through $(if ($Target) { $Target } else { $script:localContainer }) failed with exit code $LASTEXITCODE" }
    return @($output | ForEach-Object { [string]$_ })
}

# ---- read ----------------------------------------------------------------------------------------------------------------
$script:readErrors = New-Object System.Collections.Generic.List[string]
$toRead = @()
$lines = @()
$targetName = ""
if (-not [string]::IsNullOrWhiteSpace($RecordedInput)) {
    $lines = @([System.IO.File]::ReadAllLines($RecordedInput))
    $targetName = "recorded:" + [System.IO.Path]::GetFileName($RecordedInput)
}
else {
    if ([string]::IsNullOrWhiteSpace($Target)) {
        $script:localContainer = $Container
        if ([string]::IsNullOrWhiteSpace($script:localContainer)) {
            if ([string]::IsNullOrWhiteSpace($ComposeProject)) { throw "Give -Target, -ComposeProject, -Container or -RecordedInput." }
            $script:localContainer = (docker ps --filter "label=com.docker.compose.project=$ComposeProject" `
                    --filter "label=com.docker.compose.service=postgresql" --format "{{.Names}}" | Select-Object -First 1)
            if ([string]::IsNullOrWhiteSpace($script:localContainer)) { throw "No running postgresql service in compose project $ComposeProject." }
        }
        $targetName = "local:" + $script:localContainer
    }
    else {
        $targetName = "ssh:" + $Target
    }
    $lines += Invoke-ReadOnlySql $clusterSql
    $present = @($lines | Where-Object { $_ -like "database|*" } | ForEach-Object { $_.Substring(9) })
    $toRead = @($applicationDatabases | Where-Object { $present -contains $_ })
    if ($toRead.Count -gt 0) { $lines += Invoke-ReadOnlySql (Get-DatabaseSql $toRead) }
}
if (-not [string]::IsNullOrWhiteSpace($RawOutFile)) {
    [System.IO.File]::WriteAllLines($RawOutFile, [string[]]$lines, (New-Object System.Text.UTF8Encoding($false)))
}

# ---- parse ---------------------------------------------------------------------------------------------------------------
$admin = ""
$databasesPresent = New-Object System.Collections.Generic.List[string]
$registry = @{}
$roles = @{}
$connect = New-Object System.Collections.Generic.List[object]
$tables = [ordered]@{}
$policies = New-Object System.Collections.Generic.List[object]
$owners = New-Object System.Collections.Generic.List[object]
$secdef = New-Object System.Collections.Generic.List[string]
$databasesRead = New-Object System.Collections.Generic.List[string]

function Get-TableEntry([string]$Db, [string]$Table) {
    $key = "$Db/$Table"
    if (-not $tables.Contains($key)) {
        $tables[$key] = [ordered]@{ database = $Db; table = $Table; excluded = (Test-Excluded $Table); rls = $null; forced = $null
            tenantIsolation = $null; owner = ""; rowsByAgency = [ordered]@{}; emptyRows = 0; unknownRows = 0; totalRows = 0 }
    }
    return $tables[$key]
}

foreach ($raw in $lines) {
    $line = ([string]$raw).Trim()
    if ($line -eq "") { continue }
    if ($line -match '(^|:\s*)(ERROR|FATAL):') { $script:readErrors.Add($line); continue }
    $f = $line.Split("|")
    switch ($f[0]) {
        "admin" { $admin = $f[1] }
        "database" { $databasesPresent.Add($f[1]) }
        "registry" { $registry[$f[1].ToLowerInvariant()] = ($f[2] -eq "true") }
        "role" { $roles[$f[1]] = [ordered]@{ super = ($f[2] -eq "true"); bypassRls = ($f[3] -eq "true"); login = ($f[4] -eq "true") } }
        "connect" { $connect.Add([ordered]@{ role = $f[1]; database = $f[2]; allowed = ($f[3] -eq "true") }) }
        "table" {
            $t = Get-TableEntry $f[1] $f[2]
            $t.rls = ($f[3] -eq "true"); $t.forced = ($f[4] -eq "true"); $t.tenantIsolation = ($f[5] -eq "true"); $t.owner = $f[6]
        }
        "rows" {
            $t = Get-TableEntry $f[1] $f[2]
            $agency = $f[3].ToLowerInvariant()
            $count = [int64]$f[4]
            $label = if ($emptyTenantValues -contains $agency) { "(empty)" } else { $agency }
            $t.rowsByAgency[$label] = $count
            $t.totalRows += $count
        }
        "policy" {
            $policies.Add([ordered]@{ database = $f[1]; table = $f[2]; name = $f[3]; permissive = ($f[4] -eq "true"); command = $f[5]
                withCheck = $(if ($f.Count -gt 6) { $f[6] -eq "true" } else { $null })
                predicateOk = $(if ($f.Count -gt 7) { $f[7] -eq "true" } else { $null }) })
        }
        "done" { $databasesRead.Add($f[1]) }
        "owner" { $owners.Add([ordered]@{ database = $f[1]; owner = $f[2]; objects = [int64]$f[3] }) }
        "secdef" { $secdef.Add("$($f[1]):$($f[2])") }
    }
}

# ---- verdict -------------------------------------------------------------------------------------------------------------
$problems = New-Object System.Collections.Generic.List[object]
$exceptions = New-Object System.Collections.Generic.List[object]
function Add-Problem([string]$Kind, [string]$Where, [string]$Detail, [int64]$Count) {
    $problems.Add([ordered]@{ kind = $Kind; where = $Where; detail = $Detail; count = $Count })
}

if ($registry.Count -eq 0) { Add-Problem "registry" "hr_core_db.Tenants" "the registry of agencies is empty or unreadable" 0 }
foreach ($db in $applicationDatabases) {
    if (-not $databasesPresent.Contains($db)) { Add-Problem "database" $db "the application database is missing" 0 }
}

foreach ($key in @($tables.Keys)) {
    $t = $tables[$key]
    $where = "$($t.database).$($t.table)"
    foreach ($agency in @($t.rowsByAgency.Keys)) {
        $count = [int64]$t.rowsByAgency[$agency]
        if ($agency -eq "(empty)") { $t.emptyRows += $count }
        elseif (-not $registry.ContainsKey($agency)) { $t.unknownRows += $count }
    }
    if ($t.excluded) { continue }
    if ($t.rls -ne $true -or $t.forced -ne $true -or $t.tenantIsolation -ne $true) {
        Add-Problem "unprotected-table" $where "rls=$($t.rls) forced=$($t.forced) tenant_isolation(USING+WITH CHECK)=$($t.tenantIsolation)" 0
    }
    if ($t.owner -like "*_app") { Add-Problem "app-owns-table" $where "owned by $($t.owner)" 0 }
    if ($t.emptyRows -gt 0) {
        if ($technicalEmptyTables -contains $t.table) {
            $exceptions.Add([ordered]@{ where = $where; reason = "receipts the inbox wrote with the empty agency before PLAN-69 (P-14): counted, never changed"; emptyRows = $t.emptyRows })
        }
        else { Add-Problem "empty-agency-rows" $where "rows with an empty agency" $t.emptyRows }
    }
    if ($t.unknownRows -gt 0) { Add-Problem "unknown-agency-rows" $where "rows whose agency is not in hr_core_db.Tenants" $t.unknownRows }
}

foreach ($e in $script:readErrors) { Add-Problem "read-error" $targetName $e 0 }
# A live read must have reached the end of every application database it read (a database read only in part proves nothing).
if ([string]::IsNullOrWhiteSpace($RecordedInput)) {
    foreach ($db in $toRead) {
        if (-not $databasesRead.Contains($db)) { Add-Problem "read-incomplete" $db "the read did not reach the end of this database" 0 }
    }
}

foreach ($p in $policies) {
    $where = "$($p.database).$($p.table)"
    if ($namedPolicies -notcontains $p.name) { Add-Problem "unnamed-policy" $where "policy $($p.name)" 0; continue }
    if ($p.name -eq "tenant_isolation") {
        if ($p.predicateOk -eq $false) { Add-Problem "weak-policy" $where "tenant_isolation's USING and WITH CHECK are not TEN-002C's agency predicate" 0 }
        continue
    }
    $allowed = if ($p.name -eq "national_shared_read") { $nationalTables } else { $careersTables }
    if ($p.database -ne "hr_core_db" -or $allowed -notcontains $p.table) {
        Add-Problem "misplaced-policy" $where "$($p.name) on a table it does not belong to" 0
    }
    if (-not $p.permissive -or $p.command -ne "r" -or $p.withCheck -eq $true) {
        Add-Problem "misplaced-policy" $where "$($p.name) is not a PERMISSIVE SELECT-only policy (cmd=$($p.command))" 0
    }
}
foreach ($o in $owners) {
    if ($o.owner -like "*_app") { Add-Problem "app-owns-objects" $o.database "$($o.owner) owns objects" $o.objects }
}
foreach ($s in $secdef) {
    if ($namedSecurityDefiner -notcontains $s) { Add-Problem "security-definer" $s "SECURITY DEFINER function outside the named list" 0 }
}
foreach ($name in @($roles.Keys)) {
    $r = $roles[$name]
    if (($r.super -or $r.bypassRls) -and $name -ne $admin -and $name -ne $backupRole) {
        Add-Problem "privileged-role" $name "super=$($r.super) bypassrls=$($r.bypassRls)" 0
    }
}
if ($roles.ContainsKey($backupRole) -and $roles[$backupRole].super) { Add-Problem "privileged-role" $backupRole "hrm_backup is a superuser" 0 }
foreach ($app in $applications) {
    $role = "$($app.RoleBase)_app"
    if (-not $roles.ContainsKey($role)) { Add-Problem "app-role" $role "missing" 0; continue }
    $r = $roles[$role]
    if (-not $r.login) { Add-Problem "app-role" $role "cannot log in" 0 }
    foreach ($c in @($connect | Where-Object { $_.role -eq $role -and $allApplicationDatabases -contains $_.database })) {
        if ($c.database -eq $app.Database -and -not $c.allowed) { Add-Problem "app-role" $role "no CONNECT on its own database $($c.database)" 0 }
        if ($c.database -ne $app.Database -and $c.allowed) { Add-Problem "app-role" $role "CONNECT on another database $($c.database)" 0 }
    }
}

$ready = ($problems.Count -eq 0)
$agencyList = New-Object System.Collections.Generic.List[string]
foreach ($k in ($registry.Keys | Sort-Object)) { $agencyList.Add([string]$k) }
$problemList = $problems.ToArray()
$exceptionList = $exceptions.ToArray()
$tableList = New-Object System.Collections.Generic.List[object]
foreach ($k in @($tables.Keys)) { $tableList.Add($tables[$k]) }
$report = [ordered]@{
    tool = "ops069-rls-readiness"
    target = $targetName
    generatedAtUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    ready = $ready
    administrator = $admin
    agencies = $agencyList.ToArray()
    problems = $problemList
    technicalExceptions = $exceptionList
    tables = $tableList.ToArray()
    policies = $policies.ToArray()
    securityDefiner = $secdef.ToArray()
}
if (-not [string]::IsNullOrWhiteSpace($OutFile)) {
    $dir = Split-Path -Parent $OutFile
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [System.IO.File]::WriteAllText($OutFile, ($report | ConvertTo-Json -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
}

$tenantTables = @($tables.Values | Where-Object { -not $_.excluded })
$rowsTotal = 0; foreach ($t in $tenantTables) { $rowsTotal += $t.totalRows }
Write-Output ("ops069 readiness ({0}): {1} agencies in the registry, {2} tenant tables under row-level security ({3} rows), {4} excluded by name" -f `
        $targetName, $registry.Count, $tenantTables.Count, $rowsTotal, @($tables.Values | Where-Object { $_.excluded }).Count)
foreach ($e in $exceptions) { Write-Output ("TECHNICAL EXCEPTION: {0} empty-agency rows={1} ({2})" -f $e.where, $e.emptyRows, $e.reason) }
foreach ($p in $problems) {
    $suffix = if ($p.count -gt 0) { " count=$($p.count)" } else { "" }
    Write-Output ("NOT READY: {0} {1} {2}{3}" -f $p.kind, $p.where, $p.detail, $suffix)
}
if ($ready) { Write-Output "READY: no row with an empty or unknown agency, every tenant table protected, every role as it should be."; exit 0 }
Write-Output ("NOT READY: {0} problem(s)." -f $problems.Count)
exit 1
