#!/usr/bin/env bash
# PLAN-70 (P-7): the restore in one command — a working system from one restic snapshot, into an EMPTY Compose project.
#
#   RESTIC_PASSWORD=<the repository's key, from the environment only> \
#   bash scripts/ops070-restore.sh --repository <path | s3:https://...> --project <name> --target-env <file to write> \
#        [--snapshot <id>] [--chain single-host | acceptance-prodlike | custom --compose-files "<a.yml b.yml>"] [--drill]
#        [--services "<s1 s2 ...>"]
#        [--into-empty-project] [--allow-migrations] [--until <step>] [--from <step>] [--work-dir <dir>] [--result <file>]
#        [--backup-image <ref>] [--migrate-image <ref>] [--release-dir <dir>] [--release-tag <tag>] [--keep-work]
#
# Run it from a release directory (the compose files of the release that will run the restored data). Steps, each timed into
# restore-result.json (--result, default <work-dir>/restore-result.json):
#   1 read       the snapshot (default: the newest tagged verified) restored into the work folder (mode 700); the manifest
#                and every file's SHA-256 checked (scripts/lib/ops070-manifest.sh) before anything is written anywhere.
#   2 env        the snapshot's .env written to --target-env (mode 600); with --drill, the isolation values of P-8 (its own
#                names *.hrm-drill.test, loopback edge, the jobs' hold, no off-site copy).
#   3 volumes    every volume of the set created as <project>_<name> and filled (owners kept: user 1654). A volume that
#                exists is refused, unless --into-empty-project and it is empty.
#   4 databases  PostgreSQL started empty; the roles (the snapshot's globals, filtered: no existing role re-created, no
#                source superuser, no GRANTED BY), then every database with pg_restore --create as the new cluster's
#                administrator (an empty database the cluster made at its first start is dropped first), without --no-owner or
#                --no-acl: the databases' and the objects' owners, grants, policies and FORCE come back as they were. The row counts
#                are then read as hrm_backup and must equal the manifest's.
#   5 bootstrap  the release's migration ids against the snapshot's: an id the release does not know (a snapshot newer
#                than the release) is refused by name; a migration to apply (an older snapshot) is refused unless
#                --allow-migrations. Then hrm-bootstrap: the roles' passwords from the .env, TEN-002C and the two named
#                reads verified, no seed.
#   6 start      the rest of the chain (or --services), waited for until healthy.
#   7 verify     scripts/verify-restore.sh --system: counts (none lower), relationships with the in-flight rule, ENABLE +
#                FORCE + policy on every tenant table, the applications' connections in the snapshot's posture.
# --until <step> stops after that step (the operator's resume point); --from <step> resumes with the same --work-dir.
# Secrets: the key and every password travel in the environment (docker run -e NAME, never a value on a command line);
# nothing secret is printed. Needs on the host: bash, docker (compose v2), coreutils. jq and the PostgreSQL client run in
# the hr-backup image.
set -euo pipefail
umask 077

STEPS=(read env volumes databases bootstrap start verify)
REPOSITORY="" PROJECT="" TARGET_ENV="" SNAPSHOT="" CHAIN="single-host" COMPOSE_FILES="" DRILL=0 SERVICES="" INTO_EMPTY=0 ALLOW_MIGRATIONS=0
UNTIL="" FROM="" WORK_DIR="" RESULT="" BACKUP_IMAGE="" MIGRATE_IMAGE="" RELEASE_DIR="$(pwd)" RELEASE_TAG="" KEEP_WORK=0
WAIT_SECONDS="${HRM_RESTORE_WAIT_SECONDS:-1800}"

die() { printf '[ops070-restore] ERROR (%s): %s\n' "${CURRENT_STEP:-args}" "$*" >&2; record_step "${CURRENT_STEP:-args}" failed "$*"; write_result false; exit 1; }
log() { printf '[ops070-restore] %s %s: %s\n' "$(date -u +%H:%M:%SZ)" "${CURRENT_STEP:-start}" "$*"; }

while [ $# -gt 0 ]; do
  case "$1" in
    --repository) REPOSITORY="${2:?}"; shift 2;;
    --project) PROJECT="${2:?}"; shift 2;;
    --target-env) TARGET_ENV="${2:?}"; shift 2;;
    --snapshot) SNAPSHOT="${2:?}"; shift 2;;
    --chain) CHAIN="${2:?}"; shift 2;;
    --compose-files) COMPOSE_FILES="${2:?}"; shift 2;;
    --drill) DRILL=1; shift;;
    --services) SERVICES="${2:?}"; shift 2;;
    --into-empty-project) INTO_EMPTY=1; shift;;
    --allow-migrations) ALLOW_MIGRATIONS=1; shift;;
    --until) UNTIL="${2:?}"; shift 2;;
    --from) FROM="${2:?}"; shift 2;;
    --work-dir) WORK_DIR="${2:?}"; shift 2;;
    --result) RESULT="${2:?}"; shift 2;;
    --backup-image) BACKUP_IMAGE="${2:?}"; shift 2;;
    --migrate-image) MIGRATE_IMAGE="${2:?}"; shift 2;;
    --release-dir) RELEASE_DIR="${2:?}"; shift 2;;
    --release-tag) RELEASE_TAG="${2:?}"; shift 2;;
    --keep-work) KEEP_WORK=1; shift;;
    *) echo "ops070-restore: unknown option $1" >&2; exit 2;;
  esac
