#!/bin/sh
# Umami MCP server (read-only tools). The API key comes from UMAMI_API_TOKEN in cloud
# sessions and from ~/.config/truemain/umami-api-key elsewhere. The package is pinned
# because it receives the key.
set -eu
token="${UMAMI_API_TOKEN:-}"
file="$HOME/.config/truemain/umami-api-key"
if [ -z "$token" ] && [ -r "$file" ]; then
  token=$(cat "$file")
fi
if [ -z "$token" ]; then
  echo "mcp-umami: no key (set UMAMI_API_TOKEN or create $file)" >&2
  exit 1
fi
UMAMI_URL=https://analytics.truemain.lol UMAMI_API_TOKEN="$token" exec npx -y @umami/mcp@0.2.0
