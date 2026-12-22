#!/usr/bin/env bash
# Builds the one LoveB2B image every client runs, tagged with the git version.
# Usage: scripts/build.sh [version]
source "$(dirname "$0")/lib.sh"

VERSION="${1:-$(git -C "$ROOT" describe --always --dirty --tags)}"
# Uncommitted builds get a unique tag, so upgrade-all never mistakes a rebuild for the running version.
[[ "$VERSION" == *-dirty ]] && VERSION="$VERSION-$(date +%Y%m%d%H%M%S)"
docker build --quiet -t "loveb2b:$VERSION" --build-arg "APP_VERSION=$VERSION" "$ROOT" >/dev/null
echo "$VERSION"
