#!/usr/bin/env bash
# Imports a CSV file into one client's deployment. Dry run unless --apply is given.
# Usage: scripts/import.sh <slug> <products|price-lists|customers|client-prices> <file.csv> [--apply]
# Order for a new client: products, price-lists, customers, client-prices.
source "$(dirname "$0")/lib.sh"

SLUG="${1:-}"; KIND="${2:-}"; FILE="${3:-}"
if [[ -z "$SLUG" || -z "$KIND" || ! -f "$FILE" ]]; then
  echo "Usage: $0 <slug> <products|price-lists|customers|client-prices> <file.csv> [--apply]" >&2
  exit 2
fi
[[ -f "$CLIENTS/$SLUG/.env" ]] || { echo "No client '$SLUG'." >&2; exit 1; }

client_compose "$SLUG" exec -T app dotnet LoveB2B.Web.dll import "$KIND" - ${4:+"$4"} < "$FILE"
