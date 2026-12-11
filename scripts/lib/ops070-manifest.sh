#!/usr/bin/env bash
# PLAN-70 (P-5, P-7): the backup set's manifest.json — written by scripts/ops070-backup.sh, read back by its verify step and
# by scripts/ops070-restore.sh before anything is restored. One place for the checks, so the backup and the restore agree.
#
# manifest.json (schema ops070-manifest-1):
#   {"schema", "setVersion", "createdUtc", "runId", "releaseTag", "posture", "fileProvider", "postgresVersion",
#    "resticVersion", "pgDumpVersion",
#    "databases": [{"name", "sizeBytes", "file", "dumpStartedUtc", "dumpFinishedUtc", "lastMigration", "migrations": [ids],
#                   "tables": [{"schema", "table", "rows"}]}],
#    "globals": {"file", "noRolePasswords": true},
#    "volumes": [{"name", "file", "entries"}],
#    "secrets": {"envFile", "secretsDir": "<file>|null"},
#    "files": [{"path", "sha256", "bytes"}]}
# Every path is relative to the set's root. No value of a secret is ever in it (the .env's SHA-256 only).

OPS070_MANIFEST_SCHEMA="ops070-manifest-1"

# Every file the manifest lists exists under <root> with its SHA-256 and size; no file of the set is missing from the
# manifest (the run's own working folder .work/ is not part of the set). Prints one line per problem (the file's path and what
# differs) and returns 1 when there is any.
ops070_manifest_check_files() { # <manifest.json> <root>
  local manifest="$1" root="$2" bad=0 path want bytes got size listed
  [ -f "$manifest" ] || { echo "manifest.json is missing"; return 1; }
  jq -e --arg s "$OPS070_MANIFEST_SCHEMA" '.schema == $s' "$manifest" >/dev/null 2>&1 || { echo "manifest.json is not $OPS070_MANIFEST_SCHEMA"; return 1; }
  while IFS=$'\t' read -r path want bytes; do
    [ -n "$path" ] || continue
    if [ ! -f "$root/$path" ]; then echo "$path: listed in the manifest, missing from the set"; bad=1; continue; fi
    got="$(sha256sum "$root/$path" | cut -d' ' -f1)"
    size="$(stat -c %s "$root/$path")"
    if [ "$got" != "$want" ]; then echo "$path: sha256 ${got:0:12}.. differs from the manifest's ${want:0:12}.."; bad=1;
    elif [ "$size" != "$bytes" ]; then echo "$path: $size bytes, the manifest says $bytes"; bad=1; fi
  done < <(jq -r '.files[] | [.path, .sha256, (.bytes|tostring)] | @tsv' "$manifest")
  listed="$(jq -r '.files[].path' "$manifest" | sort)"
  while IFS= read -r path; do
    [ -n "$path" ] || continue
    grep -qxF "$path" <<< "$listed" || { echo "$path: in the set, not in the manifest"; bad=1; }
  done < <(cd "$root" && find . -type f ! -name manifest.json ! -path './.work/*' | sed 's#^\./##' | sort)
  return "$bad"
}

# The manifest lists exactly the databases of <list-file> (one name per line, the cluster's non-template databases).
ops070_manifest_compare_databases() { # <manifest.json> <list-file>
  local manifest="$1" list="$2" bad=0 name
  while IFS= read -r name; do
    [ -n "$name" ] || continue
    jq -e --arg n "$name" 'any(.databases[]; .name == $n)' "$manifest" >/dev/null || { echo "database $name is on the cluster, not in the manifest"; bad=1; }
  done < "$list"
  while IFS= read -r name; do
    grep -qxF "$name" "$list" || { echo "database $name is in the manifest, not on the cluster"; bad=1; }
  done < <(jq -r '.databases[].name' "$manifest")
  return "$bad"
}

# Every volume named in <expected> (space-separated) is in the manifest, with its archive listed in files[].
ops070_manifest_compare_volumes() { # <manifest.json> "<expected names>"
  local manifest="$1" expected="$2" bad=0 name file
  for name in $expected; do
    file="$(jq -r --arg n "$name" '.volumes[] | select(.name == $n) | .file' "$manifest")"
    if [ -z "$file" ]; then echo "volume $name of the set is not in the manifest"; bad=1; continue; fi
    jq -e --arg f "$file" 'any(.files[]; .path == $f)' "$manifest" >/dev/null || { echo "volume $name: archive $file is not in files[]"; bad=1; }
  done
  return "$bad"
}

# The release's view: prints "<database>\t<migration id>" for each migration the manifest holds that <known-file> (lines
# "<database>\t<migration id>" of the release) does not: a snapshot newer than the release.
ops070_manifest_unknown_migrations() { # <manifest.json> <known-file>
  local manifest="$1" known="$2"
  jq -r '.databases[] | .name as $d | (.migrations // [])[] | [$d, .] | @tsv' "$manifest" | while IFS= read -r line; do
    grep -qxF "$line" "$known" || printf '%s\n' "$line"
  done
}
