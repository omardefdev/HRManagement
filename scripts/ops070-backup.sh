#!/usr/bin/env bash
# PLAN-70 (P-5, P-6): one run of the single host's backup, inside the hrm-backup container (docker/backup/Dockerfile).
#
#   provider   File.Storage must run on its Local provider (object storage backup is not built: the run fails by name).
#   stage      into $BACKUP_DIR/staging/set (the repository's disk; removed at the end):
#                - every database of the cluster but the templates, as hrm_backup (never the administrator): pg_dump -Fc in an
#                  exported snapshot, and in the SAME snapshot every table's row count and the applied migrations;
#                - the roles: pg_dumpall --globals-only --no-role-passwords (the passwords come back from the .env through
#                  hrm-bootstrap);
#                - every volume of the set (BACKUP_SET_VOLUMES), read through read-only mounts, as tar archives;
#                - the server's .env and its secrets folder (when present);
#                - manifest.json (scripts/lib/ops070-manifest.sh): the release, the posture, each database with its size, last
#                  migration and tables' counts, each file with its SHA-256 and size.
#   verify     every file's SHA-256 read back against the manifest; pg_restore --list for every dump; the manifest lists every
#              database of the cluster and every volume of the set. Any miss: the run fails at "verify", no snapshot.
#   snapshot   restic backup of the staging folder, tagged verified, date:<day>, release:<tag> (the repository is created by
#              the first run). Only a verified set ever becomes a snapshot.
#   offsite    restic copy to BACKUP_OFFSITE_REPOSITORY when set; its failure is the run's "offsite" (the snapshot stays good).
#   retention  restic forget --prune --keep-daily 14 --keep-weekly 8 --keep-monthly 12 --keep-tag manual (both repositories).
#   check      on BACKUP_CHECK_WEEKDAY (ISO 1-7, default 7): restic check --read-data-subset=10%.
#   catalog    one line (scripts/lib/ops070-catalog.sh). A failed step writes a "failed" line and exits 1: never swallowed.
#
# Options:  (none) a full run | --stage-only (stop after the stage, AC-OPS-70c) | --verify-and-commit (verify the staged set
#           and go on) | --add-manual <dir> (P-11: a manual backup folder as its own snapshot tagged manual, after its
#           SHA256SUMS) | --check-now (the weekly check now).
# Secrets: RESTIC_PASSWORD, BACKUP_OFFSITE_RESTIC_PASSWORD, BACKUP_PGPASSWORD and the AWS keys come from the environment
# only; nothing secret is on a command line, in a log line, in the catalog or in the manifest. No `set -x` anywhere.
set -euo pipefail
umask 077

HOME_DIR="${HRM_BACKUP_HOME:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
LIB_DIR="$HOME_DIR/lib"
[ -f "$LIB_DIR/ops070-catalog.sh" ] || LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/lib"
# shellcheck source=lib/ops070-catalog.sh
source "$LIB_DIR/ops070-catalog.sh"
# shellcheck source=lib/ops070-manifest.sh
source "$LIB_DIR/ops070-manifest.sh"

BACKUP_DIR="${BACKUP_DIR:-/backup}"
REPO="${BACKUP_REPOSITORY:-$BACKUP_DIR/repository}"
STAGING="${BACKUP_STAGING_DIR:-$BACKUP_DIR/staging/set}"
VOLUMES_DIR="${BACKUP_VOLUMES_DIR:-/sources/volumes}"
ENV_FILE_SRC="${BACKUP_ENV_FILE:-/sources/hrm-home/shared/.env}"
SECRETS_DIR_SRC="${BACKUP_SECRETS_DIR:-/sources/hrm-home/secrets}"
SET_VOLUMES="${BACKUP_SET_VOLUMES:-}"
OFFSITE="${BACKUP_OFFSITE_REPOSITORY:-}"
TRIGGER="${BACKUP_TRIGGER:-manual}"
export RESTIC_CACHE_DIR="${RESTIC_CACHE_DIR:-$BACKUP_DIR/cache}"
export PGHOST="${PGHOST:-postgresql}" PGPORT="${PGPORT:-5432}" PGUSER="${BACKUP_PGUSER:-hrm_backup}" PGCONNECT_TIMEOUT=20
export PGPASSWORD="${BACKUP_PGPASSWORD:-${PGPASSWORD:-}}"
unset PGDATABASE

