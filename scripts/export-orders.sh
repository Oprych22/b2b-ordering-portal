#!/usr/bin/env bash
# Writes a client's new orders as CSV for their accounting system and marks them exported.
# Usage: scripts/export-orders.sh <slug> > orders.csv
# Suitable for cron, e.g. dropping a file onto the client's SFTP share each hour.
source "$(dirname "$0")/lib.sh"

SLUG="${1:?slug}"
[[ -f "$CLIENTS/$SLUG/.env" ]] || { echo "No client '$SLUG'." >&2; exit 1; }
client_compose "$SLUG" exec -T app dotnet LoveB2B.Web.dll export-orders
