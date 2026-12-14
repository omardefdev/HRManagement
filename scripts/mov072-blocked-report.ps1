<#
.SYNOPSIS
    PLAN-72 (P-8): a read-only report of the movement requests the old conflict gate was holding, and what the new rules say of each.

.DESCRIPTION
    The old gate (MovementWorkflowRules.HasConcurrentMovementConflict, removed by PLAN-72) refused to execute an approved transfer, to
    activate an approved secondment or to execute an approved loan whenever the employee had any other transfer approved or executed,
    or any other secondment or loan approved or active - with no dates. This report lists those requests ("held"), and for each one
    applies the new table (MovementConflictRules: D-72-1 and D-72-2) on the decision's date (the earlier of today and the request's
    first day): FREE when nothing open conflicts with it any more, CONFLICT with the rule and the other movement's kind and reference
    otherwise. It also lists the temporary movements (secondment, loan, delegation) approved or active whose end date has passed and
    that nobody closed (MOV-E decides who closes them), and reads the database's last word of migration MOV072.

    It changes nothing and re-executes nothing: it reads hr_movements_db as hrm_backup (read-only, across agencies) through psql
    inside the PostgreSQL container. The people who own the requests decide what to do with them.

.PARAMETER Target
    hrm-vps (the demo server over ssh) or local (the local acceptance stack, compose project hrm-acceptance).

.PARAMETER OutDir
    Where the report's JSON and text go (under artifacts/, never committed).

.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/mov072-blocked-report.ps1 -Target hrm-vps -OutDir artifacts/plan72/vps
#>
param(
    [ValidateSet('hrm-vps', 'local')]
    [string]$Target = 'local',
    [string]$SshHost = 'hrm-vps',
    [string]$Container = '',
    [string]$OutDir = 'artifacts/plan72/report'
)

$ErrorActionPreference = 'Stop'

$sql = @'
\pset footer off
WITH mv AS (
    SELECT 'transfer'::text AS kind, "Id" AS id, "TenantId" AS t, "EmployeeId" AS e, "Status" AS s, "IsCancelled" AS c,
           "EffectiveDate" AS d1, NULL::date AS d2x, "SourceLegalRegimeId" AS src, "TargetLegalRegimeId" AS tgt
      FROM "TransferRequests"
    UNION ALL SELECT 'secondment', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "StartDate", "EndDate" + 1, NULL, NULL FROM "SecondmentRequests"
    UNION ALL SELECT 'loan', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "StartDate", "EndDate" + 1, NULL, NULL FROM "LoanAssignmentRequests"
    UNION ALL SELECT 'delegation', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "StartDate", "EndDate" + 1, NULL, NULL FROM "DelegationRequests"
    UNION ALL SELECT 'promotion', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "EffectiveDate", NULL, "SourceLegalRegimeId", NULL FROM "PromotionRequests"
), today AS (
    SELECT (now() AT TIME ZONE 'utc')::date AS d
), held AS (
    SELECT h.* FROM mv h
     WHERE NOT h.c AND h.s = 1 AND h.kind IN ('transfer', 'secondment', 'loan')
       AND EXISTS (SELECT 1 FROM mv o WHERE o.t = h.t AND o.e = h.e AND o.id <> h.id AND NOT o.c
                     AND ((o.kind = 'transfer' AND o.s IN (1, 4)) OR (o.kind IN ('secondment', 'loan') AND o.s IN (1, 2))))
), pairs AS (
    SELECT h.id AS hid, o.kind AS okind, o.id AS oid,
           CASE
               WHEN h.kind = 'transfer' AND o.kind = 'transfer' THEN 'TwoOpenTransfers'
               WHEN h.kind IN ('secondment', 'loan', 'delegation') AND o.kind IN ('secondment', 'loan', 'delegation')
                    AND h.d1 < COALESCE(o.d2x, 'infinity'::date) AND o.d1 < COALESCE(h.d2x, 'infinity'::date) THEN 'OverlappingTemporaryPeriods'
               WHEN ((h.kind = 'transfer' AND o.kind IN ('secondment', 'loan', 'delegation')) OR (h.kind IN ('secondment', 'loan', 'delegation') AND o.kind = 'transfer'))
                    AND h.d1 < COALESCE(o.d2x, 'infinity'::date) AND o.d1 < COALESCE(h.d2x, 'infinity'::date) THEN 'TransferMeetsTemporary'
               WHEN (o.kind = 'promotion' AND h.kind = 'transfer' AND COALESCE(h.tgt, '') <> '' AND lower(h.tgt) <> lower(COALESCE(h.src, '')))
                 OR (h.kind = 'promotion' AND o.kind = 'transfer' AND COALESCE(o.tgt, '') <> '' AND lower(o.tgt) <> lower(COALESCE(o.src, ''))) THEN 'PromotionMeetsCrossRegimeTransfer'
           END AS rule
      FROM held h
      JOIN mv o ON o.t = h.t AND o.e = h.e AND o.id <> h.id AND NOT o.c
     CROSS JOIN today
     WHERE (o.kind = 'transfer' AND o.s = 1)
        OR (o.kind = 'promotion' AND o.s IN (0, 1))
        OR (o.kind IN ('secondment', 'loan', 'delegation') AND o.s IN (1, 2) AND o.d2x > LEAST(today.d, h.d1))
)
SELECT 'HELD|' || h.kind || '|' || upper(left(replace(h.id::text, '-', ''), 8)) || '|' || h.id || '|' || h.t || '|' || h.e || '|' || h.s
       || '|' || h.d1 || '|' || COALESCE((h.d2x - 1)::text, '') || '|'
       || CASE WHEN EXISTS (SELECT 1 FROM pairs p WHERE p.hid = h.id AND p.rule IS NOT NULL) THEN 'CONFLICT' ELSE 'FREE' END || '|'
       || COALESCE((SELECT string_agg(p.rule || ':' || p.okind || ':' || upper(left(replace(p.oid::text, '-', ''), 8)), ';' ORDER BY p.okind, p.oid)
                      FROM pairs p WHERE p.hid = h.id AND p.rule IS NOT NULL), '')
  FROM held h ORDER BY h.kind, h.id;