MODE=full
MANUAL_DIR=""
case "${1:-}" in
  "") ;;
  --stage-only) MODE=stage-only;;
  --verify-and-commit) MODE=verify-and-commit;;
  --add-manual) MODE=add-manual; MANUAL_DIR="${2:?--add-manual needs a folder}";;
  --check-now) MODE=check-now;;
  *) echo "ops070-backup: unknown option $1 (none | --stage-only | --verify-and-commit | --add-manual <dir> | --check-now)" >&2; exit 2;;
esac

STEP=start
RUN_STARTED="$(ops070_now)"
RUN_ID="$(date -u +%Y%m%dT%H%M%SZ)"
SNAPSHOT_ID="" OFFSITE_STATUS="not-configured" OFFSITE_REASON="" OFFSITE_SNAPSHOT="" RETENTION="null" CHECK="not-run" CHECK_REASON=""
DB_COUNT=0 VOLUME_COUNT=0 STAGING_BYTES=0 REPO_BYTES=0
[ -n "$OFFSITE" ] && OFFSITE_STATUS="not-run"
log() { printf '[hrm-backup] %s %s: %s\n' "$(ops070_now)" "$STEP" "$*"; }

catalog_line() { # <status> [failedStep] [reason]
  ops070_catalog_append runId="$RUN_ID" trigger="$TRIGGER" startedUtc="$RUN_STARTED" finishedUtc="$(ops070_now)" \
    durationSeconds:="$(( $(date +%s) - $(ops070_epoch "$RUN_STARTED") ))" status="$1" failedStep="${2:-}" reason="${3:-}" \
    snapshotId="$SNAPSHOT_ID" releaseTag="${HRM_RELEASE_TAG:-unknown}" posture="${HRM_DB_POSTURE:-unknown}" \
    databases:="$DB_COUNT" volumes:="$VOLUME_COUNT" stagingBytes:="$STAGING_BYTES" repositoryBytes:="$REPO_BYTES" \
    offsite="$OFFSITE_STATUS" offsiteReason="$OFFSITE_REASON" offsiteSnapshotId="$OFFSITE_SNAPSHOT" retention:="$RETENTION" \
    check="$CHECK" checkReason="$CHECK_REASON"
}

cleanup_staging() { [ "$MODE" = "stage-only" ] || rm -rf "$STAGING"; }

fail() { # <reason>: the run's failure, recorded and returned; never swallowed
  local reason
  reason="$(ops070_mask "$1")"
  trap - ERR
  log "FAILED: $reason"
  if [ "$MODE" = "full" ] || [ "$MODE" = "verify-and-commit" ] || [ "$MODE" = "stage-only" ]; then
    catalog_line failed "$STEP" "$reason"
  fi
  cleanup_staging
  exit 1
}
on_error() { fail "command failed (exit $1) at line $2: $(ops070_mask "$3")"; }
trap 'on_error $? $LINENO "$BASH_COMMAND"' ERR

# One run at a time (the schedule and backup-now share the container's /tmp).
LOCK=/tmp/hrm-backup.lock
# A lock whose run is gone (killed, the container's process tree kept) is stale: removed by name, then taken.
if [ -d "$LOCK" ]; then
  if [ -f "$LOCK/pid" ]; then held="$(cat "$LOCK/pid")"; else held=""; fi
  if [ -n "$held" ] && ! kill -0 "$held" 2>/dev/null; then
    rm -rf "$LOCK"; echo "[hrm-backup] a stale lock of pid $held (no such process) was removed" >&2
  fi
