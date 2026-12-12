#!/usr/bin/env bash
# PLAN-70 (P-4): the one rule that says whether the single host's nightly backup is healthy. The container's health check
# (--health), the smoke (scripts/vps/smoke.ps1 / deploy/vps/smoke.sh, --json) and the tests call it; nothing else decides.
#
#   backup-nightly FAILS when
#     - the last run failed (any step: provider, stage, verify, snapshot, offsite is NOT a failure of the run, retention,
#       check), or its line cannot be read;
#     - the last ok run is older than --max-age-hours (default 26: one nightly cycle and two hours);
#     - no run ever succeeded and the service started more than --max-age-hours ago (state.json firstStartUtc), or there is
#       neither a catalog nor a state file.
#   backup-nightly is NO-BACKUP-YET (not a failure) when no run has finished and the service started less than
#     --max-age-hours ago: right after the first deploy, before the first run.
#   backup-offsite is OK (the last ok run copied its snapshot off the server), NOT-CONFIGURED (no off-site repository),
#     or FAILED (the copy of the last ok run failed). It fails the exit code only with --require-offsite (a pilot).
#
# Usage: verify-backup-catalog.sh [--catalog F] [--state F] [--max-age-hours N] [--require-offsite] [--health] [--json]
#                                 [--now 2026-12-11T00:00:00Z]
# Exit: 0 healthy (or no backup yet), 1 not healthy (the reason is printed), 2 usage.
# --health: exit 0/1 only, one line (the container's HEALTHCHECK). --json: one JSON object
#   {"nightly":{"status","detail"},"offsite":{"status","detail"},"lastOk":{...}|null,"lastRun":{...}|null}.
# It prints no secret: the catalog holds none (scripts/lib/ops070-catalog.sh).
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
if [ -f "$HERE/lib/ops070-catalog.sh" ]; then
  # shellcheck source=lib/ops070-catalog.sh
  source "$HERE/lib/ops070-catalog.sh"
else
  # shellcheck source=/dev/null
  source "${HRM_BACKUP_HOME:-/opt/hrm-backup}/lib/ops070-catalog.sh"
fi

MAX_AGE_HOURS="${BACKUP_MAX_AGE_HOURS:-26}"
REQUIRE_OFFSITE=0
MODE=text
NOW=""
while [ $# -gt 0 ]; do
  case "$1" in
    --catalog) export BACKUP_CATALOG_PATH="${2:?--catalog needs a path}"; shift 2;;
    --state) export BACKUP_STATE_PATH="${2:?--state needs a path}"; shift 2;;
    --max-age-hours) MAX_AGE_HOURS="${2:?--max-age-hours needs a number}"; shift 2;;
    --require-offsite) REQUIRE_OFFSITE=1; shift;;
    --health) MODE=health; shift;;
    --json) MODE=json; shift;;
    --now) NOW="${2:?--now needs a UTC time}"; shift 2;;
    *) echo "verify-backup-catalog: unknown option $1" >&2; exit 2;;
  esac
done
[[ "$MAX_AGE_HOURS" =~ ^[0-9]+$ ]] || { echo "verify-backup-catalog: --max-age-hours must be a whole number" >&2; exit 2; }

now_epoch="$(date -u +%s)"
if [ -n "$NOW" ]; then now_epoch="$(ops070_epoch "$NOW")"; fi
max_age=$((MAX_AGE_HOURS * 3600))
catalog="$(ops070_catalog_path)"
age_text() { printf '%dh%02dm' $(( $1 / 3600 )) $(( ($1 % 3600) / 60 )); }

nightly_status="" nightly_detail="" offsite_status="" offsite_detail=""
last="$(ops070_catalog_last)"
last_ok="$(ops070_catalog_last_ok)"
first_start="$(ops070_first_start)"

if [ -n "$last" ] && ! jq -e . >/dev/null 2>&1 <<< "$last"; then
  nightly_status=FAIL; nightly_detail="the catalog's last line cannot be read ($catalog)"
