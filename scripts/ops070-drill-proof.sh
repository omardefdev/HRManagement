#!/usr/bin/env bash
# PLAN-70 (P-15, AC-OPS-70d and f): the proof of a same-host restore drill, run ON the server from the release directory,
# beside the live system, after scripts/ops070-restore.sh --drill has started the drill's project. Read-only towards both:
#   sign-in   a demo user through the drill's own edge (127.0.0.1:<port>, the drill's names, Caddy's internal CA), the way the
#             server checks sign in (the gateway's challenge, Keycloak's form, the form_post back), polled until it works; the
#             epoch of the first success is the end of the recovery time;
#   national  employees whose national number is protected at rest: each page of the drill shows the same national numbers in
#             full as the same user's page on the live system;
#   documents Clean documents of the drill's File.Storage: each stored object's SHA-256 equals the recorded one, and one is
#             downloaded through the API by its uploader with that SHA-256;
#   isolation each broker's connections come from its own project's networks only; the drill's HR.Core logs no sent
#             notification; the drill's candidate notifications by status are the same after a minute and a half.
# Prints one JSON object. The demo users' password is read from the drill's .env into a variable and sent to curl on stdin;
# nothing secret is printed or written.
#   bash scripts/ops070-drill-proof.sh --project hrm-restore-drill --env /opt/hrm/restore-drill/.env --port 18443 \
#        --live-env /opt/hrm/shared/.env [--live-project hrm] [--user hradmin] [--signin-seconds 900]
set -euo pipefail
umask 077

PROJECT="" ENV_FILE="" PORT="18443" LIVE_ENV="/opt/hrm/shared/.env" LIVE_PROJECT="hrm" DEMO_USER="hradmin" SIGNIN_SECONDS=900
while [ $# -gt 0 ]; do
  case "$1" in
    --project) PROJECT="$2"; shift 2;;
    --env) ENV_FILE="$2"; shift 2;;
    --port) PORT="$2"; shift 2;;
    --live-env) LIVE_ENV="$2"; shift 2;;
    --live-project) LIVE_PROJECT="$2"; shift 2;;
    --user) DEMO_USER="$2"; shift 2;;
    --signin-seconds) SIGNIN_SECONDS="$2"; shift 2;;
    *) echo "ops070-drill-proof: unknown option $1" >&2; exit 2;;
  esac
done
[ -n "$PROJECT" ] && [ -f "$ENV_FILE" ] && [ -f "$LIVE_ENV" ] || { echo "ops070-drill-proof: --project, --env and --live-env are required" >&2; exit 2; }
[ "$PROJECT" != "$LIVE_PROJECT" ] || { echo "ops070-drill-proof: the drill's project cannot be the live one" >&2; exit 2; }

