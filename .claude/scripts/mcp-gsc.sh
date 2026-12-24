#!/bin/sh
# Search Console MCP server (read-only scope). The service-account key comes from
# GSC_SERVICE_ACCOUNT_JSON_B64 in cloud sessions, where no file survives between sessions,
# and from ~/.config/truemain/gsc-service-account.json elsewhere. The package is pinned
# because it receives the key.
set -eu
if [ -n "${GSC_SERVICE_ACCOUNT_JSON_B64:-}" ]; then
  key=$(mktemp)
  chmod 600 "$key"
  printf '%s' "$GSC_SERVICE_ACCOUNT_JSON_B64" | base64 -d > "$key"
else
  key="$HOME/.config/truemain/gsc-service-account.json"
fi
if [ ! -r "$key" ]; then
  echo "mcp-gsc: no key (set GSC_SERVICE_ACCOUNT_JSON_B64 or create $key)" >&2
  exit 1
fi
GOOGLE_APPLICATION_CREDENTIALS="$key" exec npx -y mcp-server-gsc@0.4.0