fi
if ! mkdir "$LOCK" 2>/dev/null; then
  STEP=lock
  echo "[hrm-backup] another run is in progress (pid $(cat "$LOCK/pid" 2>/dev/null || echo '?')): not started" >&2
  [ "$MODE" = "full" ] && { catalog_line failed lock "another run was in progress at the scheduled time"; }
  exit 75
fi
echo "$$" > "$LOCK/pid"
trap 'rm -rf "$LOCK"' EXIT

restic_local() { RESTIC_REPOSITORY="$REPO" restic --no-cache "$@"; }
restic_offsite() { # the off-site repository; its key defaults to the local one (one key for the owner to keep)
  RESTIC_REPOSITORY="$OFFSITE" RESTIC_PASSWORD="${BACKUP_OFFSITE_RESTIC_PASSWORD:-$RESTIC_PASSWORD}" \
    RESTIC_FROM_REPOSITORY="$REPO" RESTIC_FROM_PASSWORD="$RESTIC_PASSWORD" restic "$@"
}

# ---------------------------------------------------------------------------------------------------------------- preflight
STEP=preflight
[ -n "${RESTIC_PASSWORD:-}" ] || fail "RESTIC_PASSWORD is empty or not set (init-secrets generates it on the server)"
mkdir -p "$BACKUP_DIR" "$RESTIC_CACHE_DIR"
chmod 700 "$BACKUP_DIR"

# --------------------------------------------------------------------------------------------------- manual folders (P-11)
if [ "$MODE" = "add-manual" ]; then
  STEP=add-manual
  [ -d "$MANUAL_DIR" ] || fail "$MANUAL_DIR is not a folder"
  [ -f "$REPO/config" ] || fail "the repository $REPO does not exist yet: the first nightly run creates it"
  base="$(basename "$MANUAL_DIR")"
  [ -f "$MANUAL_DIR/SHA256SUMS" ] || { log "$base: no SHA256SUMS, not added"; exit 3; }
  if ! (cd "$MANUAL_DIR" && sha256sum --quiet -c SHA256SUMS) >/dev/null 2>&1; then log "$base: SHA256SUMS does not verify, not added"; exit 4; fi
  plan="$(sed -E 's/^pre-([a-z0-9-]+)-[0-9]{8}T[0-9]{6}Z$/\1/' <<< "$base")"
  # The snapshot's time is the folder's own stamp (pre-<plan>-YYYYMMDDTHHMMSSZ); a folder named otherwise keeps its mtime.
  if [[ "$base" =~ -([0-9]{4})([0-9]{2})([0-9]{2})T([0-9]{2})([0-9]{2})([0-9]{2})Z$ ]]; then
    stamp="${BASH_REMATCH[1]}-${BASH_REMATCH[2]}-${BASH_REMATCH[3]} ${BASH_REMATCH[4]}:${BASH_REMATCH[5]}:${BASH_REMATCH[6]}"
  else
    stamp="$(date -u -r "$MANUAL_DIR" '+%Y-%m-%d %H:%M:%S')"
  fi
  out="$(restic_local backup --json --host hrm-backup --time "$stamp" --tag manual --tag "plan:$plan" --tag "date:${stamp%% *}" "$MANUAL_DIR" | jq -c 'select(.message_type == "summary")')"
  sid="$(jq -r '.snapshot_id' <<< "$out")"
  [ -n "$sid" ] && [ "$sid" != "null" ] || fail "$base: restic printed no snapshot id"
  jq -cn --arg f "$base" --arg s "$sid" --arg t "$(ops070_now)" --argjson b "$(du -sb "$MANUAL_DIR" | cut -f1)" \
    '{folder:$f, snapshotId:$s, addedUtc:$t, bytes:$b, sha256sums:"verified"}' >> "$BACKUP_DIR/manual-imports.jsonl"
  log "$base: added as snapshot ${sid:0:8} (tag manual, plan:$plan; nothing moved or deleted)"
  exit 0
fi

