#!/usr/bin/env bash
# Brings a notes realm that was imported before up to date with what the app needs of Keycloak (docs/administration/deployment.md): the
# service account of the client notes-web, with the roles the kill switch and locking users need, and the realm role of locked users.
# Changes nothing that is already so, so it can be run again at any time. Runs inside the Keycloak container (compose.yaml mounts it):
#
#   docker compose exec keycloak bash /opt/keycloak/update-realm.sh
#
# It logs in as the admin of the master realm from compose.yaml's environment, and asks for one if that admin doesn't work (anymore).
set -euo pipefail

kcadm=/opt/keycloak/bin/kcadm.sh
server=http://localhost:8080
realm=notes
client=notes-web
# (Kept out of the image's home, which may not be writable)
config=$(mktemp)
trap 'rm -f "$config"' EXIT

kc() { "$kcadm" "$@" --config "$config"; }

echo "Logging in to Keycloak..."
if [[ -n "${KC_BOOTSTRAP_ADMIN_USERNAME:-}" && -n "${KC_BOOTSTRAP_ADMIN_PASSWORD:-}" ]] \
    && kc config credentials --server "$server" --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" \
        --password "$KC_BOOTSTRAP_ADMIN_PASSWORD" >/dev/null 2>&1; then
    echo "  as $KC_BOOTSTRAP_ADMIN_USERNAME"
else
    read -rp "  Admin of the master realm: " user
    # (Asks for the password itself)
    kc config credentials --server "$server" --realm master --user "$user"
fi

client_uuid=$(kc get clients -r "$realm" -q clientId="$client" --fields id --format csv --noquotes)
if [[ -z "$client_uuid" ]]; then
    echo "The realm $realm has no client $client: is it the realm of the notes?" >&2
    exit 1
fi

echo "Turning on the service account of $client..."
kc update "clients/$client_uuid" -r "$realm" -s serviceAccountsEnabled=true

echo "Giving it what the kill switch and locking users need (manage-realm, manage-users, view-users)..."
kc add-roles -r "$realm" --uusername "service-account-$client" --cclientid realm-management \
    --rolename manage-realm --rolename manage-users --rolename view-users

echo "Making the realm role of locked users..."
if kc get roles/locked -r "$realm" >/dev/null 2>&1; then
    echo "  there already"
else
    kc create roles -r "$realm" -s name=locked \
        -s "description=Can read what they may read in the notes, but change nothing (locked by an admin)"
fi

echo "Done."
