#!/usr/bin/env bash
# OPS-003: prove a backup can actually be restored, not merely that a file exists.
#
# verify-backup-catalog.sh only checks catalogue freshness and checksums, which says nothing about
# whether the dump restores or whether the restored data is intact. A backup that has never been
# restored is not a backup. This script restores into a throwaway database and asserts the result.
#
# Usage:
#   ./scripts/verify-restore.sh --file backups/postgres/payroll_db-2026-08-01.dump --expect-table "PayrollRuns"
#
# Env: PGHOST PGPORT PGUSER PGPASSWORD (an admin role able to CREATE/DROP DATABASE).
#
# PLAN-70 (P-7): --system verifies a whole restored system against its manifest (scripts/ops070-restore.sh runs it inside
# the hr-backup image, on the restored project's data network, as hrm_backup):
#   verify-restore.sh --system --manifest <set>/manifest.json --out <file.json> [--phase restored|started]
#                     [--expect-posture least-privilege|demo] [--admin-user <name>]
#   - every table's row count against the manifest: equal after the databases step (--phase restored); after the start
#     (--phase started) no table may hold fewer rows than the manifest (the tables that grew are listed, not failed);
#   - the cross-service references (payroll's salary lines and the custody assignments to HR.Core's employees), with the
#     in-flight rule: the dumps run one after another, so a reference created after the earliest dump began and missing from
#     HR.Core's dump is "in flight" (reported); an older one is a failure;
#   - every table with a TenantId column has row security ENABLE + FORCE and at least one policy (TEN-002C);
#   - --phase started: the applications' connections use their <svc>_app roles (least-privilege) or the administrator
#     (the demo posture), as the snapshot's posture says.
# The single-dump mode below (--file) stays for its callers.
set -euo pipefail

verify_system() {
  local manifest="" out="" phase="restored" posture="" admin="" fail=0
  while [[ $# -gt 0 ]]; do
    case "$1" in
      --system) shift ;;
      --manifest) manifest="$2"; shift 2 ;;
      --out) out="$2"; shift 2 ;;
      --phase) phase="$2"; shift 2 ;;
      --expect-posture) posture="$2"; shift 2 ;;
      --admin-user) admin="$2"; shift 2 ;;
      *) echo "Unknown arg: $1" >&2; exit 2 ;;
    esac
  done
  [[ -f "${manifest}" && -n "${out}" ]] || { echo "Usage: $0 --system --manifest M --out R.json [--phase restored|started]" >&2; exit 2; }
  command -v jq >/dev/null || { echo "FAIL: --system needs jq (run it in the hr-backup image)" >&2; exit 2; }
  local q=(psql -X -q -At -v ON_ERROR_STOP=1)
  local work; work="$(mktemp -d)"
  local counts_rows=() db expected got mism=0 grown=0 tables=0
  : > "${work}/mismatches.jsonl"; : > "${work}/grown.jsonl"; : > "${work}/rls.jsonl"
  for db in $(jq -r '.databases[].name' "${manifest}"); do
    "${q[@]}" -d "${db}" -F $'\t' > "${work}/${db}.tsv" <<'SQL'
