#!/usr/bin/env bash
# PLAN-70 (P-7): the restore in one command — a working system from one restic snapshot, into an EMPTY Compose project.
#
#   RESTIC_PASSWORD=<the repository's key, from the environment only> \
#   bash scripts/ops070-restore.sh --repository <path | s3:https://...> --project <name> --target-env <file to write> \
#        [--snapshot <id>] [--chain single-host | acceptance-prodlike | custom --compose-files "<a.yml b.yml>"] [--drill]
#        [--services "<s1 s2 ...>"]
#        [--into-empty-project] [--allow-migrations] [--until <step>] [--from <step>] [--work-dir <dir>] [--result <file>]
#        [--backup-image <ref>] [--migrate-image <ref>] [--release-dir <dir>] [--release-tag <tag>] [--keep-work]
#        [--secrets-dir <dir>]   where the set's secrets folder (the Data Protection certificate, when one is made) is written:
#                                default <target-env's folder>/../secrets on the single host (/opt/hrm/secrets), the drill's
#                                <target-env's folder>/secrets, else <target-env's folder>/secrets-restored; refused when not empty.
#   bash scripts/ops070-restore.sh --remove --project <name> --target-env <file> [--chain ...] [--drill] [--work-dir <dir>]
#        removes a restored project (a drill's): its containers, volumes and networks, then its .env and work folder; the
#        live project is refused by name, and the proof that nothing is left is printed.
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
SECRETS_DIR="" UNTIL="" FROM="" WORK_DIR="" RESULT="" BACKUP_IMAGE="" MIGRATE_IMAGE="" RELEASE_DIR="$(pwd)" RELEASE_TAG="" KEEP_WORK=0 REMOVE=0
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
    --remove) REMOVE=1; shift;;
    --secrets-dir) SECRETS_DIR="${2:?}"; shift 2;;
    *) echo "ops070-restore: unknown option $1" >&2; exit 2;;
  esac
done

step_index() { local i; for i in "${!STEPS[@]}"; do [ "${STEPS[$i]}" = "$1" ] && { echo "$i"; return 0; }; done; echo -1; }
[ "$REMOVE" = 1 ] || [ -n "$REPOSITORY" ] || { echo "ops070-restore: --repository is required" >&2; exit 2; }
[ -n "$PROJECT" ] && [ -n "$TARGET_ENV" ] || { echo "ops070-restore: --project and --target-env are required" >&2; exit 2; }
[[ "$PROJECT" =~ ^[a-z0-9][a-z0-9_-]*$ ]] || { echo "ops070-restore: invalid project name" >&2; exit 2; }
[ -z "$UNTIL" ] || [ "$(step_index "$UNTIL")" -ge 0 ] || { echo "ops070-restore: --until must be one of ${STEPS[*]}" >&2; exit 2; }
[ -z "$FROM" ] || [ "$(step_index "$FROM")" -ge 0 ] || { echo "ops070-restore: --from must be one of ${STEPS[*]}" >&2; exit 2; }
[ "$REMOVE" = 1 ] || [ -n "${RESTIC_PASSWORD:-}" ] || { echo "ops070-restore: RESTIC_PASSWORD (the repository's key) must be in the environment" >&2; exit 2; }
case "$CHAIN" in single-host|acceptance-prodlike) ;; custom) [ -n "$COMPOSE_FILES" ] || { echo "ops070-restore: --chain custom needs --compose-files" >&2; exit 2; };; *) echo "ops070-restore: --chain single-host | acceptance-prodlike | custom" >&2; exit 2;; esac
[ "$DRILL" = 0 ] || [ "$CHAIN" = single-host ] || { echo "ops070-restore: --drill applies to the single-host chain" >&2; exit 2; }
# A restore (or a removal) never touches the live single host's project, whatever the chain.
if [ "$PROJECT" = "${HRM_LIVE_PROJECT:-hrm}" ]; then
  echo "ops070-restore: refusing the live project name '$PROJECT' (a restore goes into an empty project of its own; on a new host with no live system, set HRM_LIVE_PROJECT=none)" >&2; exit 2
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
# grep where "no line matched" is an answer, not a failure: exit 1 is accepted, any other error still stops the script.
grep_or_none() { grep "$@" || [ "$?" -eq 1 ]; }
project_volumes() { docker volume ls -q | grep_or_none "^${PROJECT}_"; }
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
  # One line per fact: a value printed over several lines (jq's pretty output) is joined, so the result stays one JSON object.
  local f="$STATE/facts.d"; mkdir -p "$f"; printf '%s' "$2" | tr -d '\n\r' > "$f/$1"
  (cd "$f" && for k in *; do printf '"%s":%s\n' "$k" "$(cat "$k")"; done) | paste -sd, > "$STATE/facts.json"
}

