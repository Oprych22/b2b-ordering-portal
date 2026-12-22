#!/usr/bin/env bash
# Moves every client deployment to one image version, one client at a time.
# Stops at the first client that fails its health check, so a bad release reaches one client only.
# Usage: scripts/upgrade-all.sh [version]   (defaults to the newest built image)
source "$(dirname "$0")/lib.sh"

VERSION="${1:-$(latest_version)}"
docker image inspect "loveb2b:$VERSION" >/dev/null 2>&1 || { echo "Image loveb2b:$VERSION not found." >&2; exit 1; }

edge_up
for dir in "$CLIENTS"/*/; do
  slug="$(basename "$dir")"
  [[ -f "$dir/.env" ]] || continue
  current="$(cat "$dir/VERSION" 2>/dev/null || echo none)"
  if [[ "$current" == "$VERSION" ]]; then
    echo "$slug: already on $VERSION"
    continue
  fi
  echo "$slug: $current -> $VERSION"
  set_env "$dir/.env" LOVEB2B_VERSION "$VERSION"
  client_compose "$slug" up -d --quiet-pull
  if ! wait_healthy "$slug"; then
    echo "$slug failed on $VERSION. Roll back with: scripts/upgrade-client.sh $slug $current" >&2
    exit 1
  fi
  echo "$VERSION" > "$dir/VERSION"
done
