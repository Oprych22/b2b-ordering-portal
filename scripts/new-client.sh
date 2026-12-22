#!/usr/bin/env bash
# Provisions a new client deployment: its own app and database, plus a proxy route.
# Usage: scripts/new-client.sh <slug> "<Client name>" [--demo] [--version <tag>] [--staff <email>]
# Creates a back-office login (default admin@<slug>.test) and prints its password once.
source "$(dirname "$0")/lib.sh"

SLUG="${1:-}"; NAME="${2:-}"; shift 2 || true
SEED_DEMO=false; VERSION=""; STAFF_EMAIL=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --demo) SEED_DEMO=true ;;
    --version) VERSION="$2"; shift ;;
    --staff) STAFF_EMAIL="$2"; shift ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
  shift
done

if [[ ! "$SLUG" =~ ^[a-z0-9][a-z0-9-]{1,30}$ || -z "$NAME" ]]; then
  echo "Usage: $0 <slug> \"<Client name>\" [--demo] [--version <tag>]" >&2
  echo "Slug: lowercase letters, digits and hyphens, 2 to 31 characters." >&2
  exit 2
fi
[[ -e "$CLIENTS/$SLUG" ]] && { echo "Client '$SLUG' already exists." >&2; exit 1; }

VERSION="${VERSION:-$(latest_version)}"
[[ -z "$VERSION" ]] && { echo "No loveb2b image found. Run scripts/build.sh first." >&2; exit 1; }

mkdir -p "$CLIENTS/$SLUG"
umask 077
cat > "$CLIENTS/$SLUG/.env" <<ENV
CLIENT_SLUG=$SLUG
CLIENT_NAME=$NAME
LOVEB2B_VERSION=$VERSION
POSTGRES_PASSWORD=$(openssl rand -hex 24)
SEED_DEMO=$SEED_DEMO
MIN_ORDER_VALUE=$([[ "$SEED_DEMO" == true ]] && echo 25 || echo 0)
BRAND_COLOUR=
ENV
umask 022

if [[ "$BASE_DOMAIN" == "localhost" ]]; then SITE="http://$SLUG.localhost"; else SITE="$SLUG.$BASE_DOMAIN"; fi
printf '%s {\n\treverse_proxy %s-app:8080\n}\n' "$SITE" "$SLUG" > "$EDGE/sites/$SLUG.caddy"

echo "Provisioning $SLUG ($NAME) on loveb2b:$VERSION"
edge_up
client_compose "$SLUG" up -d --quiet-pull
wait_healthy "$SLUG"
edge_reload
echo "$VERSION" > "$CLIENTS/$SLUG/VERSION"

echo "Ready: $(client_url "$SLUG")"
if [[ "$SEED_DEMO" == true && -z "$STAFF_EMAIL" ]]; then
  echo "Demo logins (password demo-password): admin@demo.test (back office), buyer@acme.test, buyer@brick.test"
else
  STAFF_EMAIL="${STAFF_EMAIL:-admin@$SLUG.test}"
  STAFF_PASSWORD="$(openssl rand -base64 18 | tr -d '/+=' | cut -c1-16)"
  echo "$STAFF_PASSWORD" | client_compose "$SLUG" exec -T app dotnet LoveB2B.Web.dll add-staff "$STAFF_EMAIL" >/dev/null
  echo "Back office: $(client_url "$SLUG")/Admin  $STAFF_EMAIL / $STAFF_PASSWORD  (shown once; reset with scripts/add-staff.sh)"
fi
