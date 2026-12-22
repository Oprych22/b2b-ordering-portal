#!/usr/bin/env bash
# Moves one client to a given image version (also used to roll back).
# Usage: scripts/upgrade-client.sh <slug> <version>
source "$(dirname "$0")/lib.sh"

SLUG="${1:?slug}"; VERSION="${2:?version}"
[[ -f "$CLIENTS/$SLUG/.env" ]] || { echo "No client '$SLUG'." >&2; exit 1; }
set_env "$CLIENTS/$SLUG/.env" LOVEB2B_VERSION "$VERSION"
client_compose "$SLUG" up -d --quiet-pull
wait_healthy "$SLUG"
echo "$VERSION" > "$CLIENTS/$SLUG/VERSION"
echo "$SLUG is on $VERSION"