SELECT n.nspname, c.relname,
       (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', n.nspname, c.relname), false, true, '')))[1]::text::bigint
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
 WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema')
   AND n.nspname NOT LIKE 'pg\_toast%' AND n.nspname NOT LIKE 'pg\_temp%'
 ORDER BY 1, 2;
SQL
    jq -c --arg db "${db}" --rawfile now "${work}/${db}.tsv" '
      (.databases[] | select(.name == $db) | .tables | map({key: "\(.schema).\(.table)", value: .rows}) | from_entries) as $want
      | ($now | split("\n") | map(select(length > 0) | split("\t") | {key: "\(.[0]).\(.[1])", value: (.[2] | tonumber)}) | from_entries) as $got
      | [($want | keys[]), ($got | keys[])] | unique[]
      | {db: $db, table: ., want: ($want[.] // null), got: ($got[.] // null)}' "${manifest}" > "${work}/${db}.cmp.jsonl"
    tables=$((tables + $(wc -l < "${work}/${db}.cmp.jsonl")))
    if [[ "${phase}" == "restored" ]]; then
      jq -c 'select(.want != .got)' "${work}/${db}.cmp.jsonl" >> "${work}/mismatches.jsonl"
    else
      jq -c 'select(.want != null and (.got == null or .got < .want))' "${work}/${db}.cmp.jsonl" >> "${work}/mismatches.jsonl"
      jq -c 'select(.want == null or (.got != null and .got > .want))' "${work}/${db}.cmp.jsonl" >> "${work}/grown.jsonl"
    fi
    # TEN-002C: every table with a TenantId column is under ENABLE + FORCE row security with a policy, except the tables
    # excluded by name (global by design) and MassTransit's own: the list of TenantRlsExclusions.cs (a unit test compares them).
    "${q[@]}" -d "${db}" -F $'\t' > "${work}/${db}.rls.tsv" <<'SQL' || { echo "row security of ${db} could not be read" >&2; fail=1; }
SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity, (SELECT count(*) FROM pg_policy p WHERE p.polrelid = c.oid)
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
 WHERE c.relkind IN ('r', 'p') AND n.nspname = 'public'
   AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'TenantId' AND NOT a.attisdropped)
   AND c.relname NOT IN ('Tenants', 'TenantAssignmentRules', 'TenantQuarantineEntries', 'SodRules', 'ConflictingRolePairs', 'AuditLogs', 'EntityAuditLogs')
   AND c.relname !~ '^(InboxState|OutboxState|OutboxMessage)'
 ORDER BY 1;
SQL
    while IFS=$'\t' read -r t ena force pol; do
      [[ -n "${t}" ]] || continue
      if [[ "${ena}" != "t" || "${force}" != "t" || "${pol}" == "0" ]]; then
        jq -cn --arg db "${db}" --arg t "${t}" --arg e "${ena}" --arg f "${force}" --arg p "${pol}" '{db:$db, table:$t, enable:$e, force:$f, policies:($p|tonumber)}' >> "${work}/rls.jsonl"
      fi
    done < "${work}/${db}.rls.tsv"
  done
  mism="$(wc -l < "${work}/mismatches.jsonl")"; grown="$(wc -l < "${work}/grown.jsonl")"
  local rls_bad; rls_bad="$(wc -l < "${work}/rls.jsonl")"
  [[ "${mism}" -eq 0 ]] || fail=1
  [[ "${rls_bad}" -eq 0 ]] || fail=1

  # Cross-service references, with the in-flight rule (the earliest dump start of the set).
  local earliest; earliest="$(jq -r '[.databases[].dumpStartedUtc] | min' "${manifest}")"
  if ! "${q[@]}" -d hr_core_db -c 'SELECT "Id"::text FROM public."Employees"' > "${work}/employees.raw" 2> "${work}/employees.err"; then
    echo "hr_core_db's employees could not be read: $(tail -1 "${work}/employees.err")" >&2; fail=1; : > "${work}/employees.raw"
  fi
  sort "${work}/employees.raw" > "${work}/employees.txt"
  : > "${work}/refs.jsonl"
  local spec rdb rtable has_created
  for spec in 'payroll_db|SalaryLines' 'admin_db|AssetAssignments'; do
    rdb="${spec%%|*}"; rtable="${spec#*|}"
    if [[ "$("${q[@]}" -d "${rdb}" -c "SELECT to_regclass('public.\"${rtable}\"') IS NOT NULL" 2>/dev/null)" != "t" ]]; then
      jq -cn --arg d "${rdb}" --arg t "${rtable}" '{db:$d, table:$t, checked:0, orphans:0, inFlight:0, note:"table absent"}' >> "${work}/refs.jsonl"
      continue
    fi
    has_created="$("${q[@]}" -d "${rdb}" -c "SELECT count(*) FROM pg_attribute WHERE attrelid = 'public.\"${rtable}\"'::regclass AND attname = 'CreatedAt' AND NOT attisdropped")"
    if [[ "${has_created}" == "1" ]]; then
      "${q[@]}" -d "${rdb}" -F $'\t' -c "SELECT DISTINCT \"EmployeeId\"::text, max(\"CreatedAt\") OVER (PARTITION BY \"EmployeeId\") FROM public.\"${rtable}\" WHERE \"EmployeeId\" IS NOT NULL" > "${work}/ref.tsv"
    else
      "${q[@]}" -d "${rdb}" -F $'\t' -c "SELECT DISTINCT \"EmployeeId\"::text, NULL FROM public.\"${rtable}\" WHERE \"EmployeeId\" IS NOT NULL" > "${work}/ref.tsv"
    fi
    local checked orphans=0 inflight=0 id created
    checked="$(wc -l < "${work}/ref.tsv")"
    while IFS=$'\t' read -r id created; do
      [[ -n "${id}" ]] || continue
      if ! grep -qxF "${id}" "${work}/employees.txt"; then
        if [[ -n "${created}" && "$(date -u -d "${created}Z" +%s 2>/dev/null || date -u -d "${created}" +%s)" -ge "$(date -u -d "${earliest}" +%s)" ]]; then
          inflight=$((inflight + 1))
        else
          orphans=$((orphans + 1))
        fi
      fi
    done < "${work}/ref.tsv"
    jq -cn --arg d "${rdb}" --arg t "${rtable}" --argjson c "${checked}" --argjson o "${orphans}" --argjson f "${inflight}" \
      '{db:$d, table:$t, checked:$c, orphans:$o, inFlight:$f}' >> "${work}/refs.jsonl"
    [[ "${orphans}" -eq 0 ]] || fail=1
  done
  # The single-database checks of verify-restore-relationships.sql, on each restored database.
  local here; here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  : > "${work}/relsql.jsonl"
  if [[ -f "${here}/verify-restore-relationships.sql" ]]; then
    for db in $(jq -r '.databases[].name' "${manifest}"); do
      if "${q[@]}" -d "${db}" -f "${here}/verify-restore-relationships.sql" > "${work}/rel-${db}.log" 2>&1; then
        jq -cn --arg d "${db}" '{db:$d, ok:true}' >> "${work}/relsql.jsonl"
      else
        jq -cn --arg d "${db}" --arg m "$(tail -1 "${work}/rel-${db}.log")" '{db:$d, ok:false, message:$m}' >> "${work}/relsql.jsonl"; fail=1
      fi
    done
  fi

  # Connections of the started applications: their roles, in the snapshot's posture.
  : > "${work}/connections.jsonl"
  if [[ "${phase}" == "started" ]]; then
    "${q[@]}" -d postgres -F $'\t' -c "SELECT datname, usename, count(*) FROM pg_stat_activity WHERE datname IS NOT NULL AND usename IS NOT NULL AND backend_type = 'client backend' AND pid <> pg_backend_pid() GROUP BY 1, 2 ORDER BY 1, 2" \
      | while IFS=$'\t' read -r d u n; do
          local okc=true
          case "${posture}" in
            least-privilege) [[ "${u}" == *_app || "${u}" == "keycloak" || "${u}" == "hrm_backup" ]] || okc=false ;;
            demo) [[ "${u}" == *_app || "${u}" == "${admin}" || "${u}" == "keycloak" || "${u}" == "hrm_backup" ]] || okc=false ;;
          esac
          jq -cn --arg d "${d}" --arg u "${u}" --argjson n "${n}" --argjson ok "${okc}" '{db:$d, role:$u, connections:$n, expected:$ok}'
        done > "${work}/connections.jsonl"
    if jq -e 'select(.expected == false)' "${work}/connections.jsonl" > /dev/null 2>&1 && [[ -n "$(jq -c 'select(.expected == false)' "${work}/connections.jsonl")" ]]; then fail=1; fi
  fi

  jq -n --arg phase "${phase}" --argjson tables "${tables}" --argjson ok "$([[ ${fail} -eq 0 ]] && echo true || echo false)" \
    --slurpfile mism "${work}/mismatches.jsonl" --slurpfile grown "${work}/grown.jsonl" --slurpfile rls "${work}/rls.jsonl" \
    --slurpfile refs "${work}/refs.jsonl" --slurpfile relsql "${work}/relsql.jsonl" --slurpfile conns "${work}/connections.jsonl" \
    --arg earliest "${earliest}" \
    '{phase:$phase, ok:$ok, tablesCompared:$tables, countMismatches:$mism, tablesGrown:$grown, rlsProblems:$rls,
      relationships:{earliestDumpStartUtc:$earliest, references:$refs, perDatabase:$relsql}, connections:$conns}' > "${out}"
  rm -rf "${work}"
  if [[ "${fail}" -eq 0 ]]; then
    echo "verify-restore --system (${phase}): OK — ${tables} tables, ${grown} grew since the snapshot"
  else
    echo "verify-restore --system (${phase}): FAILED — ${mism} count mismatch(es), ${rls_bad} table(s) without ENABLE+FORCE+policy, see ${out}" >&2
  fi
  return "${fail}"
}