if [ "$MODE" = "check-now" ]; then
  STEP=check
  restic_local check --read-data-subset="${BACKUP_CHECK_SUBSET:-10%}" > /tmp/restic-check.log 2>&1 \
    || { tail -5 /tmp/restic-check.log; fail "restic check --read-data-subset=${BACKUP_CHECK_SUBSET:-10%} failed: $(tail -1 /tmp/restic-check.log)"; }
  log "restic check --read-data-subset=${BACKUP_CHECK_SUBSET:-10%}: no errors"
  exit 0
fi

# ----------------------------------------------------------------------------------------------------------------- provider
STEP=provider
provider="${HRM_FILE_PROVIDER:-Local}"
[ "$provider" = "Local" ] || fail "object storage backup is not built (File.Storage provider is '$provider'; PLAN-70 backs up the Local provider's volume)"

# -------------------------------------------------------------------------------------------------------------------- stage
if [ "$MODE" != "verify-and-commit" ]; then
  STEP=stage
  [ -n "$PGPASSWORD" ] || fail "BACKUP_PGPASSWORD (the hrm_backup role's password) is empty or not set"
  [ -n "$SET_VOLUMES" ] || fail "BACKUP_SET_VOLUMES is empty: the set's volumes are not declared"
  rm -rf "$STAGING"
  mkdir -p "$STAGING/databases" "$STAGING/volumes" "$STAGING/secrets" "$STAGING/.work"
  work="$STAGING/.work"
  printf '%s\t%s\n' "$RUN_ID" "$RUN_STARTED" > "$work/run"

  log "connecting to $PGHOST:$PGPORT as $PGUSER"
  psql -X -q -At -v ON_ERROR_STOP=1 -d postgres -c 'SELECT 1' > /dev/null 2> "$work/connect.err" \
    || fail "cannot connect to PostgreSQL as $PGUSER: $(head -2 "$work/connect.err")"
  psql -X -q -At -v ON_ERROR_STOP=1 -d postgres \
    -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY datname" > "$work/databases.txt"
  pg_version="$(psql -X -q -At -d postgres -c 'SHOW server_version')"
  : > "$work/databases.jsonl"
  while IFS= read -r db; do
    [ -n "$db" ] || continue
    lo="$(psql -X -q -At -v ON_ERROR_STOP=1 -d "$db" -c 'SELECT count(*) FROM pg_largeobject_metadata')"
    [ "$lo" = "0" ] || fail "database $db holds $lo large object(s): hrm_backup cannot read large objects (pg_read_all_data does not cover them)"
    dump="$STAGING/databases/$db.dump"
    # One session per database: its REPEATABLE READ snapshot is exported to pg_dump, and the counts and the migrations are
    # read in the same snapshot, so the manifest's counts are the dump's.
    HRM_OPS070_DB="$db" HRM_OPS070_DUMP="$dump" psql -X -q -v ON_ERROR_STOP=1 -d "$db" \
      -v counts="$work/$db.counts.tsv" -v migrations="$work/$db.migrations.txt" > "$work/$db.session.log" 2>&1 <<'SQL' \
      || fail "the snapshot session of $db failed: $(tail -2 "$work/$db.session.log")"
