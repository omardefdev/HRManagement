#!/usr/bin/env bash
# PLAN-70 (P-4): the backup catalog of the single host — one JSON line per run, beside the restic repository
# ($BACKUP_DIR/backup-catalog.jsonl), and the service's state file ($BACKUP_DIR/state.json: when the service first started).
# Sourced by scripts/ops070-backup.sh, scripts/ops070-backup-loop.sh and scripts/verify-backup-catalog.sh (one place for the
# format). A line never holds a secret: reasons are the failing step's own message, with anything that looks like a
# connection string's password, a URL's credentials or a key=value secret masked (ops070_mask).
#
# A line (schema ops070-catalog-1):
#   {"schema","runId","trigger","startedUtc","finishedUtc","durationSeconds","status":"ok|failed","failedStep","reason",
#    "snapshotId","releaseTag","posture","databases","volumes","stagingBytes","repositoryBytes",
#    "offsite":"ok|failed|not-configured","offsiteReason","offsiteSnapshotId","retention":{"kept","removed"}|null,
#    "check":"ok|failed|not-run","checkReason"}

OPS070_CATALOG_SCHEMA="ops070-catalog-1"

ops070_catalog_path() { printf '%s' "${BACKUP_CATALOG_PATH:-${BACKUP_DIR:-/backup}/backup-catalog.jsonl}"; }
ops070_state_path() { printf '%s' "${BACKUP_STATE_PATH:-${BACKUP_DIR:-/backup}/state.json}"; }
ops070_now() { date -u +%Y-%m-%dT%H:%M:%SZ; }
ops070_epoch() { date -u -d "$1" +%s 2>/dev/null || echo 0; }

# Masks what could be a secret in a free-text reason: password=..., Password=...;, user:pass@ in a URL, long base64/hex runs.
ops070_mask() {
  # A password= value and a URL's credentials always; a run of 32+ key-like characters when it holds a digit, a capital or a
  # "+" (a generated key, hex or base64), so a long lower-case file name (volumes/acceptance_data_protection.tar) stays named.
  local s out="" tok re='[A-Za-z0-9+/_-]{32,}' keylike='[0-9A-Z+]'
  s="$(printf '%s' "$1" | tr '\n\r\t' '   ' | sed -E \
    -e 's/([Pp][Aa][Ss][Ss][Ww][Oo][Rr][Dd][A-Za-z_]*[=:] ?)[^ ;,"]+/\1***/g' \
    -e 's#(://)[^/@ ]+@#\1***@#g')"
  while [[ "$s" =~ $re ]]; do
    tok="${BASH_REMATCH[0]}"
    out+="${s%%"$tok"*}"
    s="${s#*"$tok"}"
    if [[ "$tok" =~ $keylike ]]; then out+='***'; else out+="$tok"; fi
  done
  printf '%s' "$out$s" | cut -c1-600
}

# The service's first start, written once (the health rule's "first day").
ops070_state_init() {
  local state
  state="$(ops070_state_path)"
  [ -f "$state" ] && return 0
  mkdir -p "$(dirname "$state")"
  jq -n --arg t "$(ops070_now)" '{firstStartUtc:$t}' > "$state.tmp" && mv "$state.tmp" "$state"
}

ops070_first_start() {
  local state
  state="$(ops070_state_path)"
  [ -f "$state" ] || return 0
  jq -r '.firstStartUtc // empty' "$state" 2>/dev/null || printf ''  # an unreadable state file counts as none (the health rule then fails)
}

# Appends one line. Arguments are name=value pairs; numbers and JSON values go through --argjson (name:=json).
ops070_catalog_append() {
  local catalog args=() kv name value
  catalog="$(ops070_catalog_path)"
  mkdir -p "$(dirname "$catalog")"
  for kv in "$@"; do
    case "$kv" in
      *:=*) name="${kv%%:=*}"; value="${kv#*:=}"; args+=(--argjson "$name" "${value:-null}");;
      *=*) name="${kv%%=*}"; value="${kv#*=}"; args+=(--arg "$name" "$value");;
    esac
  done
  jq -cn --arg schema "$OPS070_CATALOG_SCHEMA" "${args[@]}" '$ARGS.named' >> "$catalog"
}

# The last line (the last run), or nothing.
ops070_catalog_last() {
  local catalog
  catalog="$(ops070_catalog_path)"
  [ -s "$catalog" ] || return 0
  grep -v '^[[:space:]]*$' "$catalog" | tail -1
}

# The last line with status ok, or nothing.
ops070_catalog_last_ok() {
  local catalog
  catalog="$(ops070_catalog_path)"
  [ -s "$catalog" ] || return 0
  grep -v '^[[:space:]]*$' "$catalog" | jq -cR 'fromjson? | select(.status == "ok")' | tail -1
}
