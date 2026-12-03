#!/usr/bin/env bash
# PLAN-45 (P-13): adds one demo user of docker/keycloak/realm-manifest.json to a realm that already exists. Keycloak imports the realm only
# when it is new, and reconcile.sh never touches users, so a user added to the manifest reaches a live realm only this way. Idempotent:
# an existing user keeps its password and only gets the roles it lacks.
#
# Runs inside the Keycloak container, where KEYCLOAK_ADMIN, KEYCLOAK_ADMIN_PASSWORD and DEMO_USERS_PASSWORD already are:
#
#   ssh hrm-vps "docker exec -i hrm-keycloak bash -s -- [--employee-id <guid>] <username> <email> <lastName> <tenantId> <role> [role...]" < scripts/vps/add-demo-user.sh
#
# DEMO-PAY (2026-12-03): kcadm is a JVM, and the demo's Keycloak container (1 GiB, about 850 MiB in use) restarted under a few of them in a
# row. On the demo, run the script instead in a one-off container of Keycloak's image that shares its network (localhost:8080 is Keycloak)
# and has its own memory, the three secrets taken from Keycloak's environment by name (never printed, never on a command line):
#
#   ssh hrm-vps 'KEYCLOAK_ADMIN=$(docker exec hrm-keycloak printenv KEYCLOAK_ADMIN) KEYCLOAK_ADMIN_PASSWORD=$(docker exec hrm-keycloak printenv KEYCLOAK_ADMIN_PASSWORD) DEMO_USERS_PASSWORD=$(docker exec hrm-keycloak printenv DEMO_USERS_PASSWORD) docker run --rm -i --network container:hrm-keycloak -e KEYCLOAK_ADMIN -e KEYCLOAK_ADMIN_PASSWORD -e DEMO_USERS_PASSWORD --entrypoint bash $(docker inspect -f "{{.Config.Image}}" hrm-keycloak) -s -- <username> <email> <lastName> <tenantId> <role> [role...]' < scripts/vps/add-demo-user.sh
#
# PLAN-50 (P-13): --employee-id also writes the employee_id attribute, which the realm's mapper puts in the token; an approval
# delegation is matched by it (D-50-2). Without it the user carries tenant_id only, as before.
#
# PLAN-52 (P-16): --scope-org-unit-id writes the scope_org_unit_id attribute, which the realm's mapper puts in the token: with the
# branch-manager role the user is restricted to that unit and its descendants. Both options come before the username, in any order:
#
#   ... bash -s -- --employee-id <guid> --scope-org-unit-id <guid> <username> <email> <lastName> <tenantId> <role> [role...]
#
# The live realm's user profile declares no tenant_id, and an admin write of an attribute it does not know is silently dropped; users of the
# first import have it because the import bypasses the profile. So the profile allows unmanaged attributes for this write only, and goes back
# as it was: the stored attribute stays, and the token mapper reads it as it does for the imported users.
#
# As in reconcile.sh, a secret reaches kcadm only through its prompt on stdin or a private file (mode 600), never a command line, and is
# never printed.
set -euo pipefail
umask 077

GUID_RE='^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
EMPLOYEE_ID=""
SCOPE_ORG_UNIT_ID=""
while [ "$#" -gt 0 ]; do
    case "$1" in
        --employee-id)
            EMPLOYEE_ID="${2:?employee id required after --employee-id}"
            shift 2
            [[ "$EMPLOYEE_ID" =~ $GUID_RE ]] || { echo "--employee-id must be a GUID" >&2; exit 2; }
            ;;
        --scope-org-unit-id)
            SCOPE_ORG_UNIT_ID="${2:?org unit id required after --scope-org-unit-id}"
            shift 2
            [[ "$SCOPE_ORG_UNIT_ID" =~ $GUID_RE ]] || { echo "--scope-org-unit-id must be a GUID" >&2; exit 2; }
            ;;
        *) break ;;
    esac
done