if [[ "${1:-}" == "--system" ]]; then
  verify_system "$@"
  exit $?
fi

HOST="${PGHOST:-localhost}"
PORT="${PGPORT:-5432}"
USER_NAME="${PGUSER:?PGUSER required (an administrator able to CREATE/DROP DATABASE)}"
DUMP_FILE=""
EXPECT_TABLES=()
MIN_ROWS=1
KEEP=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --file) DUMP_FILE="$2"; shift 2 ;;
    --expect-table) EXPECT_TABLES+=("$2"); shift 2 ;;
    --min-rows) MIN_ROWS="$2"; shift 2 ;;
    --keep) KEEP=1; shift ;;
    *) echo "Unknown arg: $1" >&2; exit 2 ;;
  esac
done

if [[ -z "${DUMP_FILE}" ]]; then
  echo "Usage: $0 --file DUMP [--expect-table T]... [--min-rows N] [--keep]" >&2
  exit 2
fi
if [[ ! -f "${DUMP_FILE}" ]]; then
  echo "FAIL: dump not found: ${DUMP_FILE}" >&2
  exit 1
fi
if [[ -z "${PGPASSWORD:-}" ]]; then
  echo "FAIL: PGPASSWORD required" >&2
  exit 1
fi

DRILL_DB="restore_verify_$(date -u +%Y%m%d%H%M%S)_$$"
started_at=$(date -u +%s)