done

step_index() { local i; for i in "${!STEPS[@]}"; do [ "${STEPS[$i]}" = "$1" ] && { echo "$i"; return 0; }; done; echo -1; }
[ -n "$REPOSITORY" ] && [ -n "$PROJECT" ] && [ -n "$TARGET_ENV" ] || { echo "ops070-restore: --repository, --project and --target-env are required" >&2; exit 2; }
[[ "$PROJECT" =~ ^[a-z0-9][a-z0-9_-]*$ ]] || { echo "ops070-restore: invalid project name" >&2; exit 2; }
[ -z "$UNTIL" ] || [ "$(step_index "$UNTIL")" -ge 0 ] || { echo "ops070-restore: --until must be one of ${STEPS[*]}" >&2; exit 2; }
[ -z "$FROM" ] || [ "$(step_index "$FROM")" -ge 0 ] || { echo "ops070-restore: --from must be one of ${STEPS[*]}" >&2; exit 2; }
[ -n "${RESTIC_PASSWORD:-}" ] || { echo "ops070-restore: RESTIC_PASSWORD (the repository's key) must be in the environment" >&2; exit 2; }
case "$CHAIN" in single-host|acceptance-prodlike) ;; custom) [ -n "$COMPOSE_FILES" ] || { echo "ops070-restore: --chain custom needs --compose-files" >&2; exit 2; };; *) echo "ops070-restore: --chain single-host | acceptance-prodlike | custom" >&2; exit 2;; esac
[ "$DRILL" = 0 ] || [ "$CHAIN" = single-host ] || { echo "ops070-restore: --drill applies to the single-host chain" >&2; exit 2; }
# A restore never goes into the live single host's project.
if [ "$PROJECT" = "${HRM_LIVE_PROJECT:-hrm}" ] && [ "$CHAIN" = single-host ]; then
  echo "ops070-restore: refusing the live project name '$PROJECT' (a restore goes into an empty project of its own)" >&2; exit 2
fi
cd "$RELEASE_DIR"

if [ -z "$WORK_DIR" ]; then
  [ -z "$FROM" ] || { echo "ops070-restore: --from needs the --work-dir of the run it resumes" >&2; exit 2; }
  WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/hrm-restore-XXXXXX")"
fi
mkdir -p "$WORK_DIR"; chmod 700 "$WORK_DIR"
WORK_DIR="$(cd "$WORK_DIR" && pwd)"
RESULT="${RESULT:-$WORK_DIR/restore-result.json}"
STATE="$WORK_DIR/state"
mkdir -p "$STATE"