USERNAME="${1:?username required}"
EMAIL="${2:?email required}"
LAST_NAME="${3:?last name required}"
TENANT="${4:?tenant id required}"
shift 4
[ "$#" -gt 0 ] || { echo "at least one role is required" >&2; exit 2; }

: "${KEYCLOAK_ADMIN:?KEYCLOAK_ADMIN required}"
: "${KEYCLOAK_ADMIN_PASSWORD:?KEYCLOAK_ADMIN_PASSWORD required}"
: "${DEMO_USERS_PASSWORD:?DEMO_USERS_PASSWORD required}"

KCADM=/opt/keycloak/bin/kcadm.sh
REALM="${HRM_REALM:-hrmanagement}"
TMP="$(mktemp -d)"
RESTORE_PROFILE=0
restore() {
    if [ "$RESTORE_PROFILE" = "1" ]; then kc update users/profile -r "$REALM" -f "$TMP/profile.json" > /dev/null; fi
    rm -rf "$TMP"
}
trap restore EXIT
export HOME="$TMP"

kc() { "$KCADM" "$@" --config "$TMP/kcadm.config" < /dev/null; }
json_escape() { local v="$1"; v="${v//\\/\\\\}"; v="${v//\"/\\\"}"; printf '%s' "$v"; }

{ printf '%s\n' "$KEYCLOAK_ADMIN_PASSWORD"; sleep 2; } | timeout 60 "$KCADM" config credentials --config "$TMP/kcadm.config" \
    --server http://localhost:8080 --realm master --user "$KEYCLOAK_ADMIN" > /dev/null 2>&1

kc get users/profile -r "$REALM" > "$TMP/profile.json"
if ! grep -q unmanagedAttributePolicy "$TMP/profile.json"; then
    sed '0,/{/s//{ "unmanagedAttributePolicy": "ADMIN_EDIT",/' "$TMP/profile.json" > "$TMP/open.json"
    kc update users/profile -r "$REALM" -f "$TMP/open.json" > /dev/null
    RESTORE_PROFILE=1
fi

if kc get users -r "$REALM" -q "username=$USERNAME" -q exact=true --fields username | grep -q "\"$USERNAME\""; then
    echo "exists: $USERNAME"
else
    body="$TMP/user.json"
    printf '{"username":"%s","email":"%s","firstName":"E2E","lastName":"%s","enabled":true,"emailVerified":true,"attributes":{"tenant_id":["%s"]},"credentials":[{"type":"password","temporary":false,"value":"%s"}]}' \
        "$USERNAME" "$EMAIL" "$LAST_NAME" "$TENANT" "$(json_escape "$DEMO_USERS_PASSWORD")" > "$body"
    kc create users -r "$REALM" -f "$body" > /dev/null 2>&1
    rm -f "$body"
    echo "created: $USERNAME"
fi

id="$(kc get users -r "$REALM" -q "username=$USERNAME" -q exact=true --fields id | grep -o '"id" : "[^"]*"' | cut -d'"' -f4)"
[ -n "$id" ] || { echo "no id for $USERNAME" >&2; exit 1; }
kc update "users/$id" -r "$REALM" -s "attributes.tenant_id=[\"$TENANT\"]" > /dev/null
if [ -n "$EMPLOYEE_ID" ]; then
    kc update "users/$id" -r "$REALM" -s "attributes.employee_id=[\"$EMPLOYEE_ID\"]" > /dev/null
    echo "employee_id: $USERNAME"
fi
if [ -n "$SCOPE_ORG_UNIT_ID" ]; then
    kc update "users/$id" -r "$REALM" -s "attributes.scope_org_unit_id=[\"$SCOPE_ORG_UNIT_ID\"]" > /dev/null
    echo "scope_org_unit_id: $USERNAME"
fi

for role in "$@"; do
    kc add-roles -r "$REALM" --uusername "$USERNAME" --rolename "$role" > /dev/null
done
echo "roles: $USERNAME: $*"