WITH mv AS (
    SELECT 'secondment'::text AS kind, "Id" AS id, "TenantId" AS t, "EmployeeId" AS e, "Status" AS s, "IsCancelled" AS c, "StartDate" AS d1, "EndDate" AS d2 FROM "SecondmentRequests"
    UNION ALL SELECT 'loan', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "StartDate", "EndDate" FROM "LoanAssignmentRequests"
    UNION ALL SELECT 'delegation', "Id", "TenantId", "EmployeeId", "Status", "IsCancelled", "StartDate", "EndDate" FROM "DelegationRequests"
)
SELECT 'EXPIRED|' || kind || '|' || upper(left(replace(id::text, '-', ''), 8)) || '|' || id || '|' || t || '|' || e || '|' || s || '|' || d1 || '|' || d2
  FROM mv WHERE NOT c AND s IN (1, 2) AND d2 < (now() AT TIME ZONE 'utc')::date ORDER BY kind, id;
SELECT 'TWO_OPEN_TRANSFERS|' || count(*) FROM (SELECT "TenantId", "EmployeeId" FROM "TransferRequests" WHERE "Status" = 1 AND NOT "IsCancelled" GROUP BY 1, 2 HAVING count(*) > 1) x;
SELECT 'INDEX|' || count(*) FROM pg_indexes WHERE indexname = 'UX_TransferRequests_OneOpenPerEmployee';
SELECT 'CONSTRAINTS|' || count(*) FROM pg_constraint WHERE conname IN ('EX_SecondmentRequests_OpenPeriodPerEmployee', 'EX_LoanAssignmentRequests_OpenPeriodPerEmployee', 'EX_DelegationRequests_OpenPeriodPerEmployee');
SELECT 'READ_AS|' || current_user || '|' || (SELECT rolsuper FROM pg_roles WHERE rolname = current_user);
'@

