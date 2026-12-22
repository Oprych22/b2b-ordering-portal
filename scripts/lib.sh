# Shared helpers for the deploy scripts. Sourced, not run.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CLIENTS="$ROOT/deploy/clients"
EDGE="$ROOT/deploy/edge"

# Base domain for client subdomains; "localhost" means local plain-HTTP mode.
BASE_DOMAIN="localhost"
[[ -f "$EDGE/.env" ]] && source "$EDGE/.env"

client_compose() {
  local slug="$1"; shift
  docker compose -f "$ROOT/deploy/client/compose.yaml" --env-file "$CLIENTS/$slug/.env" "$@"
}

edge_up() {
  docker compose -f "$EDGE/compose.yaml" up -d --quiet-pull >/dev/null
}

edge_reload() {
  docker compose -f "$EDGE/compose.yaml" exec -T caddy caddy reload --config /etc/caddy/Caddyfile >/dev/null
}

latest_version() {
  docker image ls loveb2b --format '{{.CreatedAt}}\t{{.Tag}}' | sort -r | head -1 | cut -f2
}

# Waits until a client's app container reports healthy; returns non-zero after ~90s.
wait_healthy() {
  local container="loveb2b-$1-app-1" status=""
  for _ in $(seq 1 45); do
    status="$(docker inspect --format '{{.State.Health.Status}}' "$container" 2>/dev/null || true)"
    [[ "$status" == "healthy" ]] && return 0
    sleep 2
  done
  echo "  $container is '$status', last log lines:" >&2
  docker logs --tail 20 "$container" >&2 || true
  return 1
}

client_url() {
  if [[ "$BASE_DOMAIN" == "localhost" ]]; then
    echo "http://$1.localhost:${EDGE_PORT:-8180}"
  else
    echo "https://$1.$BASE_DOMAIN"
  fi
}

set_env() {
  local file="$1" key="$2" value="$3"
  if grep -q "^$key=" "$file"; then sed -i "s|^$key=.*|$key=$value|" "$file"; else echo "$key=$value" >> "$file"; fi
}
