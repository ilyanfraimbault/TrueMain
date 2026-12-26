#!/bin/sh
# TrueMain's own read-only MCP endpoint, one server per environment: mcp-truemain.sh <preprod|prod>.
# The address and the key come from TRUEMAIN_<ENV>_MCP_URL and TRUEMAIN_<ENV>_MCP_KEY in cloud
# sessions, and from ~/.config/truemain/mcp-<env>.env (the same two lines) elsewhere.
set -eu
case "${1:-}" in
  preprod) prefix=TRUEMAIN_PREPROD ;;
  prod) prefix=TRUEMAIN_PROD ;;
  *) echo "usage: mcp-truemain.sh <preprod|prod>" >&2; exit 2 ;;
esac
file="$HOME/.config/truemain/mcp-$1.env"
eval "url=\${${prefix}_MCP_URL:-} key=\${${prefix}_MCP_KEY:-}"
if [ -z "$url" ] || [ -z "$key" ]; then
  if [ ! -r "$file" ]; then
    echo "mcp-truemain: no address or key (set ${prefix}_MCP_URL and ${prefix}_MCP_KEY, or create $file)" >&2
    exit 1
  fi
  . "$file"
  eval "url=\${${prefix}_MCP_URL:-} key=\${${prefix}_MCP_KEY:-}"
fi
# Cloud sessions reach the network through a proxy, which Node's fetch ignores by default.
NODE_USE_ENV_PROXY=1 MCP_URL="$url" MCP_KEY="$key" exec node "$(dirname "$0")/mcp-http-bridge.mjs"
