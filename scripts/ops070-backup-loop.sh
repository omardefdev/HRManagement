#!/usr/bin/env bash
# PLAN-70 (P-4): the schedule of the hrm-backup service (the image's entrypoint). No host cron: the container's own loop.
#   - At start: writes state.json once (the health rule's "first day"); if a scheduled time passed since the last run's
#     start while the service was down (and after it first started), and the last ok run is older than 24 h or there is
#     none, it runs at once (trigger startup-catch-up).
#   - Then it sleeps until the next BACKUP_SCHEDULE (HH:MM, the server's local time, /etc/localtime), runs
#     scripts/ops070-backup.sh (trigger schedule), and starts again. The sleep re-reads the clock every minute, so a clock
#     change or a host suspend does not skip a day.
#   - A run's failure is the run's: ops070-backup.sh writes a "failed" line and exits non-zero; the loop logs the exit code
#     and goes on to the next schedule (the health check reports it; it is never swallowed into "ok").
#   - "Run now": docker exec hrm-backup backup-now   (the same script, trigger manual; one run at a time).
# Arguments: none. --once runs one scheduled iteration's work immediately and exits with the run's code (tests).
set -euo pipefail
umask 077

HOME_DIR="${HRM_BACKUP_HOME:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
if [ -f "$HOME_DIR/lib/ops070-catalog.sh" ]; then
  # shellcheck source=lib/ops070-catalog.sh
  source "$HOME_DIR/lib/ops070-catalog.sh"
else
  # shellcheck source=lib/ops070-catalog.sh
  source "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/lib/ops070-catalog.sh"
fi
BACKUP_SCRIPT="${BACKUP_SCRIPT:-$HOME_DIR/ops070-backup.sh}"
SCHEDULE="${BACKUP_SCHEDULE:-02:30}"
log() { printf '[hrm-backup] %s %s\n' "$(ops070_now)" "$*"; }

[[ "$SCHEDULE" =~ ^([01][0-9]|2[0-3]):[0-5][0-9]$ ]] || { log "ERROR: BACKUP_SCHEDULE must be HH:MM (24 h), got '$SCHEDULE'"; exit 2; }

# The next local time HH:MM strictly after epoch $1, as an epoch.
next_slot() {
  local after="$1" today candidate
  today="$(date -d "@$after" +%Y-%m-%d)"
  candidate="$(date -d "$today $SCHEDULE" +%s)"
  if [ "$candidate" -le "$after" ]; then candidate="$(date -d "$today $SCHEDULE next day" +%s)"; fi
  printf '%s' "$candidate"
}

# The latest local HH:MM at or before epoch $1.
last_slot() {
  local at="$1" today candidate
  today="$(date -d "@$at" +%Y-%m-%d)"
  candidate="$(date -d "$today $SCHEDULE" +%s)"
  if [ "$candidate" -gt "$at" ]; then candidate="$(date -d "$today $SCHEDULE yesterday" +%s)"; fi
  printf '%s' "$candidate"
}

catalog_lines() { local c; c="$(ops070_catalog_path)"; if [ -f "$c" ]; then wc -l < "$c"; else echo 0; fi; }

# Runs one backup and reads its exit code. A run that ends without writing its own catalog line (killed, out of memory, a
# script error before its first step) gets a "failed" line here, so no attempt is ever missing from the catalog.
run_backup() { # <trigger>; returns the run's exit code
  local rc=0 before after started
  started="$(ops070_now)"
  before="$(catalog_lines)"
  BACKUP_TRIGGER="$1" bash "$BACKUP_SCRIPT" || rc=$?
  after="$(catalog_lines)"
  if [ "$after" -le "$before" ]; then
    rc=$(( rc == 0 ? 70 : rc ))
    ops070_catalog_append runId="$(date -u -d "$started" +%Y%m%dT%H%M%SZ)" trigger="$1" startedUtc="$started" \
      finishedUtc="$(ops070_now)" status=failed failedStep=run reason="the backup script exited with code $rc without writing its catalog line" \
      offsite="$([ -n "${BACKUP_OFFSITE_REPOSITORY:-}" ] && echo failed || echo not-configured)" check=not-run
  fi
  if [ "$rc" -eq 0 ]; then log "run ($1) finished: ok"; else log "run ($1) finished: FAILED (exit $rc; the catalog line says why)"; fi
  return "$rc"
}

# The loop goes on after a failed run (the next schedule may succeed); the failure stays in the catalog and the health check.
run_and_continue() { # <trigger>
  local rc=0
  run_backup "$1" || rc=$?
  [ "$rc" -eq 0 ] || log "the service stays up and reports exit $rc through its health check (verify-backup-catalog.sh)"
}

ops070_state_init
first_start_epoch="$(ops070_epoch "$(ops070_first_start)")"
log "schedule $SCHEDULE ($(date +%Z), next run $(date -d "@$(next_slot "$(date +%s)")" '+%Y-%m-%d %H:%M %Z')); repository ${BACKUP_REPOSITORY:-$BACKUP_DIR/repository}; off-site $([ -n "${BACKUP_OFFSITE_REPOSITORY:-}" ] && echo configured || echo not-configured)"

if [ "${1:-}" = "--once" ]; then
  run_backup schedule
  exit $?
fi

# Catch-up: a slot passed since the last run started (or since the first start), while nothing ran.
now="$(date +%s)"
slot="$(last_slot "$now")"
last_line="$(ops070_catalog_last)"
last_start_epoch=0
if [ -n "$last_line" ] && jq -e . > /dev/null 2>&1 <<< "$last_line"; then last_start_epoch="$(ops070_epoch "$(jq -r '.startedUtc // empty' <<< "$last_line")")"; fi
last_ok_line="$(ops070_catalog_last_ok)"
last_ok_epoch=0
if [ -n "$last_ok_line" ]; then last_ok_epoch="$(ops070_epoch "$(jq -r '.finishedUtc // empty' <<< "$last_ok_line")")"; fi
if [ "$slot" -gt "$last_start_epoch" ] && [ "$slot" -ge "$first_start_epoch" ] && [ "$first_start_epoch" -gt 0 ] \
   && [ $((now - last_ok_epoch)) -gt 86400 ]; then
  log "the run due at $(date -d "@$slot" '+%Y-%m-%d %H:%M %Z') did not happen (the service was down): running now"
  run_and_continue startup-catch-up
fi

while true; do
  target="$(next_slot "$(date +%s)")"
  log "next run $(date -d "@$target" '+%Y-%m-%d %H:%M %Z')"
  while [ "$(date +%s)" -lt "$target" ]; do
    remaining=$(( target - $(date +%s) ))
    sleep $(( remaining > 60 ? 60 : (remaining > 0 ? remaining : 1) ))
  done
  run_and_continue schedule
done
