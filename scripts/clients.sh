#!/usr/bin/env bash
# Lists client deployments with their recorded version and live health.
source "$(dirname "$0")/lib.sh"

printf '%-20s %-24s %-10s %s\n' CLIENT VERSION HEALTH URL
for dir in "$CLIENTS"/*/; do
  [[ -f "$dir/.env" ]] || continue
  slug="$(basename "$dir")"
  health="$(docker inspect --format '{{.State.Health.Status}}' "loveb2b-$slug-app-1" 2>/dev/null || echo down)"
  printf '%-20s %-24s %-10s %s\n' "$slug" "$(cat "$dir/VERSION" 2>/dev/null || echo -)" "$health" "$(client_url "$slug")"
done
