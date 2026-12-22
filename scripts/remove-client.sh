#!/usr/bin/env bash
# Stops a client deployment. Keeps its database volume unless --delete-data is given.
# Usage: scripts/remove-client.sh <slug> [--delete-data]
source "$(dirname "$0")/lib.sh"

SLUG="${1:?slug}"
[[ -f "$CLIENTS/$SLUG/.env" ]] || { echo "No client '$SLUG'." >&2; exit 1; }
if [[ "${2:-}" == "--delete-data" ]]; then
  read -r -p "Permanently delete all data for '$SLUG'? Type the slug to confirm: " answer
  [[ "$answer" == "$SLUG" ]] || { echo "Cancelled."; exit 1; }
  client_compose "$SLUG" down -v
  rm -rf "${CLIENTS:?}/$SLUG"
else
  client_compose "$SLUG" down
fi
rm -f "$EDGE/sites/$SLUG.caddy"
edge_reload || true
echo "Removed $SLUG"
