#!/usr/bin/env bash
# PLAN-70 (P-7): the catalog fingerprint of one PostgreSQL cluster — scripts/sql/ops070-catalog-fingerprint.sql on every database
# that accepts connections, read as hrm_backup through the container's own local socket (never the administrator), the lines of
# all databases in one output. Two clusters, or one cluster before a backup and after its restore, are equal when their outputs
# are equal line for line (scripts/ci/acceptance-restore-drill.ps1: the CI drill, before and after; scripts/ops070-drill-proof.sh:
# the server's drill against the live system). Read-only: a catalog read, no row, no password, no OID.
#   bash scripts/ops070-catalog-fingerprint.sh --container <postgresql container id or name> [--out <file>]
set -euo pipefail

CONTAINER="" OUT=""
while [ $# -gt 0 ]; do
  case "$1" in
    --container) CONTAINER="${2:?}"; shift 2;;
    --out) OUT="${2:?}"; shift 2;;
    *) echo "ops070-catalog-fingerprint: unknown option $1 (--container <id> [--out <file>])" >&2; exit 2;;
  esac
done
[ -n "$CONTAINER" ] || { echo "ops070-catalog-fingerprint: --container is required" >&2; exit 2; }
SQL="$(cd "$(dirname "$0")" && pwd)/sql/ops070-catalog-fingerprint.sql"
[ -f "$SQL" ] || { echo "ops070-catalog-fingerprint: $SQL is missing" >&2; exit 2; }

dbs="$(docker exec "$CONTAINER" psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup -d postgres \
  -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY 1")" \
  || { echo "ops070-catalog-fingerprint: the databases could not be listed as hrm_backup in $CONTAINER" >&2; exit 1; }
[ -n "$dbs" ] || { echo "ops070-catalog-fingerprint: no database listed in $CONTAINER" >&2; exit 1; }

tmp="$(mktemp)"
trap 'rm -f "$tmp" "$tmp.err"' EXIT
for db in $dbs; do
  docker exec -i "$CONTAINER" psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup -d "$db" < "$SQL" >> "$tmp" 2> "$tmp.err" \
    || { echo "ops070-catalog-fingerprint: $db failed: $(tail -2 "$tmp.err" | paste -sd ' ')" >&2; rm -f "$tmp.err"; exit 1; }
done
rm -f "$tmp.err"
if [ -n "$OUT" ]; then cp "$tmp" "$OUT"; else cat "$tmp"; fi