WORK="$(mktemp -d)"
# Whatever stops the proof, it prints one JSON object naming the step: a stop is a failed proof, never a silent one.
STEP=start; printed=0; err_line=""
trap 'err_line=$LINENO' ERR
on_exit() {
  local rc=$?
  if [ "$printed" = 0 ]; then printf '{"ok":false,"step":"%s","detail":"the proof stopped (exit %s, line %s)"}\n' "$STEP" "$rc" "${err_line:-?}"; fi
  rm -rf "$WORK"
}
trap on_exit EXIT
fail_json() { printf '{"ok":false,"step":"%s","detail":"%s"}\n' "$1" "$(json_escape "$2")"; printed=1; exit 1; }
value() { awk -v k="$2" -F= '$1==k { v=substr($0, length(k)+2) } END { gsub(/^"|"$/, "", v); printf "%s", v }' "$1"; }
json_escape() { printf '%s' "$1" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g' | tr -d '\000-\037'; }
# grep where "no line matched" is an answer, not a failure: exit 1 is accepted, any other error still stops the script.
grep_or_none() { grep "$@" || [ "$?" -eq 1 ]; }
cid() { docker ps -q --filter "label=com.docker.compose.project=$1" --filter "label=com.docker.compose.service=$2" | head -1; }
psql_ro() { docker exec "$1" psql -X -q -At -v ON_ERROR_STOP=1 -U hrm_backup -d "$2" -c "$3"; }

APP="$(value "$ENV_FILE" APP_DOMAIN)"; SSO="$(value "$ENV_FILE" SSO_DOMAIN)"
LIVE_APP="$(value "$LIVE_ENV" APP_DOMAIN)"; LIVE_SSO="$(value "$LIVE_ENV" SSO_DOMAIN)"
[ "$APP" != "$LIVE_APP" ] && [ "$SSO" != "$LIVE_SSO" ] || { echo "ops070-drill-proof: the drill uses the live names" >&2; exit 2; }
STEP=edge
edge="$(cid "$PROJECT" edge)"; [ -n "$edge" ] || fail_json edge "the drill has no edge running"
docker exec "$edge" cat /data/caddy/pki/authorities/local/root.crt > "$WORK/ca.crt"

drill_curl() { curl -sS --max-time 30 --cacert "$WORK/ca.crt" --connect-to "$APP:443:127.0.0.1:$PORT" --connect-to "$SSO:443:127.0.0.1:$PORT" "$@"; }
live_curl() { curl -sS --max-time 30 --resolve "$LIVE_APP:443:127.0.0.1" --resolve "$LIVE_SSO:443:127.0.0.1" "$@"; }

# signin <drill|live> <user> <password-env-file> -> writes $WORK/<side>-<user>.header (Cookie header, 0600) or returns 1
signin() {
  local side="$1" user="$2" pwfile="$3" app jar page action post_to header
  if [ "$side" = drill ]; then app="$APP"; else app="$LIVE_APP"; fi
  jar="$WORK/$side-$user.jar"; page="$WORK/$side-$user.page"; header="$WORK/$side-$user.header"; rm -f "$jar"
  "${side}_curl" -c "$jar" -b "$jar" -L -o "$page" "https://$app/ui/hr-core/" || return 1
  action="$(grep -o '<form[^>]*action="[^"]*login-actions/authenticate[^"]*"' "$page" | sed -e 's/.*action="//' -e 's/"$//' -e 's/&amp;/\&/g' | head -1)"
  [ -n "$action" ] || return 1
  value "$pwfile" DEMO_USERS_PASSWORD | "${side}_curl" -c "$jar" -b "$jar" -o "$page" --data-urlencode "username=$user" --data-urlencode "password@-" "$action" || return 1
  if grep -q "signin-oidc" "$page"; then
    post_to="$(grep -io '<form[^>]*action="[^"]*"' "$page" | head -1 | sed -E -e 's/.*[aA][cC][tT][iI][oO][nN]="//' -e 's/"$//' -e 's/&amp;/\&/g')"
    local args=()
    while read -r name val; do args+=(--data-urlencode "$name=$val"); done < <(grep -io '<input type="hidden" name="[^"]*" value="[^"]*"' "$page" | sed -E -e 's/.*[nN][aA][mM][eE]="([^"]*)" [vV][aA][lL][uU][eE]="([^"]*)"/\1 \2/' -e 's/&amp;/\&/g')
    "${side}_curl" -c "$jar" -b "$jar" -L -o "$page" "${args[@]}" "$post_to" || return 1
  fi
  awk -F'	' -v h="$app" '($1 == h || $1 == "#HttpOnly_" h) && NF >= 7 { printf "%s=%s; ", $6, $7 }' "$jar" | sed 's/^/Cookie: /' > "$header"
  [ "$("${side}_curl" -H "@$header" -o /dev/null -w '%{http_code}' "https://$app/")" = "200" ]
}

# ---------------------------------------------------------------------------------------------------------------- sign-in
STEP=sign-in
deadline=$(( $(date +%s) + SIGNIN_SECONDS )); signin_epoch=0; attempts=0
while [ "$(date +%s)" -lt "$deadline" ]; do
  attempts=$((attempts + 1))
  if signin drill "$DEMO_USER" "$ENV_FILE"; then signin_epoch="$(date +%s)"; break; fi
  sleep 5
done
[ "$signin_epoch" -gt 0 ] || fail_json sign-in "no sign-in of $DEMO_USER through the drill edge within $SIGNIN_SECONDS s"
STEP=live-sign-in
signin live "$DEMO_USER" "$LIVE_ENV" || fail_json live-sign-in "the same user could not sign in on the live system (signInFirstSuccessEpoch $signin_epoch)"

# ---------------------------------------------------------------------------------------------------------- national numbers
STEP=national
dpg="$(cid "$PROJECT" postgresql)"
ids="$(psql_ro "$dpg" hr_core_db "SELECT \"Id\" FROM \"Employees\" WHERE \"NationalId\" LIKE 'CfDJ8%' ORDER BY \"Id\" LIMIT 3")"
national_checked=0; national_equal=0; national_detail=""
all_in() { local n; while read -r n; do grep -qF "$n" "$2" || return 1; done <<< "$1"; }
for id in $ids; do
  national_checked=$((national_checked + 1))
  if ! drill_curl -H "@$WORK/drill-$DEMO_USER.header" -o "$WORK/d.html" "https://$APP/ui/hr-core/Employees/Details/$id" \
     || ! live_curl -H "@$WORK/live-$DEMO_USER.header" -o "$WORK/l.html" "https://$LIVE_APP/ui/hr-core/Employees/Details/$id"; then
    national_detail="$national_detail $id(not-fetched)"; continue
  fi
  live_numbers="$(grep_or_none -oE '\b[0-9]{11}\b' "$WORK/l.html" | sort -u)"
  if [ -n "$live_numbers" ] && all_in "$live_numbers" "$WORK/d.html"; then
    national_equal=$((national_equal + 1))
  else
    national_detail="$national_detail $id"
  fi
done

# ---------------------------------------------------------------------------------------------------------------- documents
STEP=documents
dfs="$(cid "$PROJECT" file-storage-web)"
docs_checked=0; docs_equal=0; docs_detail=""
while IFS='|' read -r fid sha bucket key; do
  [ -n "$fid" ] || continue
  docs_checked=$((docs_checked + 1))
  got="$(docker exec "$dfs" sha256sum "/var/hrm/files/$bucket/$key" 2>/dev/null | cut -d' ' -f1)" || got="missing"
  if [ "$got" = "$sha" ]; then docs_equal=$((docs_equal + 1)); else docs_detail="$docs_detail $fid"; fi
done < <(psql_ro "$dpg" file_storage_db "SELECT \"Id\" || '|' || \"Sha256\" || '|' || \"Bucket\" || '|' || \"ObjectKey\" FROM \"Files\" WHERE \"ScanStatus\" = 'Clean' AND NOT \"IsDeleted\" AND \"Sha256\" IS NOT NULL ORDER BY \"UploadedAt\" DESC LIMIT 5")
# One document through the API, by the person who may have it: File.Storage serves a private document only to its uploader
# holding the file-storage role (anyone else gets 404). The newest clean document uploaded by such a person of the realm (read
# from the drill's own Keycloak database) is downloaded through the drill's edge and its bytes' SHA-256 compared with the stored
# one. A demo whose documents were all uploaded by people without that role (the API serves them to no one) says so by name:
# the storage hashes above stand, and the API path is proved by CI's drill.
api_file="" api_status="" api_sha="" api_expected="" api_user="" api_applicable=true api_reason=""
while IFS='|' read -r uid uname; do
  [ -n "$uid" ] || continue
  row="$(psql_ro "$dpg" file_storage_db "SELECT \"Id\" || '|' || \"Sha256\" FROM \"Files\" WHERE \"ScanStatus\" = 'Clean' AND NOT \"IsDeleted\" AND \"Sha256\" IS NOT NULL AND \"UploadedBy\" = '$uid' ORDER BY \"UploadedAt\" DESC LIMIT 1")"
  if [ -n "$row" ]; then api_user="$uname"; IFS='|' read -r api_file api_expected <<< "$row"; break; fi
done < <(psql_ro "$dpg" keycloak_db "SELECT u.id || '|' || u.username FROM user_entity u JOIN user_role_mapping m ON m.user_id = u.id JOIN keycloak_role r ON r.id = m.role_id JOIN realm re ON re.id = u.realm_id WHERE r.name = 'file-storage' AND re.name = 'hrmanagement' AND u.username NOT LIKE 'service-account-%' ORDER BY 2")
if [ -z "$api_file" ]; then
  api_applicable=false
  api_reason="no clean document was uploaded by a person holding the file-storage role: the API serves none of this system's documents to anyone"
elif [ "$api_user" != "$DEMO_USER" ] && ! signin drill "$api_user" "$ENV_FILE"; then
  api_status="sign-in-failed"
else
  api_status="$(drill_curl -H "@$WORK/drill-$api_user.header" -o "$WORK/presign.json" -w '%{http_code}' "https://$APP/api/files/$api_file/presigned-url?expiryMinutes=1")" || api_status="not-fetched"
  if [ "$api_status" = "200" ]; then
    url="$(sed -nE 's/.*"url":"([^"]+)".*/\1/p' "$WORK/presign.json")"
    if api_status="$(drill_curl -H "@$WORK/drill-$api_user.header" -o "$WORK/doc.bin" -w '%{http_code}' "https://$APP/${url#/}")"; then
      api_sha="$(sha256sum "$WORK/doc.bin" | cut -d' ' -f1)"
    else
      api_status="not-fetched"
    fi
  fi
fi

# ------------------------------------------------------------------------------------------------------------- catalog
# The drill's restored catalog against the live one (roles, memberships, owners, ACLs, row security, FORCE, policies,
# functions, default privileges), both read as hrm_backup: equal line for line, unless the live system changed since.
STEP=catalog
lpg="$(cid "$LIVE_PROJECT" postgresql)"
bash "$(dirname "$0")/ops070-catalog-fingerprint.sh" --container "$dpg" --out "$WORK/catalog-drill.txt"
bash "$(dirname "$0")/ops070-catalog-fingerprint.sh" --container "$lpg" --out "$WORK/catalog-live.txt"
catalog_lines="$(wc -l < "$WORK/catalog-drill.txt")"
diff "$WORK/catalog-live.txt" "$WORK/catalog-drill.txt" > "$WORK/catalog.diff" || [ "$?" -eq 1 ]   # 1 = they differ, counted below
catalog_diff="$(grep_or_none -cE '^[<>]' "$WORK/catalog.diff")"
catalog_first="$(grep_or_none -m3 -E '^[<>]' "$WORK/catalog.diff" | cut -c1-160 | paste -sd ';')"

STEP=isolation
subnets() { for n in $(docker network ls -q --filter "label=com.docker.compose.project=$1"); do docker network inspect -f '{{range .IPAM.Config}}{{.Subnet}} {{end}}' "$n"; done | tr ' ' '\n' | grep_or_none -v '^$'; }
in_any() { # <ip> <subnets...>: python-free CIDR test for /8../32
  local ip="$1"; shift; local s net bits a b
  for s in "$@"; do
    net="${s%/*}"; bits="${s#*/}"
    a=$(( $(echo "$ip" | awk -F. '{print ($1*16777216)+($2*65536)+($3*256)+$4}') >> (32 - bits) ))
    b=$(( $(echo "$net" | awk -F. '{print ($1*16777216)+($2*65536)+($3*256)+$4}') >> (32 - bits) ))
    [ "$a" = "$b" ] && return 0
  done
  return 1
}
mapfile -t drill_nets < <(subnets "$PROJECT"); mapfile -t live_nets < <(subnets "$LIVE_PROJECT")
peers() { docker exec "$1" rabbitmqctl -q list_connections peer_host | grep_or_none -E '^[0-9.]+$'; }
drill_foreign=0; live_from_drill=0
for p in $(peers "$(cid "$PROJECT" rabbitmq)"); do in_any "$p" "${drill_nets[@]}" || drill_foreign=$((drill_foreign + 1)); done
for p in $(peers "$(cid "$LIVE_PROJECT" rabbitmq)"); do in_any "$p" "${drill_nets[@]}" && live_from_drill=$((live_from_drill + 1)); done
sent_lines="$(docker logs "$(cid "$PROJECT" hr-core-web)" 2>&1 | grep_or_none -cE 'Candidate notifications: sent [1-9]')"
by_status_sql='SELECT COALESCE(string_agg(s || '"'"':'"'"' || n, '"'"','"'"' ORDER BY s), '"'"''"'"') FROM (SELECT "Status"::text AS s, count(*) AS n FROM "CandidateNotifications" GROUP BY 1) t'
notif_start="$(psql_ro "$dpg" hr_core_db "$by_status_sql")"
sleep 90
notif_later="$(psql_ro "$dpg" hr_core_db "$by_status_sql")"

STEP=result
ok=true
[ "$national_checked" -gt 0 ] && [ "$national_equal" = "$national_checked" ] || ok=false
[ "$docs_checked" -gt 0 ] && [ "$docs_equal" = "$docs_checked" ] || ok=false
[ "$api_applicable" = false ] || { [ "$api_status" = "200" ] && [ -n "$api_sha" ] && [ "$api_sha" = "$api_expected" ]; } || ok=false
[ "$catalog_lines" -gt 0 ] && [ "$catalog_diff" = 0 ] || ok=false
[ "$drill_foreign" = 0 ] && [ "$live_from_drill" = 0 ] && [ "$sent_lines" = 0 ] && [ "$notif_start" = "$notif_later" ] || ok=false
printf '{"ok":%s,"signInFirstSuccessEpoch":%s,"signInAttempts":%s,"national":{"checked":%s,"equalToLive":%s,"mismatch":"%s"},' \
  "$ok" "$signin_epoch" "$attempts" "$national_checked" "$national_equal" "$(json_escape "$national_detail")"
printf '"documents":{"checked":%s,"storedHashEqual":%s,"mismatch":"%s","api":{"applicable":%s,"reason":"%s","file":"%s","user":"%s","status":"%s","sha256Equal":%s}},' \
  "$docs_checked" "$docs_equal" "$(json_escape "$docs_detail")" "$api_applicable" "$(json_escape "$api_reason")" "$api_file" "$(json_escape "$api_user")" "$api_status" "$([ -n "$api_sha" ] && [ "$api_sha" = "$api_expected" ] && echo true || echo false)"
printf '"catalog":{"lines":%s,"differentFromLive":%s,"first":"%s"},' "$catalog_lines" "$catalog_diff" "$(json_escape "$catalog_first")"
printf '"isolation":{"drillSubnets":"%s","liveSubnets":"%s","drillBrokerForeignPeers":%s,"liveBrokerPeersFromDrill":%s,"sentNotificationLines":%s,"notificationsAtStart":"%s","notificationsLater":"%s"}}\n' \
  "$(json_escape "${drill_nets[*]}")" "$(json_escape "${live_nets[*]}")" "$drill_foreign" "$live_from_drill" "$sent_lines" "$(json_escape "$notif_start")" "$(json_escape "$notif_later")"
printed=1