function Invoke-ReportSql([string]$Text) {
    if ($Target -eq 'hrm-vps') {
        $name = if ($Container) { $Container } else { 'hrm-postgresql' }
        $out = $Text | & ssh -o BatchMode=yes $SshHost "docker exec -i $name psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup -d hr_movements_db"
    }
    else {
        $name = $Container
        if (-not $name) {
            $name = (& docker ps --filter 'label=com.docker.compose.project=hrm-acceptance' --filter 'label=com.docker.compose.service=postgresql' --format '{{.Names}}' | Select-Object -First 1)
        }
        if (-not $name) { throw 'No running PostgreSQL container of the acceptance stack (compose project hrm-acceptance).' }
        $out = $Text | & docker exec -i $name psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup -d hr_movements_db
    }
    if ($LASTEXITCODE -ne 0) { throw "psql failed on $Target (exit $LASTEXITCODE)" }
    return @($out)
}

$lines = Invoke-ReportSql $sql
$held = New-Object System.Collections.Generic.List[object]
$expired = New-Object System.Collections.Generic.List[object]
$facts = @{}
foreach ($line in $lines) {
    $p = ([string]$line).Split('|')
    switch ($p[0]) {
        'HELD' {
            $conflicts = @()
            if ($p.Length -gt 10 -and $p[10]) {
                $conflicts = @($p[10].Split(';') | ForEach-Object { $c = $_.Split(':'); [ordered]@{ rule = $c[0]; kind = $c[1]; reference = $c[2] } })
            }
            $held.Add([ordered]@{
                kind = $p[1]; reference = $p[2]; id = $p[3]; tenantId = $p[4]; employeeId = $p[5]; status = [int]$p[6]
                firstDay = $p[7]; lastDay = $p[8]; verdict = $p[9]; conflicts = $conflicts
            })
        }
        'EXPIRED' {
            $expired.Add([ordered]@{
                kind = $p[1]; reference = $p[2]; id = $p[3]; tenantId = $p[4]; employeeId = $p[5]; status = [int]$p[6]; firstDay = $p[7]; lastDay = $p[8]
            })
        }
        default { if ($p[0]) { $facts[$p[0]] = ($p[1..($p.Length - 1)] -join '|') } }
    }
}

$heldItems = @($held | ForEach-Object { $_ })
$expiredItems = @($expired | ForEach-Object { $_ })
$summary = [ordered]@{
    target              = $Target
    readAt              = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    readAs              = $facts['READ_AS']
    held                = $heldItems.Count
    heldByKind          = [ordered]@{
        transfer   = @($heldItems | Where-Object { $_.kind -eq 'transfer' }).Count
        secondment = @($heldItems | Where-Object { $_.kind -eq 'secondment' }).Count
        loan       = @($heldItems | Where-Object { $_.kind -eq 'loan' }).Count
    }
    free                = @($heldItems | Where-Object { $_.verdict -eq 'FREE' }).Count
    stillInConflict     = @($heldItems | Where-Object { $_.verdict -eq 'CONFLICT' }).Count
    expiredNotClosed    = $expiredItems.Count
    twoOpenTransfers    = [int]$facts['TWO_OPEN_TRANSFERS']
    oneOpenTransferIndex = [int]$facts['INDEX']
    periodConstraints   = [int]$facts['CONSTRAINTS']
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$file = Join-Path $OutDir "mov072-blocked-report-$Target-$stamp.json"
[ordered]@{ summary = $summary; held = $heldItems; expiredNotClosed = $expiredItems } | ConvertTo-Json -Depth 6 | Set-Content -Path $file -Encoding UTF8

Write-Output ("PLAN-72 report of held requests ({0}): held {1} (transfer {2}, secondment {3}, loan {4}); free now {5}; still in conflict {6}; expired temporary movements not closed {7}; employees with two open transfers {8}; index {9}; period constraints {10}; read as {11}" -f `
    $Target, $summary.held, $summary.heldByKind.transfer, $summary.heldByKind.secondment, $summary.heldByKind.loan, $summary.free,
    $summary.stillInConflict, $summary.expiredNotClosed, $summary.twoOpenTransfers, $summary.oneOpenTransferIndex, $summary.periodConstraints, $summary.readAs)
foreach ($item in $heldItems) {
    $why = if ($item.conflicts.Count -gt 0) { ' with ' + (($item.conflicts | ForEach-Object { "$($_.rule) $($_.kind) $($_.reference)" }) -join ', ') } else { '' }
    Write-Output ("  {0} {1} employee {2} status {3}: {4}{5}" -f $item.kind, $item.reference, $item.employeeId, $item.status, $item.verdict, $why)
}
Write-Output "Report: $file"