\set ON_ERROR_STOP on
BEGIN ISOLATION LEVEL REPEATABLE READ, READ ONLY;
SELECT pg_export_snapshot() AS hrm_snapshot \gset
\setenv HRM_OPS070_SNAPSHOT :hrm_snapshot
\! date -u +%Y-%m-%dT%H:%M:%SZ > "$HRM_OPS070_DUMP.started"; pg_dump --snapshot="$HRM_OPS070_SNAPSHOT" -Fc -f "$HRM_OPS070_DUMP" "$HRM_OPS070_DB" 2> "$HRM_OPS070_DUMP.err"; echo $? > "$HRM_OPS070_DUMP.rc"; date -u +%Y-%m-%dT%H:%M:%SZ > "$HRM_OPS070_DUMP.finished"
\pset format unaligned
\pset tuples_only on
\pset fieldsep '\t'
\o :counts
SELECT n.nspname, c.relname,
       (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', n.nspname, c.relname), false, true, '')))[1]::text::bigint
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
 WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema')
   AND n.nspname NOT LIKE 'pg\_toast%' AND n.nspname NOT LIKE 'pg\_temp%'
 ORDER BY 1, 2;
\o
SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS hrm_has_history \gset
\o :migrations
\if :hrm_has_history
SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1;
\endif
\o
COMMIT;
SQL
    [ "$(cat "$dump.rc" 2>/dev/null || echo 1)" = "0" ] || fail "pg_dump of $db failed: $(head -2 "$dump.err" 2>/dev/null)"
    [ -s "$dump" ] || fail "pg_dump of $db wrote no file"
    size="$(psql -X -q -At -d postgres -c "SELECT pg_database_size('$db')")"
    jq -cn --arg name "$db" --argjson size "$size" --arg file "databases/$db.dump" \
      --arg s "$(cat "$dump.started")" --arg f "$(cat "$dump.finished")" \
      --rawfile counts "$work/$db.counts.tsv" --rawfile migrations "$work/$db.migrations.txt" \
      '{name:$name, sizeBytes:$size, file:$file, dumpStartedUtc:$s, dumpFinishedUtc:$f,
        migrations: ($migrations | split("\n") | map(select(length > 0))),
        tables: ($counts | split("\n") | map(select(length > 0) | split("\t") | {schema:.[0], table:.[1], rows:(.[2]|tonumber)}))}
       | .lastMigration = (.migrations | last)' >> "$work/databases.jsonl"
    rm -f "$dump.rc" "$dump.err" "$dump.started" "$dump.finished"
    DB_COUNT=$((DB_COUNT + 1))
    log "$db: dumped ($(stat -c %s "$dump") bytes), $(awk 'END {print NR}' "$work/$db.counts.tsv") tables counted in the dump's snapshot"
  done < "$work/databases.txt"

  pg_dumpall --globals-only --no-role-passwords -l postgres -f "$STAGING/databases/globals.sql" 2> "$work/globals.err" \
    || fail "pg_dumpall --globals-only --no-role-passwords failed: $(head -2 "$work/globals.err")"
  log "roles: $(awk '/^CREATE ROLE/ {n++} END {print n+0}' "$STAGING/databases/globals.sql") (no password hash: the .env carries them)"

  : > "$work/volumes.jsonl"
  for name in $SET_VOLUMES; do
    src="$VOLUMES_DIR/$name"
    [ -d "$src" ] || fail "volume $name of the set is not mounted at $src"
    # GNU tar exits 1 when a file changed while it was read (a document being written): read again, at most three times.
    attempt=1
    until tar --numeric-owner -C "$src" -cpf "$STAGING/volumes/$name.tar" . 2> "$work/tar.err"; do
      rc=$?
      { [ "$rc" = 1 ] && [ "$attempt" -lt 3 ]; } || fail "tar of volume $name failed (exit $rc, attempt $attempt): $(head -2 "$work/tar.err")"
      log "volume $name changed while it was read (attempt $attempt): reading it again"
      attempt=$((attempt + 1)); sleep 5
    done
    entries="$(tar -tf "$STAGING/volumes/$name.tar" | awk '!/\/$/ {n++} END {print n+0}')"
    jq -cn --arg n "$name" --arg f "volumes/$name.tar" --argjson e "$entries" '{name:$n, file:$f, entries:$e}' >> "$work/volumes.jsonl"
    VOLUME_COUNT=$((VOLUME_COUNT + 1))
  done
  log "volumes: $VOLUME_COUNT archived ($SET_VOLUMES)"

  [ -f "$ENV_FILE_SRC" ] || fail "the server's .env is not mounted at $ENV_FILE_SRC"
  cp "$ENV_FILE_SRC" "$STAGING/secrets/env"
  chmod 600 "$STAGING/secrets/env"
  secrets_dir_file=null
  if [ -d "$SECRETS_DIR_SRC" ] && [ -n "$(ls -A "$SECRETS_DIR_SRC" 2>/dev/null)" ]; then
    tar --numeric-owner -C "$SECRETS_DIR_SRC" -cpf "$STAGING/secrets/secrets-dir.tar" .
    secrets_dir_file='"secrets/secrets-dir.tar"'
  fi
  log "secrets: the .env$([ "$secrets_dir_file" = null ] && echo ' (no secrets folder)' || echo ' and the secrets folder') (values never read into a log)"

  # The manifest: every file of the set with its SHA-256 and size.
  (cd "$STAGING" && find . -type f ! -path './.work/*' ! -name manifest.json | sed 's#^\./##' | sort) | while IFS= read -r f; do
    jq -cn --arg p "$f" --arg h "$(sha256sum "$STAGING/$f" | cut -d' ' -f1)" --argjson b "$(stat -c %s "$STAGING/$f")" '{path:$p, sha256:$h, bytes:$b}'
  done > "$work/files.jsonl"
  jq -n --arg schema "$OPS070_MANIFEST_SCHEMA" --arg setVersion "${BACKUP_SET_VERSION:-ops070-1}" --arg created "$(ops070_now)" \
    --arg runId "$RUN_ID" --arg release "${HRM_RELEASE_TAG:-unknown}" --arg posture "${HRM_DB_POSTURE:-unknown}" \
    --arg provider "$provider" --arg pg "$pg_version" --arg restic "$(restic version | head -1)" --arg pgdump "$(pg_dump --version)" \
    --slurpfile dbs "$work/databases.jsonl" --slurpfile vols "$work/volumes.jsonl" --slurpfile files "$work/files.jsonl" \
    --argjson secretsDir "$secrets_dir_file" \
    '{schema:$schema, setVersion:$setVersion, createdUtc:$created, runId:$runId, releaseTag:$release, posture:$posture,
      fileProvider:$provider, postgresVersion:$pg, resticVersion:$restic, pgDumpVersion:$pgdump,
      databases:$dbs, globals:{file:"databases/globals.sql", noRolePasswords:true}, volumes:$vols,
      secrets:{envFile:"secrets/env", secretsDir:$secretsDir}, files:$files}' > "$STAGING/manifest.json"
  cp "$work/databases.txt" "$STAGING/.work/cluster-databases.txt"
  log "manifest: $DB_COUNT databases, $VOLUME_COUNT volumes, $(jq '.files | length' "$STAGING/manifest.json") files"
  if [ "$MODE" = "stage-only" ]; then
    log "stage-only: the set is staged at $STAGING (run $RUN_ID); --verify-and-commit continues it"
    exit 0
  fi