# -------------------------------------------------------------------------------------------- result (no jq on the host)
json_escape() { printf '%s' "$1" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g' | tr -d '\000-\037'; }
START_EPOCH="$(cat "$STATE/start-epoch" 2>/dev/null || date -u +%s)"; echo "$START_EPOCH" > "$STATE/start-epoch"
touch "$STATE/steps.jsonl"
record_step() { # <name> <status> <detail> [seconds]
  printf '{"name":"%s","status":"%s","seconds":%s,"finishedUtc":"%s","detail":"%s"}\n' "$1" "$2" "${4:-${STEP_SECONDS:-0}}" \
    "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$(json_escape "$3")" >> "$STATE/steps.jsonl"
}
write_result() { # <ok true|false>
  local steps facts
  steps="$(paste -sd, "$STATE/steps.jsonl")"
  facts=""
  [ -f "$STATE/facts.json" ] && facts="$(cat "$STATE/facts.json"),"
  printf '{"schema":"ops070-restore-1","ok":%s,%s"project":"%s","chain":"%s","drill":%s,"startedUtc":"%s","finishedUtc":"%s","elapsedSeconds":%s,"steps":[%s]}\n' \
    "$1" "$facts" "$PROJECT" "$CHAIN" "$([ "$DRILL" = 1 ] && echo true || echo false)" \
    "$(date -u -d "@$START_EPOCH" +%Y-%m-%dT%H:%M:%SZ)" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$(( $(date -u +%s) - START_EPOCH ))" "$steps" > "$RESULT"
}
fact() { # <name> <json value>: one fact of the result, kept across --from runs
  local f="$STATE/facts.d"; mkdir -p "$f"; printf '%s' "$2" > "$f/$1"
  (cd "$f" && for k in *; do printf '"%s":%s\n' "$k" "$(cat "$k")"; done) | paste -sd, > "$STATE/facts.json"
}

# ------------------------------------------------------------------------------------------------------------ the chain
env_value() { # a value of the target .env, or nothing (never printed by the script)
  if [ -f "$TARGET_ENV" ]; then awk -v k="$1" -F= '$1==k { v=substr($0, length(k)+2) } END { gsub(/^"|"$/, "", v); printf "%s", v }' "$TARGET_ENV"; fi
}
compose_files() {
  local files f
  if [ "$CHAIN" = custom ]; then
    files=""; for f in $COMPOSE_FILES; do files="$files -f $f"; done
  elif [ "$CHAIN" = acceptance-prodlike ]; then
    files="-f docker-compose.yml -f docker-compose.services.yml -f docker-compose.dev-profiles.yml -f docker-compose.full-stack-gateway.yml -f docker-compose.acceptance.yml -f docker-compose.acceptance-prodlike.yml"
  else
    # As deploy/vps/remote-deploy.sh, from the restored .env: the posture the snapshot had.
    files="-f docker-compose.yml -f docker-compose.services.yml -f docker-compose.images.yml -f docker-compose.production.yml -f docker-compose.vps.yml"
    if [ "$(env_value HRM_DEPLOYMENT_MODE)" = demo ]; then
      files="$files -f docker-compose.vps-demo.yml"
      case "$(env_value HRM_DB_POSTURE)" in ""|demo) files="$files -f docker-compose.posture-db-demo.yml";; esac
    fi
    [ "$(env_value HRM_MQ_POSTURE)" = admin ] && files="$files -f docker-compose.posture-mq-admin.yml"
    [ "$DRILL" = 1 ] && files="$files -f docker-compose.restore-drill.yml"
  fi
  printf '%s' "$files"
}
# shellcheck disable=SC2046
dc() { docker compose -p "$PROJECT" --env-file "$TARGET_ENV" --profile full-stack $(compose_files) "$@"; }

images() {
  local repo tag
  repo="$(env_value HRM_IMAGE_REPO)"; tag="${RELEASE_TAG:-$(env_value IMAGE_TAG)}"
  if [ -z "$BACKUP_IMAGE" ]; then
    if [ "$CHAIN" != single-host ] || [ -z "$repo" ]; then BACKUP_IMAGE="hr-backup:local"; else BACKUP_IMAGE="$repo/hr-backup:$tag"; fi
  fi
  if [ -z "$MIGRATE_IMAGE" ]; then
    if [ "$CHAIN" != single-host ] || [ -z "$repo" ]; then MIGRATE_IMAGE="hr-migrate:local"; else MIGRATE_IMAGE="$repo/hr-migrate:$tag"; fi
  fi
}

should_run() { # <step>: inside --from .. --until
  local i; i="$(step_index "$1")"
  [ -z "$FROM" ] || [ "$i" -ge "$(step_index "$FROM")" ] || return 1
  return 0
}
after_step() { # <step>: stop when --until names it
  if [ -n "$UNTIL" ] && [ "$UNTIL" = "$1" ]; then
    write_result true
    log "stopped after '$1' (--until); resume with --from $(printf '%s' "${STEPS[$(( $(step_index "$1") + 1 ))]:-verify}") --work-dir $WORK_DIR"
    exit 0
  fi
}
begin() { CURRENT_STEP="$1"; STEP_T0="$(date -u +%s)"; log "begins"; }
done_step() { STEP_SECONDS=$(( $(date -u +%s) - STEP_T0 )); record_step "$CURRENT_STEP" ok "$1" "$STEP_SECONDS"; write_result true; log "ok in ${STEP_SECONDS}s: $1"; after_step "$CURRENT_STEP"; }

in_backup_image() { # [docker run options ...] -- <bash script>; the script runs in the hr-backup image (jq, psql, restic)
  local opts=()
  while [ "$1" != "--" ]; do opts+=("$1"); shift; done; shift
  docker run --rm "${opts[@]}" --entrypoint bash "$BACKUP_IMAGE" -c "$1"
}

images
fact backupImage "\"$(json_escape "$BACKUP_IMAGE")\""
fact migrateImage "\"$(json_escape "$MIGRATE_IMAGE")\""