elif [ -n "$last" ] && [ "$(jq -r '.status // empty' <<< "$last")" != "ok" ]; then
  nightly_status=FAIL
  nightly_detail="last run $(jq -r '.runId // "?"' <<< "$last") $(jq -r '.status // "without a status"' <<< "$last") at step $(jq -r '.failedStep // "?"' <<< "$last"): $(jq -r '.reason // "no reason recorded"' <<< "$last")"
elif [ -n "$last_ok" ]; then
  ok_epoch="$(ops070_epoch "$(jq -r '.finishedUtc // empty' <<< "$last_ok")")"
  age=$((now_epoch - ok_epoch))
  if [ "$ok_epoch" -le 0 ]; then
    nightly_status=FAIL; nightly_detail="the last ok run has no readable finishedUtc"
  elif [ "$age" -gt "$max_age" ]; then
    nightly_status=FAIL; nightly_detail="the last ok run $(jq -r '.runId' <<< "$last_ok") finished $(age_text "$age") ago (max ${MAX_AGE_HOURS}h)"
  else
    nightly_status=OK
    nightly_detail="last ok run $(jq -r '.runId' <<< "$last_ok") $(age_text "$age") ago, snapshot $(jq -r '.snapshotId // "?"' <<< "$last_ok" | cut -c1-8), $(jq -r '.databases // 0' <<< "$last_ok") databases, $(jq -r '.volumes // 0' <<< "$last_ok") volumes"
  fi
elif [ -n "$first_start" ]; then
  fs_epoch="$(ops070_epoch "$first_start")"
  since=$((now_epoch - fs_epoch))
  if [ "$fs_epoch" -gt 0 ] && [ "$since" -le "$max_age" ]; then
    nightly_status=NO-BACKUP-YET; nightly_detail="no backup yet: the service started $(age_text "$since") ago (first run due at the schedule, or run backup-now)"
  else
    nightly_status=FAIL; nightly_detail="no backup ever succeeded since the service started at $first_start (max ${MAX_AGE_HOURS}h)"
  fi
else
  nightly_status=FAIL; nightly_detail="no catalog ($catalog) and no state file: the backup service never ran here"
fi

if [ -z "$last_ok" ]; then
  offsite_status=NONE; offsite_detail="no ok run yet"
else
  case "$(jq -r '.offsite // "not-configured"' <<< "$last_ok")" in
    ok) offsite_status=OK; offsite_detail="snapshot copied off the server ($(jq -r '.offsiteSnapshotId // "?"' <<< "$last_ok" | cut -c1-8))";;
    not-configured) offsite_status=NOT-CONFIGURED; offsite_detail="no off-site repository is configured (BACKUP_OFFSITE_REPOSITORY; D-OPS-5: the owner names the provider)";;
    *) offsite_status=FAILED; offsite_detail="the off-site copy of run $(jq -r '.runId' <<< "$last_ok") failed: $(jq -r '.offsiteReason // "no reason recorded"' <<< "$last_ok")";;
  esac
fi

rc=0
[ "$nightly_status" = "FAIL" ] && rc=1
if [ "$REQUIRE_OFFSITE" = "1" ] && [ "$offsite_status" != "OK" ]; then rc=1; fi

case "$MODE" in
  health)
    echo "backup-nightly: $nightly_status $nightly_detail"
    exit "$rc";;
  json)
    jq -cn --arg ns "$nightly_status" --arg nd "$nightly_detail" --arg os "$offsite_status" --arg od "$offsite_detail" \
      --argjson lastOk "${last_ok:-null}" --argjson requireOffsite "$REQUIRE_OFFSITE" \
      --argjson lastRun "$( [ -n "$last" ] && jq -c . <<< "$last" 2>/dev/null || echo null)" \
      '{nightly:{status:$ns, detail:$nd}, offsite:{status:$os, detail:$od, required:($requireOffsite == 1)}, lastOk:$lastOk, lastRun:$lastRun}'
    exit "$rc";;
  *)
    echo "backup-nightly: $nightly_status $nightly_detail"
    echo "backup-offsite: $offsite_status $offsite_detail"
    if [ "$rc" -eq 0 ]; then echo "verify-backup-catalog: OK"; else echo "verify-backup-catalog: FAILED"; fi
    exit "$rc";;
esac