fi

# ------------------------------------------------------------------------------------------------------------------- verify
STEP=verify
[ -f "$STAGING/manifest.json" ] || fail "no staged set at $STAGING (run without options, or --stage-only first)"
if [ "$MODE" = "verify-and-commit" ]; then
  # The run that --stage-only began: its id and start.
  IFS=$'\t' read -r RUN_ID RUN_STARTED < "$STAGING/.work/run"
  DB_COUNT="$(jq '.databases | length' "$STAGING/manifest.json")"
  VOLUME_COUNT="$(jq '.volumes | length' "$STAGING/manifest.json")"
  [ -n "$PGPASSWORD" ] || fail "BACKUP_PGPASSWORD (the hrm_backup role's password) is empty or not set"
fi
if ! problems="$(ops070_manifest_check_files "$STAGING/manifest.json" "$STAGING")"; then
  fail "the staged set does not match its manifest: $(head -3 <<< "$problems" | paste -sd ';')"
fi
while IFS= read -r f; do
  pg_restore --list "$STAGING/$f" > /dev/null 2> "$STAGING/.work/list.err" || fail "pg_restore --list refuses $f: $(head -1 "$STAGING/.work/list.err")"
done < <(jq -r '.databases[].file' "$STAGING/manifest.json")
psql -X -q -At -v ON_ERROR_STOP=1 -d postgres \
  -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY datname" > "$STAGING/.work/cluster-now.txt" \
  || fail "cannot list the cluster's databases again"