# ------------------------------------------------------------------------------------------------------------ the chain
env_value() { # the value Compose interpolates: the process environment first, then the target .env (never printed)
  local from_env="${!1:-}"
  if [ -n "$from_env" ]; then printf '%s' "$from_env"; return 0; fi
  if [ -f "$TARGET_ENV" ]; then awk -v k="$1" -F= '$1==k { v=substr($0, length(k)+2) } END { gsub(/^"|"$/, "", v); printf "%s", v }' "$TARGET_ENV"; fi
}
default_secrets_dir() {
  local envdir; envdir="$(cd "$(dirname "$TARGET_ENV")" && pwd)"
  if [ "$DRILL" = 1 ]; then printf '%s' "$envdir/secrets"
  elif [ "$CHAIN" = single-host ]; then printf '%s' "$(dirname "$envdir")/secrets"
  else printf '%s' "$envdir/secrets-restored"; fi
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
    if [ "$DRILL" = 1 ]; then
      files="$files -f docker-compose.restore-drill.yml"
    elif [ -n "$(env_value BACKUP_OFFSITE_REPOSITORY)" ]; then
      files="$files -f docker-compose.backup-offsite.yml"   # as remote-deploy.sh: the restored hrm-backup's way out
    fi
  fi
  printf '%s' "$files"
}
# shellcheck disable=SC2046
dc() { docker compose -p "$PROJECT" --env-file "$TARGET_ENV" --profile full-stack $(compose_files) "$@"; }