cleanup() {
  if [[ "${KEEP}" -eq 0 ]]; then
    psql -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d postgres -q \
      -c "DROP DATABASE IF EXISTS \"${DRILL_DB}\" WITH (FORCE);" >/dev/null 2>&1 || echo "verify-restore: WARNING the scratch database ${DRILL_DB} could not be dropped" >&2
  fi
}
trap cleanup EXIT

echo "Restoring ${DUMP_FILE} into ${DRILL_DB} ..."
psql -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d postgres -q \
  -c "CREATE DATABASE \"${DRILL_DB}\";"

if ! pg_restore --no-owner --no-privileges \
  -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d "${DRILL_DB}" "${DUMP_FILE}"; then
  echo "FAIL: pg_restore reported errors for ${DUMP_FILE}" >&2
  exit 1
fi

# A restore that produces an empty schema is a failed restore, however cleanly it exited.
table_count=$(psql -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d "${DRILL_DB}" -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='public';")
if [[ "${table_count}" -eq 0 ]]; then
  echo "FAIL: restored database has no tables in schema public." >&2
  exit 1
fi
echo "OK: ${table_count} table(s) restored."

for table in "${EXPECT_TABLES[@]:-}"; do
  [[ -z "${table}" ]] && continue
  exists=$(psql -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d "${DRILL_DB}" -tAc \
    "SELECT to_regclass('public.\"${table}\"') IS NOT NULL;")
  if [[ "${exists}" != "t" ]]; then
    echo "FAIL: expected table '${table}' missing from restored database." >&2
    exit 1
  fi

  rows=$(psql -h "${HOST}" -p "${PORT}" -U "${USER_NAME}" -d "${DRILL_DB}" -tAc \
    "SELECT count(*) FROM public.\"${table}\";")
  if [[ "${rows}" -lt "${MIN_ROWS}" ]]; then
    echo "FAIL: table '${table}' restored with ${rows} row(s); expected at least ${MIN_ROWS}." >&2
    exit 1
  fi
  echo "OK: ${table} restored with ${rows} row(s)."
done

finished_at=$(date -u +%s)
rto_seconds=$(( finished_at - started_at ))

# RTO is an output of the drill, not something an operator types in afterwards.
echo "PASS: restore verified from ${DUMP_FILE}"
echo "measured_restore_seconds=${rto_seconds}"