if ! problems="$(ops070_manifest_compare_databases "$STAGING/manifest.json" "$STAGING/.work/cluster-now.txt")"; then
  fail "$(head -3 <<< "$problems" | paste -sd ';')"
fi
if ! problems="$(ops070_manifest_compare_volumes "$STAGING/manifest.json" "$SET_VOLUMES")"; then
  fail "$(head -3 <<< "$problems" | paste -sd ';')"
fi
jq -e '.secrets.envFile == "secrets/env"' "$STAGING/manifest.json" > /dev/null || fail "the manifest does not list the server's .env"
STAGING_BYTES="$(du -sb --exclude=.work "$STAGING" | cut -f1)"
log "verified: every file's SHA-256, pg_restore --list of $DB_COUNT dumps, the cluster's $(grep -c . "$STAGING/.work/cluster-now.txt") databases, $VOLUME_COUNT volumes"

# ----------------------------------------------------------------------------------------------------------------- snapshot
STEP=snapshot
if [ ! -f "$REPO/config" ]; then
  mkdir -p "$REPO"
  restic_local init > /dev/null 2> /tmp/restic-init.err || fail "restic init of $REPO failed: $(tail -1 /tmp/restic-init.err)"
  log "repository $REPO created (encrypted with RESTIC_PASSWORD; the owner keeps a copy of the key: docs/OPS_BACKUP_VERIFICATION.md)"
fi
mv "$STAGING/.work" "/tmp/hrm-backup-work-$RUN_ID"
summary="$(cd "$(dirname "$STAGING")" && restic_local backup --json --host hrm-backup --tag verified --tag "date:$(date -u +%Y-%m-%d)" \
  --tag "release:${HRM_RELEASE_TAG:-unknown}" "$(basename "$STAGING")" 2> /tmp/restic-backup.err | jq -c 'select(.message_type == "summary")')" \
  || fail "restic backup failed: $(tail -1 /tmp/restic-backup.err)"
SNAPSHOT_ID="$(jq -r '.snapshot_id // empty' <<< "$summary")"
[ -n "$SNAPSHOT_ID" ] || fail "restic backup printed no snapshot id: $(tail -1 /tmp/restic-backup.err)"
REPO_BYTES="$(du -sb "$REPO" | cut -f1)"
log "snapshot ${SNAPSHOT_ID:0:8} (verified): $(jq -r '.data_added // 0' <<< "$summary") bytes added, repository $REPO_BYTES bytes"

# ------------------------------------------------------------------------------------------------------------------ offsite
STEP=offsite
if [ -n "$OFFSITE" ]; then
  if ! restic_offsite cat config > /dev/null 2> /tmp/restic-offsite.err; then
    if grep -qiE 'does not exist|no such file|unable to open config|Is there a repository' /tmp/restic-offsite.err; then
      restic_offsite init --from-repo "$REPO" --copy-chunker-params > /dev/null 2> /tmp/restic-offsite.err \
        && log "off-site repository initialised" || OFFSITE_REASON="init failed: $(tail -1 /tmp/restic-offsite.err)"
    else
      OFFSITE_REASON="cannot open the off-site repository: $(tail -1 /tmp/restic-offsite.err)"
    fi
  fi
  if [ -z "$OFFSITE_REASON" ]; then
    if restic_offsite copy "$SNAPSHOT_ID" > /tmp/restic-copy.log 2>&1; then
      OFFSITE_SNAPSHOT="$(restic_offsite snapshots --json --tag verified 2>/dev/null | jq -r --arg s "$SNAPSHOT_ID" '[.[] | select(.original == $s)] | last | .id // empty')"
      if [ -n "$OFFSITE_SNAPSHOT" ]; then OFFSITE_STATUS=ok; log "copied off the server as ${OFFSITE_SNAPSHOT:0:8}"
      else OFFSITE_STATUS=failed; OFFSITE_REASON="restic copy ended without a copy of ${SNAPSHOT_ID:0:8} in the off-site repository"; fi
    else
      OFFSITE_STATUS=failed; OFFSITE_REASON="restic copy failed: $(tail -1 /tmp/restic-copy.log)"
    fi
  else
    OFFSITE_STATUS=failed
  fi
  OFFSITE_REASON="$(ops070_mask "$OFFSITE_REASON")"
  [ "$OFFSITE_STATUS" = ok ] || log "OFF-SITE FAILED: $OFFSITE_REASON (the local snapshot stays good; the catalog line says offsite=failed)"