GIVEN_BACKUP_IMAGE="$BACKUP_IMAGE"; GIVEN_MIGRATE_IMAGE="$MIGRATE_IMAGE"
images() { # the release's reader and migrator: given, else (single host) HRM_IMAGE_REPO + the tag, else the local builds
  local repo tag
  BACKUP_IMAGE="$GIVEN_BACKUP_IMAGE"; MIGRATE_IMAGE="$GIVEN_MIGRATE_IMAGE"
  if [ "$CHAIN" != single-host ]; then
    BACKUP_IMAGE="${BACKUP_IMAGE:-hr-backup:local}"; MIGRATE_IMAGE="${MIGRATE_IMAGE:-hr-migrate:local}"; return 0
  fi
  [ -n "$BACKUP_IMAGE" ] && [ -n "$MIGRATE_IMAGE" ] && return 0
  # The single host pulls its images from the registry: before the env step only the process environment can name it.
  repo="$(env_value HRM_IMAGE_REPO)"; tag="${RELEASE_TAG:-$(env_value IMAGE_TAG)}"
  [ -n "$repo" ] && [ -n "$tag" ] || die "the single host's images need HRM_IMAGE_REPO (e.g. ghcr.io/<owner>/hrmanagement) and a tag (--release-tag, or IMAGE_TAG) in the environment, or --backup-image and --migrate-image"
  BACKUP_IMAGE="${BACKUP_IMAGE:-$repo/hr-backup:$tag}"; MIGRATE_IMAGE="${MIGRATE_IMAGE:-$repo/hr-migrate:$tag}"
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

if [ "$REMOVE" = 1 ]; then
  # A drill's removal: never the live project (refused above), never a project this run cannot name.
  CURRENT_STEP=remove
  [ -f "$TARGET_ENV" ] || die "$TARGET_ENV does not exist: the project's compose files cannot be read without it"
  dc down --volumes --remove-orphans > "$STATE/down.log" 2>&1 || die "docker compose down -v of $PROJECT failed: $(tail -2 "$STATE/down.log" | paste -sd ' ')"
  for v in $(project_volumes); do docker volume rm "$v" > /dev/null; done
  left_c="$(docker ps -aq --filter "label=com.docker.compose.project=$PROJECT" | wc -l)"
  left_v="$(project_volumes | wc -l)"
  left_n="$(docker network ls -q --filter "label=com.docker.compose.project=$PROJECT" | wc -l)"
  [ "$DRILL" = 1 ] && rm -rf "${SECRETS_DIR:-$(default_secrets_dir)}"
  rm -f "$TARGET_ENV"
  record_step remove ok "containers left $left_c, volumes left $left_v, networks left $left_n" 0
  printf 'removed %s: containers left %s, volumes left %s, networks left %s, env removed %s\n' "$PROJECT" "$left_c" "$left_v" "$left_n" "$([ -f "$TARGET_ENV" ] && echo no || echo yes)"
  [ "$left_c" = 0 ] && [ "$left_v" = 0 ] && [ "$left_n" = 0 ] || exit 1
  [ "$KEEP_WORK" = 1 ] || rm -rf "$WORK_DIR"
  exit 0
fi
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
  if [ -f "$TARGET_ENV" ] && [ "$(cat "$STATE/env-written" 2>/dev/null)" != "$TARGET_ENV" ]; then
    # A drill writes a new file of its own (never over an existing one, the live .env least of all); a restore may find the
    # snapshot's own .env already in place, never another.
    [ "$DRILL" = 0 ] || die "$TARGET_ENV exists: a drill writes its own new .env, never over an existing file"
    cmp -s "$TARGET_ENV" "$WORK_DIR/set/secrets/env" || die "$TARGET_ENV exists and differs from the snapshot's .env (a restore never overwrites a running system's secrets)"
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
  printf '%s' "$TARGET_ENV" > "$STATE/env-written"
  secrets_dir=absent
  if [ -f "$WORK_DIR/set/secrets/secrets-dir.tar" ]; then
    secrets_dir="${SECRETS_DIR:-$(default_secrets_dir)}"
    if [ -d "$secrets_dir" ] && [ -n "$(ls -A "$secrets_dir")" ] && [ "$(cat "$STATE/secrets-written" 2>/dev/null)" != "$secrets_dir" ]; then
      die "$secrets_dir is not empty: a restore never overwrites a secrets folder (--secrets-dir names another)"
    fi
    mkdir -p "$secrets_dir"; chmod 700 "$secrets_dir"
    tar -C "$secrets_dir" -xpf "$WORK_DIR/set/secrets/secrets-dir.tar" || die "could not write the secrets folder to $secrets_dir"
    printf '%s' "$secrets_dir" > "$STATE/secrets-written"
    fact secretsDir "\"$(json_escape "$secrets_dir")\""
  fi
  fact targetEnv "\"$(json_escape "$TARGET_ENV")\""
  images   # the restored .env names the registry and the tag now
  done_step "the snapshot's .env written to $TARGET_ENV (mode 600$([ "$DRILL" = 1 ] && echo ', with the drill isolation values')); secrets folder: $secrets_dir"
fi
[ -f "$TARGET_ENV" ] || die "$TARGET_ENV does not exist (the env step writes it)"

# ---------------------------------------------------------------------------------------------------------- 3 volumes
volume_empty() { # fails closed: a volume that cannot be looked into is never "empty"
  local listing
  listing="$(docker run --rm --network none -v "$1:/v:ro" --entrypoint sh "$BACKUP_IMAGE" -c 'ls -A /v')" || die "could not look into volume $1"
  [ -z "$listing" ]
}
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
  # The rendered realm and its reconcile plan, as remote-deploy.sh fills keycloak_import before every up (keycloak-reconcile,
  # which the applications wait for, reads it). From the release being restored to; the snapshot's public names replaced by the
  # target's (a drill's own *.hrm-drill.test), so the restored realm's redirect URIs are the target's.
  realm_src="$RELEASE_DIR/deploy/vps/keycloak-import"
  chain_volumes="$(dc config --volumes 2> "$STATE/config.err")" || die "docker compose config failed: $(tail -2 "$STATE/config.err" | paste -sd ' ')"
  if grep -qx keycloak_import <<< "$chain_volumes" && [ -f "$realm_src/reconcile-plan.tsv" ] && [ -f "$realm_src/realm-hrmanagement.json" ]; then
    kvol="${PROJECT}_keycloak_import"
    if docker volume inspect "$kvol" > /dev/null 2>&1; then
      volume_empty "$kvol" || [ "$INTO_EMPTY" = 1 ] || die "volume $kvol holds data: refusing to fill it"
    else
      docker volume create --label "com.docker.compose.project=$PROJECT" --label "com.docker.compose.volume=keycloak_import" \
        --label "com.docker.compose.version=$compose_version" "$kvol" > /dev/null
    fi
    snapshot_value() { awk -v k="$1" -F= '$1==k { v=substr($0, length(k)+2) } END { gsub(/^"|"$/, "", v); printf "%s", v }' "$WORK_DIR/set/secrets/env"; }
    tar -C "$realm_src" -cf - realm-hrmanagement.json reconcile-plan.tsv \
      | docker run --rm -i --network none -v "$kvol:/import" -e "SA=$(snapshot_value APP_DOMAIN)" -e "SS=$(snapshot_value SSO_DOMAIN)" \
          -e "DA=$(env_value APP_DOMAIN)" -e "DS=$(env_value SSO_DOMAIN)" --entrypoint bash "$BACKUP_IMAGE" -c '
            set -euo pipefail
            find /import -mindepth 1 -delete; tar -C /import -xf -
            if [ -n "$SS" ] && [ -n "$DS" ] && [ "$SS" != "$DS" ]; then sed -i -e "s|${SS//./\\.}|${DS}|g" /import/realm-hrmanagement.json /import/reconcile-plan.tsv; fi
            if [ -n "$SA" ] && [ -n "$DA" ] && [ "$SA" != "$DA" ]; then sed -i -e "s|${SA//./\\.}|${DA}|g" /import/realm-hrmanagement.json /import/reconcile-plan.tsv; fi
            chmod 644 /import/*' || die "could not fill $kvol from $realm_src"
    names="$names keycloak_import(rendered)"
  fi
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
  for init in $(grep -E 'volume-init$' <<< "$services_all"); do
    dc run --rm --no-deps "$init" > "$STATE/$init.log" 2>&1 || die "$init failed: $(tail -1 "$STATE/$init.log")"
  done
  dc up -d --no-deps rabbitmq > "$STATE/rabbitmq-up.log" 2>&1 || die "RabbitMQ did not start"
  wait_healthy rabbitmq 300 || die "RabbitMQ did not become healthy in 300 s"
  dc run --rm --no-deps hrm-bootstrap > "$STATE/bootstrap.log" 2>&1 || die "hrm-bootstrap failed: $(grep -E 'ERROR|FAILED' "$STATE/bootstrap.log" | tail -2 | paste -sd ' ')"
  applied="$(sed -nE 's/.*"migrationsAppliedTotal": ?([0-9]+).*/\1/p' "$STATE/bootstrap.log" | tail -1)"
  fact bootstrapMigrationsApplied "${applied:-0}"
  if [ "${applied:-0}" != 0 ] && [ "$ALLOW_MIGRATIONS" = 0 ]; then die "hrm-bootstrap applied $applied migration(s) without --allow-migrations"; fi
  done_step "hrm-bootstrap: passwords set from the .env, TEN-002C and the named reads verified, ${applied:-0} migration(s) applied, nothing seeded; $(wc -l < "$STATE/pending-migrations.tsv") pending before (allowed: $([ "$ALLOW_MIGRATIONS" = 1 ] && echo yes || echo no))"
fi

# ------------------------------------------------------------------------------------------------------------ 6 start
# Name what refused: a container that exited, restarts, is unhealthy or never finished starting, with its own refusal line
# (the key-ring canary of HR.Core, AC-OPS-70e, says "حلقة مفاتيح حماية البيانات لا تطابق البيانات المخزنة").
collect_refusals() {
  : > "$STATE/refusals.txt"
  local c st line
  for c in $(dc ps -a -q); do
    st="$(docker inspect -f '{{index .Config.Labels "com.docker.compose.service"}} {{.State.Status}} exit={{.State.ExitCode}} restarts={{.RestartCount}} {{if .State.Health}}{{.State.Health.Status}}{{end}}' "$c")"
    case "$st" in
      *" running exit=0 restarts=0 healthy"|*" exited exit=0 "*) continue;;
    esac
    # A running application without a health check that logged its start is not a refusal.
    docker logs --tail 400 "$c" > "$STATE/container.log" 2>&1
    case "$st" in
      *-web" running exit=0 restarts=0 "|hr-gateway" running exit=0 restarts=0 ") grep -q 'Application started' "$STATE/container.log" && continue;;
      *" running exit=0 restarts=0 ") continue;;
    esac
    # The canary's own line first, then any other refusal; never a stack frame ("   at ...").
    line="$(grep_or_none -vE '^[[:space:]]+at ' "$STATE/container.log" | grep_or_none -E 'EmployeePiiKeyRingCanary|حلقة مفاتيح' | tail -1 | cut -c1-300)"
    [ -n "$line" ] || line="$(grep_or_none -vE '^[[:space:]]+at ' "$STATE/container.log" | grep_or_none -E 'DataProtection|Unhandled exception|refus|FATAL' | tail -1 | cut -c1-300)"
    printf '%s: %s\n' "$st" "${line:-no refusal line in its log}" >> "$STATE/refusals.txt"
  done
  rm -f "$STATE/container.log"
  fact refusals "\"$(json_escape "$(paste -sd ';' "$STATE/refusals.txt")")\""
}

