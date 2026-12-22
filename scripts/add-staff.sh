#!/usr/bin/env bash
# Creates a back-office user for a client, or resets their password. Prompts for the password.
# Usage: scripts/add-staff.sh <slug> <email>
source "$(dirname "$0")/lib.sh"

SLUG="${1:?slug}"; EMAIL="${2:?email}"
[[ -f "$CLIENTS/$SLUG/.env" ]] || { echo "No client '$SLUG'." >&2; exit 1; }
read -r -s -p "Password for $EMAIL (10+ characters): " PASSWORD; echo
echo "$PASSWORD" | client_compose "$SLUG" exec -T app dotnet LoveB2B.Web.dll add-staff "$EMAIL"