else
  log "off-site: not configured (BACKUP_OFFSITE_REPOSITORY is empty; D-OPS-5: the owner names the provider)"
fi

# ---------------------------------------------------------------------------------------------------------------- retention
STEP=retention
forget_args=(forget --prune --json --group-by host,paths --keep-daily "${BACKUP_KEEP_DAILY:-14}" --keep-weekly "${BACKUP_KEEP_WEEKLY:-8}"
  --keep-monthly "${BACKUP_KEEP_MONTHLY:-12}" --keep-tag manual)
# The output goes to a file first: a pipe into "head" could end restic's or grep's write early (SIGPIPE under pipefail).
restic_local "${forget_args[@]}" > /tmp/restic-forget.out 2> /tmp/restic-forget.err \
  || fail "restic forget --prune failed: $(tail -1 /tmp/restic-forget.err)"
forget="$(grep -m1 '^\[' /tmp/restic-forget.out)" || fail "restic forget --prune printed no JSON list: $(tail -1 /tmp/restic-forget.out)"
kept="$(jq '[.[].keep // [] | length] | add // 0' <<< "${forget:-[]}")"
removed="$(jq '[.[].remove // [] | length] | add // 0' <<< "${forget:-[]}")"
RETENTION="$(jq -cn --argjson k "$kept" --argjson r "$removed" '{kept:$k, removed:$r}')"
if [ "$OFFSITE_STATUS" = ok ]; then
  restic_offsite "${forget_args[@]}" > /dev/null 2> /tmp/restic-forget-offsite.err \
    || { OFFSITE_STATUS=failed; OFFSITE_REASON="$(ops070_mask "off-site retention failed: $(tail -1 /tmp/restic-forget-offsite.err)")"; log "OFF-SITE FAILED: $OFFSITE_REASON"; }
fi
REPO_BYTES="$(du -sb "$REPO" | cut -f1)"
log "retention: $kept kept, $removed removed (14 daily, 8 weekly, 12 monthly, every manual)"

# -------------------------------------------------------------------------------------------------------------------- check
STEP=check
if [ "$(date +%u)" = "${BACKUP_CHECK_WEEKDAY:-7}" ] || [ "${BACKUP_FORCE_CHECK:-0}" = "1" ]; then
  if restic_local check --read-data-subset="${BACKUP_CHECK_SUBSET:-10%}" > /tmp/restic-check.log 2>&1; then
    CHECK=ok; log "restic check --read-data-subset=${BACKUP_CHECK_SUBSET:-10%}: no errors"
  else
    CHECK=failed; CHECK_REASON="$(ops070_mask "$(tail -1 /tmp/restic-check.log)")"
    fail "restic check --read-data-subset=${BACKUP_CHECK_SUBSET:-10%} failed: $CHECK_REASON"
  fi
fi

STEP=done
catalog_line ok
rm -rf "/tmp/hrm-backup-work-$RUN_ID"
cleanup_staging
log "run $RUN_ID ok: snapshot ${SNAPSHOT_ID:0:8}, $DB_COUNT databases, $VOLUME_COUNT volumes, off-site $OFFSITE_STATUS, check $CHECK"