if should_run start; then
  begin start
  started_at="$(date -u +%s)"
  # shellcheck disable=SC2086
  if ! dc up -d --wait --wait-timeout "$WAIT_SECONDS" $SERVICES > "$STATE/up.log" 2>&1; then
    collect_refusals
    die "the chain did not become healthy in ${WAIT_SECONDS}s: $(tail -2 "$STATE/up.log" | paste -sd ' ') | $(paste -sd ';' "$STATE/refusals.txt")"
  fi
  # --wait proves "healthy" only where a service has a health check; the acceptance chain's applications have none, so there
  # "running" could still end in a refusal of a start-up check (the key-ring canary). An application (*-web, hr-gateway)
  # without a health check counts once its host logged "Application started"; one that exits or restarts three times, or is
  # not started within the same wait, is a refusal.
  while :; do
    waiting=0; looping=0
    for c in $(dc ps -a -q); do
      svc="$(docker inspect -f '{{index .Config.Labels "com.docker.compose.service"}}' "$c")"
      case "$svc" in *-web|hr-gateway) ;; *) continue;; esac
      read -r status restarts health <<< "$(docker inspect -f '{{.State.Status}} {{.RestartCount}} {{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$c")"
      [ "$restarts" -lt 3 ] && [ "$status" != exited ] && [ "$status" != dead ] || { looping=$((looping + 1)); continue; }
      if [ "$health" = none ]; then
        docker logs "$c" > "$STATE/app.log" 2>&1
        grep -q 'Application started' "$STATE/app.log" || waiting=$((waiting + 1))
      elif [ "$health" != healthy ]; then
        waiting=$((waiting + 1))
      fi
    done
    rm -f "$STATE/app.log"
    [ "$looping" = 0 ] && [ "$waiting" = 0 ] && break
    if [ "$looping" -gt 0 ] || [ $(( $(date -u +%s) - started_at )) -ge "$WAIT_SECONDS" ]; then
      collect_refusals
      die "the chain's applications did not all start ($looping stopped or restarting, $waiting not started within ${WAIT_SECONDS}s): $(paste -sd ';' "$STATE/refusals.txt")"
    fi
    sleep 5
  done
  started="$(dc ps --status running -q | wc -l)"
  fact servicesStarted "\"$(json_escape "${SERVICES:-the whole chain}")\""
  done_step "$started container(s) running; every application healthy or started (${SERVICES:-the whole chain})"
fi

# ----------------------------------------------------------------------------------------------------------- 7 verify
if should_run verify; then
  begin verify
  net="$(pg_network)"
  export HRM_BACKUP_PASSWORD; HRM_BACKUP_PASSWORD="$(env_value POSTGRES_BACKUP_PASSWORD)"
  # The posture the started chain runs in is the one its compose files give (compose_files, as remote-deploy.sh): demo only
  # when the deployment is a demo and its .env asks for (or leaves empty) the demo posture; the manifest's is what hrm-backup saw.
  posture="$(manifest_value '.posture')"
  if [ "$CHAIN" = single-host ]; then
    posture=least-privilege
    if [ "$(env_value HRM_DEPLOYMENT_MODE)" = demo ]; then case "$(env_value HRM_DB_POSTURE)" in ""|demo) posture=demo;; esac; fi
  fi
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
  rm -rf "$WORK_DIR/set" "$STATE/manifest.json"
fi
echo "$RESULT"