# ------------------------------------------------------------------------------------------------------------- 1 read
if should_run read; then
  begin read
  repo_opts=(-e RESTIC_PASSWORD -e "HOST_UID=$(id -u)" -e "HOST_GID=$(id -g)" -e "SNAP=$SNAPSHOT" -v "$WORK_DIR:/restore")
  case "$REPOSITORY" in
    s3:*|sftp:*|rest:*|b2:*|azure:*|gs:*|rclone:*)
      repo_opts+=(-e "RESTIC_REPOSITORY=$REPOSITORY" -e AWS_ACCESS_KEY_ID -e AWS_SECRET_ACCESS_KEY)
      fact repository "\"$(json_escape "$(printf '%s' "$REPOSITORY" | sed -E 's#(://)[^/@]+@#\1***@#')")\"";;
    *)
      [ -f "$REPOSITORY/config" ] || [ "$(id -u)" != 0 ] || die "$REPOSITORY is not a restic repository"
      repo_opts+=(--network none -v "$(realpath -m "$REPOSITORY"):/repository:ro" -e RESTIC_REPOSITORY=/repository)
      fact repository "\"$(json_escape "$REPOSITORY")\"";;
  esac
  rm -rf "$WORK_DIR/set"
  in_backup_image "${repo_opts[@]}" -- '
    set -euo pipefail
    source /opt/hrm-backup/lib/ops070-manifest.sh
    snap="${SNAP:-}"
    if [ -z "$snap" ]; then
      snap="$(restic --no-lock --no-cache snapshots --json --tag verified | jq -r "sort_by(.time) | last | .id // empty")"
    fi
    [ -n "$snap" ] || { echo "no snapshot tagged verified in the repository"; exit 3; }
    restic --no-lock --no-cache snapshots --json "$snap" | jq -c ".[0] | {id, time, tags, paths}" > /restore/snapshot.json
    jq -e "(.tags // []) | index(\"verified\")" /restore/snapshot.json > /dev/null || { echo "snapshot $snap is not tagged verified"; exit 3; }
    rm -rf /restore/snapshot
    restic --no-lock --no-cache restore "$snap" --target /restore/snapshot > /restore/restic-restore.log 2>&1 || { tail -3 /restore/restic-restore.log; exit 4; }
    m="$(find /restore/snapshot -path "*/set/manifest.json" | head -1)"
    [ -n "$m" ] || { echo "the snapshot holds no set/manifest.json"; exit 4; }
    mv "$(dirname "$m")" /restore/set; rm -rf /restore/snapshot
    if ! ops070_manifest_check_files /restore/set/manifest.json /restore/set > /restore/check.txt; then
      cat /restore/check.txt; exit 5
    fi
    jq -c "{runId, releaseTag, posture, setVersion, createdUtc, databases: (.databases | length), volumes: [.volumes[].name], files: (.files | length)}" /restore/set/manifest.json > /restore/manifest-summary.json
    chown -R "$HOST_UID:$HOST_GID" /restore
  ' > "$STATE/read.log" 2>&1 || die "the snapshot could not be read or does not match its manifest: $(tail -3 "$STATE/read.log" | paste -sd ' ')"
  snap_id="$(sed -nE 's/.*"id":"([0-9a-f]+)".*/\1/p' "$WORK_DIR/snapshot.json")"
  snap_time="$(sed -nE 's/.*"time":"([^"]+)".*/\1/p' "$WORK_DIR/snapshot.json")"
  snap_epoch="$(date -u -d "$snap_time" +%s)"
  fact snapshotId "\"$snap_id\""
  fact snapshotTimeUtc "\"$(date -u -d "$snap_time" +%Y-%m-%dT%H:%M:%SZ)\""
  fact snapshotAgeSecondsAtStart "$(( START_EPOCH - snap_epoch ))"
  fact manifest "$(cat "$WORK_DIR/manifest-summary.json")"
  done_step "snapshot ${snap_id:0:8} of $(date -u -d "$snap_time" +%Y-%m-%dT%H:%M:%SZ), its manifest and every file's SHA-256 verified"
fi
[ -f "$WORK_DIR/set/manifest.json" ] || die "no restored set in $WORK_DIR (run without --from, or give the --work-dir of the run that read it)"
MANIFEST="$WORK_DIR/set/manifest.json"
manifest_value() { in_backup_image --network none -v "$WORK_DIR/set:/set:ro" -- "jq -r '$1' /set/manifest.json"; }

# -------------------------------------------------------------------------------------------------------------- 2 env
if should_run env; then
  begin env
  if [ -f "$TARGET_ENV" ] && ! cmp -s "$TARGET_ENV" "$WORK_DIR/set/secrets/env" && [ "$DRILL" = 0 ]; then
    die "$TARGET_ENV exists and differs from the snapshot's .env (a restore never overwrites a running system's secrets)"
  fi
  tmp="$(mktemp "$WORK_DIR/env.XXXXXX")"
  cp "$WORK_DIR/set/secrets/env" "$tmp"
  if [ "$DRILL" = 1 ]; then
    set_key() { # <key> <value>: replace or append, never printing the file
      local k="$1" v="$2" t2; t2="$(mktemp "$WORK_DIR/env2.XXXXXX")"
      HRM_SET_VALUE="$v" awk -v k="$k" -F= 'BEGIN{done=0} $1==k { print k "=" ENVIRON["HRM_SET_VALUE"]; done=1; next } { print } END { if (!done) print k "=" ENVIRON["HRM_SET_VALUE"] }' "$tmp" > "$t2"
      mv "$t2" "$tmp"
    }
    set_key APP_DOMAIN "${HRM_DRILL_APP_DOMAIN:-hr.hrm-drill.test}"
    set_key SSO_DOMAIN "${HRM_DRILL_SSO_DOMAIN:-sso.hrm-drill.test}"
    set_key ACME_EMAIL ""
    set_key HRM_ACME_CA ""
    set_key ADMIN_ALLOWED_CIDRS "127.0.0.1/32"
    set_key BACKUP_OFFSITE_REPOSITORY ""
    set_key HRM_DRILL_HOLD_JOBS_UNTIL "$(date -u -d "+${HRM_DRILL_HOLD_HOURS:-12} hours" +%Y-%m-%dT%H:%M:%SZ)"
    set_key HRM_DRILL_EDGE_PORT "${HRM_DRILL_EDGE_PORT:-18443}"
    set_key HRM_DRILL_EDGE_SUBNET "${HRM_DRILL_EDGE_SUBNET:-172.29.0.0/24}"
    set_key HRM_DRILL_EDGE_IP "${HRM_DRILL_EDGE_IP:-172.29.0.10}"
    [ -z "$RELEASE_TAG" ] || set_key IMAGE_TAG "$RELEASE_TAG"
  elif [ -n "$RELEASE_TAG" ] && [ "$CHAIN" = single-host ]; then
    awk -v t="$RELEASE_TAG" -F= '$1=="IMAGE_TAG" { print "IMAGE_TAG=" t; next } { print }' "$tmp" > "$tmp.2" && mv "$tmp.2" "$tmp"
  fi
  chmod 600 "$tmp"
  mv "$tmp" "$TARGET_ENV"
  chmod 600 "$TARGET_ENV"
  secrets_dir=absent
  if [ -f "$WORK_DIR/set/secrets/secrets-dir.tar" ]; then
    mkdir -p "$WORK_DIR/secrets"; tar -C "$WORK_DIR/secrets" -xpf "$WORK_DIR/set/secrets/secrets-dir.tar"; secrets_dir="$WORK_DIR/secrets"
  fi
  fact targetEnv "\"$(json_escape "$TARGET_ENV")\""
  done_step "the snapshot's .env written to $TARGET_ENV (mode 600$([ "$DRILL" = 1 ] && echo ', with the drill isolation values')); secrets folder: $secrets_dir"
fi
[ -f "$TARGET_ENV" ] || die "$TARGET_ENV does not exist (the env step writes it)"

# ---------------------------------------------------------------------------------------------------------- 3 volumes
volume_empty() { [ -z "$(docker run --rm --network none -v "$1:/v:ro" --entrypoint sh "$BACKUP_IMAGE" -c 'ls -A /v' 2>/dev/null)" ]; }
if should_run volumes; then
  begin volumes
  names="$(manifest_value '.volumes[].name')"
  compose_version="$(docker compose version --short 2>/dev/null || echo 2)"
  n=0
  for name in $names; do
    vol="${PROJECT}_${name}"
    if docker volume inspect "$vol" > /dev/null 2>&1; then
      [ "$INTO_EMPTY" = 1 ] || die "volume $vol exists (restore only into an empty project, or --into-empty-project when it is empty)"
      volume_empty "$vol" || die "volume $vol holds data: refusing to restore over it"
    else
      docker volume create --label "com.docker.compose.project=$PROJECT" --label "com.docker.compose.volume=$name" \
        --label "com.docker.compose.version=$compose_version" "$vol" > /dev/null
    fi
    docker run --rm --network none -v "$vol:/v" -v "$WORK_DIR/set/volumes:/in:ro" --entrypoint tar "$BACKUP_IMAGE" \
      --numeric-owner -xpf "/in/$name.tar" -C /v || die "could not fill $vol from $name.tar"
    n=$((n + 1))
  done
  fact volumesRestored "$n"
  done_step "$n volume(s) created and filled, owners kept: $(printf '%s ' $names)"
fi

# -------------------------------------------------------------------------------------------------------- 4 databases
wait_healthy() { # <service> <seconds>
  local id status deadline=$(( $(date -u +%s) + $2 ))
  while :; do
    id="$(dc ps -q "$1" 2>/dev/null | head -1)"
    if [ -n "$id" ]; then
      status="$(docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$id" 2>/dev/null || echo none)"
      [ "$status" = healthy ] && return 0
    fi
    [ "$(date -u +%s)" -lt "$deadline" ] || return 1
    sleep 3
  done
}
pg_network() { docker inspect -f '{{range $k, $v := .NetworkSettings.Networks}}{{$k}}{{"\n"}}{{end}}' "$(dc ps -q postgresql | head -1)" | awk '/_data$|_default$/ { print; exit }'; }
if should_run databases; then
  begin databases
  if docker volume inspect "${PROJECT}_postgres_data" > /dev/null 2>&1; then
    [ "$INTO_EMPTY" = 1 ] || die "volume ${PROJECT}_postgres_data exists: restore only into an empty project"
    if [ -z "$(dc ps -q postgresql 2>/dev/null)" ]; then volume_empty "${PROJECT}_postgres_data" || die "${PROJECT}_postgres_data holds a cluster: refusing to restore over it"; fi
  fi
  dc up -d --no-deps postgresql > "$STATE/postgres-up.log" 2>&1 || die "PostgreSQL did not start: $(tail -2 "$STATE/postgres-up.log" | paste -sd ' ')"
  wait_healthy postgresql 300 || die "PostgreSQL did not become healthy in 300 s"
  net="$(pg_network)"; [ -n "$net" ] || die "cannot find PostgreSQL's network"
  export HRM_PGADMIN_USER HRM_PGADMIN_PASSWORD HRM_BACKUP_PASSWORD
  HRM_PGADMIN_USER="$(env_value POSTGRES_USER)"; HRM_PGADMIN_PASSWORD="$(env_value POSTGRES_PASSWORD)"; HRM_BACKUP_PASSWORD="$(env_value POSTGRES_BACKUP_PASSWORD)"
  [ -n "$HRM_PGADMIN_USER" ] && [ -n "$HRM_PGADMIN_PASSWORD" ] && [ -n "$HRM_BACKUP_PASSWORD" ] \
    || die "the restored .env lacks POSTGRES_USER, POSTGRES_PASSWORD or POSTGRES_BACKUP_PASSWORD"
  in_backup_image --network "$net" -e HRM_PGADMIN_USER -e HRM_PGADMIN_PASSWORD -e HRM_BACKUP_PASSWORD -e "HOST_UID=$(id -u)" -e "HOST_GID=$(id -g)" \
      -v "$WORK_DIR/set:/set:ro" -v "$WORK_DIR:/work" -- '
    set -euo pipefail
    export PGHOST=postgresql PGPORT=5432 PGUSER="$HRM_PGADMIN_USER" PGPASSWORD="$HRM_PGADMIN_PASSWORD" PGCONNECT_TIMEOUT=20
    q() { psql -X -q -At -v ON_ERROR_STOP=1 "$@"; }
    for i in $(seq 1 60); do q -d postgres -c "SELECT 1" > /dev/null 2>&1 && break; sleep 2; done
    # The roles: the snapshot'"'"'s globals, filtered for this cluster.
    q -d postgres -c "SELECT rolname FROM pg_roles" | sort > /tmp/existing
    awk "/^ALTER ROLE [^ ]+ WITH SUPERUSER/ {print \$3}" /set/databases/globals.sql | sort -u > /tmp/supers
    awk -v me="$HRM_PGADMIN_USER" "
      BEGIN { while ((getline l < \"/tmp/existing\") > 0) have[l]=1; while ((getline l < \"/tmp/supers\") > 0) sup[l]=1 }
      /^CREATE ROLE / { r=\$3; sub(/;\$/, \"\", r); if ((r in have) || (r in sup)) next; print; next }
      /^ALTER ROLE / { r=\$3; if ((r in sup) || r == me) next; print; next }
      /^GRANT / { line=\$0; sub(/ GRANTED BY [^ ;]+/, \"\", line); for (s in sup) if (index(line, \" TO \" s \" \") || index(line, \" TO \" s \";\")) next; print line; next }
      { print }" /set/databases/globals.sql > /work/state/globals-filtered.sql
    q -d postgres -f /work/state/globals-filtered.sql > /work/state/globals.log 2>&1 || { tail -3 /work/state/globals.log; exit 11; }
    # hrm_backup reads the counts: its password from the restored .env (the bootstrap sets it again at step 5).
    HRM_PWD="$HRM_BACKUP_PASSWORD" psql -X -q -v ON_ERROR_STOP=1 -d postgres <<SQL > /dev/null
\getenv pwd HRM_PWD
ALTER ROLE hrm_backup WITH LOGIN PASSWORD :'"'"'pwd'"'"';
SQL
    : > /work/state/databases.txt
    # Each database with its own owner, grants and settings (pg_restore --create): an empty database the cluster made at its
    # first start is dropped first; postgres itself is restored in place.
    for db in $(jq -r ".databases[].name" /set/manifest.json); do
      file="/set/$(jq -r --arg d "$db" ".databases[] | select(.name == \$d) | .file" /set/manifest.json)"
      exists="$(q -d postgres -c "SELECT count(*) FROM pg_database WHERE datname = '"'"'$db'"'"'")"
      if [ "$exists" = 1 ]; then
        used="$(q -d "$db" -c "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('"'"'pg_catalog'"'"', '"'"'information_schema'"'"') AND n.nspname NOT LIKE '"'"'pg\_%'"'"' AND c.relkind IN ('"'"'r'"'"', '"'"'p'"'"', '"'"'S'"'"', '"'"'v'"'"')")"
        [ "$used" = 0 ] || { echo "database $db is not empty ($used relations): refusing to restore over it"; exit 12; }
      fi
      t0=$(date +%s)
      if [ "$db" = postgres ]; then
        pg_restore -d postgres --exit-on-error "$file" > "/work/state/restore-$db.log" 2>&1 \
          || { echo "pg_restore of $db failed: $(tail -2 /work/state/restore-$db.log | tr "\n" " ")"; exit 13; }
      else
        [ "$exists" = 0 ] || q -d postgres -c "DROP DATABASE \"$db\""
        pg_restore --create -d postgres --exit-on-error "$file" > "/work/state/restore-$db.log" 2>&1 \
          || { echo "pg_restore --create of $db failed: $(tail -2 /work/state/restore-$db.log | tr "\n" " ")"; exit 13; }
      fi
      echo "$db $(( $(date +%s) - t0 ))" >> /work/state/databases.txt
    done
    export PGUSER=hrm_backup PGPASSWORD="$HRM_BACKUP_PASSWORD"
    cp /set/manifest.json /work/state/manifest.json
    bash /opt/hrm-backup/verify-restore.sh --system --manifest /work/state/manifest.json --out /work/state/verify-restored.json --phase restored \
      > /work/state/verify-restored.log 2>&1 || { cat /work/state/verify-restored.log; exit 14; }
    chown -R "$HOST_UID:$HOST_GID" /work/state
  ' > "$STATE/databases.log" 2>&1 || die "$(tail -4 "$STATE/databases.log" | paste -sd ' ')"
  fact databasesRestored "$(wc -l < "$STATE/databases.txt")"
  fact countsAfterRestore "$(cat "$STATE/verify-restored.json")"
  done_step "$(wc -l < "$STATE/databases.txt") databases restored as the administrator (roles first; owners, grants, policies, FORCE kept); every table's count equals the manifest's (read as hrm_backup)"
fi

# -------------------------------------------------------------------------------------------------------- 5 bootstrap
if should_run bootstrap; then
  begin bootstrap
  rm -rf "$STATE/release"; mkdir -p "$STATE/release"
  docker run --rm --user 0:0 --network none -v "$STATE/release:/out" -e "HOST_UID=$(id -u)" -e "HOST_GID=$(id -g)" --entrypoint bash "$MIGRATE_IMAGE" \
    -c 'cp -r /app/efmigrations /out/ && cp /app/bootstrap/postgres-roles.conf /out/ && chown -R "$HOST_UID:$HOST_GID" /out' \
    > "$STATE/release.log" 2>&1 || die "the release's migration lists are missing from $MIGRATE_IMAGE (a release from before PLAN-70?): $(tail -1 "$STATE/release.log")"
  while IFS='|' read -r bundle base db prefix; do
    case "$bundle" in ''|'#'*) continue;; esac
    [ -f "$STATE/release/efmigrations/$bundle.txt" ] || die "no migration list for $bundle in $MIGRATE_IMAGE"
    sed "s/^/$db\t/" "$STATE/release/efmigrations/$bundle.txt"
  done < "$STATE/release/postgres-roles.conf" > "$STATE/release-migrations.tsv"
  in_backup_image --network none -v "$WORK_DIR/set:/set:ro" -v "$STATE:/state" -e "HOST_UID=$(id -u)" -e "HOST_GID=$(id -g)" -- '
    set -euo pipefail
    source /opt/hrm-backup/lib/ops070-manifest.sh
    ops070_manifest_unknown_migrations /set/manifest.json /state/release-migrations.tsv > /state/unknown-migrations.tsv
    cut -f1 /state/release-migrations.tsv | sort -u | while read -r db; do
      jq -e --arg d "$db" "any(.databases[]; .name == \$d)" /set/manifest.json > /dev/null || continue
      awk -F "\t" -v d="$db" "\$1 == d {print \$2}" /state/release-migrations.tsv | while read -r id; do
        jq -e --arg d "$db" --arg i "$id" "any(.databases[] | select(.name == \$d) | (.migrations // [])[]; . == \$i)" /set/manifest.json > /dev/null || printf "%s\t%s\n" "$db" "$id"
      done
    done > /state/pending-migrations.tsv
    chown "$HOST_UID:$HOST_GID" /state/unknown-migrations.tsv /state/pending-migrations.tsv
  ' > "$STATE/migrations.log" 2>&1 || die "the migration comparison failed: $(tail -2 "$STATE/migrations.log" | paste -sd ' ')"
  fact unknownMigrations "$(wc -l < "$STATE/unknown-migrations.tsv")"
  fact pendingMigrations "$(wc -l < "$STATE/pending-migrations.tsv")"
  if [ -s "$STATE/unknown-migrations.tsv" ]; then
    die "the snapshot is newer than the release $MIGRATE_IMAGE: it holds migration(s) the release does not know: $(head -5 "$STATE/unknown-migrations.tsv" | tr '\t\n' ': ')"
  fi
  if [ -s "$STATE/pending-migrations.tsv" ] && [ "$ALLOW_MIGRATIONS" = 0 ]; then
    die "the snapshot is older than the release: $(wc -l < "$STATE/pending-migrations.tsv") migration(s) to apply ($(head -3 "$STATE/pending-migrations.tsv" | tr '\t\n' ': ')...); restore with --allow-migrations, or with the snapshot's own release ($(manifest_value '.releaseTag'))"
  fi
  services_all="$(dc config --services 2>/dev/null)"
  if grep -qx volume-init <<< "$services_all"; then dc run --rm --no-deps volume-init > "$STATE/volume-init.log" 2>&1 || die "volume-init failed"; fi
  dc up -d --no-deps rabbitmq > "$STATE/rabbitmq-up.log" 2>&1 || die "RabbitMQ did not start"
  wait_healthy rabbitmq 300 || die "RabbitMQ did not become healthy in 300 s"
  dc run --rm --no-deps hrm-bootstrap > "$STATE/bootstrap.log" 2>&1 || die "hrm-bootstrap failed: $(grep -E 'ERROR|FAILED' "$STATE/bootstrap.log" | tail -2 | paste -sd ' ')"
  applied="$(sed -nE 's/.*"migrationsAppliedTotal": ?([0-9]+).*/\1/p' "$STATE/bootstrap.log" | tail -1)"
  fact bootstrapMigrationsApplied "${applied:-0}"
  if [ "${applied:-0}" != 0 ] && [ "$ALLOW_MIGRATIONS" = 0 ]; then die "hrm-bootstrap applied $applied migration(s) without --allow-migrations"; fi
  done_step "hrm-bootstrap: passwords set from the .env, TEN-002C and the named reads verified, ${applied:-0} migration(s) applied, nothing seeded; $(wc -l < "$STATE/pending-migrations.tsv") pending before (allowed: $([ "$ALLOW_MIGRATIONS" = 1 ] && echo yes || echo no))"
fi

# ------------------------------------------------------------------------------------------------------------ 6 start
if should_run start; then
  begin start
  # shellcheck disable=SC2086
  dc up -d --wait --wait-timeout "$WAIT_SECONDS" $SERVICES > "$STATE/up.log" 2>&1 \
    || die "the chain did not become healthy in ${WAIT_SECONDS}s: $(tail -3 "$STATE/up.log" | paste -sd ' ')"
  started="$(dc ps --status running -q | wc -l)"
  fact servicesStarted "\"$(json_escape "${SERVICES:-the whole chain}")\""
  done_step "$started container(s) running and healthy (${SERVICES:-the whole chain})"
fi

# ----------------------------------------------------------------------------------------------------------- 7 verify
if should_run verify; then
  begin verify
  net="$(pg_network)"
  export HRM_BACKUP_PASSWORD; HRM_BACKUP_PASSWORD="$(env_value POSTGRES_BACKUP_PASSWORD)"
  posture="$(manifest_value '.posture')"
  admin="$(env_value POSTGRES_USER)"
  # The acceptance chain has no posture file: its applications run on their roles (PLAN-69).
  [ "$CHAIN" = acceptance-prodlike ] && posture=least-privilege
  in_backup_image --network "$net" -e HRM_BACKUP_PASSWORD -e "HOST_UID=$(id -u)" -e "HOST_GID=$(id -g)" -v "$WORK_DIR/set:/set:ro" -v "$STATE:/state" -- "
    set -euo pipefail
    export PGHOST=postgresql PGPORT=5432 PGUSER=hrm_backup PGPASSWORD=\"\$HRM_BACKUP_PASSWORD\"
    bash /opt/hrm-backup/verify-restore.sh --system --manifest /set/manifest.json --out /state/verify-started.json --phase started \
      --expect-posture '$posture' --admin-user '$admin' > /state/verify-started.log 2>&1 || { cat /state/verify-started.log; chown \"\$HOST_UID:\$HOST_GID\" /state/verify-started.*; exit 21; }
    chown \"\$HOST_UID:\$HOST_GID\" /state/verify-started.*
  " > "$STATE/verify.log" 2>&1 || { fact verification "$(cat "$STATE/verify-started.json" 2>/dev/null || echo null)"; die "the verification after the start failed: $(tail -2 "$STATE/verify.log" | paste -sd ' ')"; }
  fact verification "$(cat "$STATE/verify-started.json")"
  fact posture "\"$posture\""
  done_step "counts (none lower than the manifest), relationships, row security and the connections' roles ($posture) verified"
fi

write_result true
log "restore of $PROJECT done in $(( $(date -u +%s) - START_EPOCH ))s; result: $RESULT"
if [ "$KEEP_WORK" = 0 ] && [ -z "$UNTIL" ]; then
  # The work folder holds the snapshot's .env and dumps: removed; the result is kept.
  rm -rf "$WORK_DIR/set" "$WORK_DIR/secrets" "$STATE/manifest.json"
fi
echo "$RESULT"
