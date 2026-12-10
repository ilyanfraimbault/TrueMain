#!/usr/bin/env bash
#
# Decide whether the edge Docker Manager project needs a redeploy.
#
# The edge (Caddy and the maintenance page) is its own project so that an app
# rollout, which recreates every container of its project, never takes it down.
# Redeploying the edge recreates Caddy too, so it only happens when it changes
# something: the project is missing, the compose file Docker Manager holds is
# not the repository's, or a container of it is not running. Rationale in
# docs/ci.md ("The edge is its own project").
#
# Environment:
#   HOSTINGER_API_KEY  token for the account owning the VM
#   VM_ID              virtual machine id
#   PROJECT_NAME       the edge project
#   COMPOSE_FILE       the compose file the project should hold
#   PROJECTS_JSON      override the project list response, for tests
#   CONTENT_JSON       override the project content response, for tests
#   RETRY_DELAYS       seconds to wait before each retry of a read the API did
#                      not answer with a 200 (default "10 20 30", i.e. 4 tries)
#
# Prints the reason, and writes deploy=true|false to $GITHUB_OUTPUT when set.
set -euo pipefail

: "${COMPOSE_FILE:?COMPOSE_FILE is required}"
: "${PROJECT_NAME:?PROJECT_NAME is required}"

API_ROOT="${API_ROOT:-https://developers.hostinger.com/api/vps/v1}"

RETRY_DELAYS="${RETRY_DELAYS-10 20 30}"
read -r -a retry_delays <<< "$RETRY_DELAYS"

# One GET of a path of the Docker Manager API. Prints the body on a 200; on
# anything else prints why to stderr and fails.
api_get_once() {
  local body status
  body="$(curl -sS --max-time 30 -w '\n%{http_code}' \
    -H "Authorization: Bearer ${HOSTINGER_API_KEY:?HOSTINGER_API_KEY is required}" \
    -H 'Accept: application/json' \
    "${API_ROOT}/virtual-machines/${VM_ID:?VM_ID is required}/docker$1")" || {
    echo "no answer from the Hostinger API for docker$1" >&2
    return 1
  }

  status="$(printf '%s' "$body" | tail -n1)"
  body="$(printf '%s' "$body" | sed '$d')"
  if [ "$status" != "200" ]; then
    echo "the Hostinger API answered ${status} for docker$1: ${body}" >&2
    return 1
  fi
  printf '%s' "$body"
}

# GET with retries on RETRY_DELAYS. When every try fails it is fatal: "the API
# did not answer" must never read as "the edge is missing", which would
# recreate Caddy for nothing, and it is reported as an outage, not as drift.
api_get() {
  local try started=$SECONDS
  for (( try = 0; ; try++ )); do
    if api_get_once "$1"; then
      return 0
    fi
    [ "$try" -lt "${#retry_delays[@]}" ] || break
    echo "Read $(( try + 1 )) of docker$1 failed, retrying in ${retry_delays[$try]}s" >&2
    sleep "${retry_delays[$try]}"
  done
  local message="the Hostinger API is unavailable: docker$1 failed $(( try + 1 )) reads over $(( SECONDS - started ))s, so the state of ${PROJECT_NAME} is unknown and nothing was deployed. This is an API outage, not edge drift: rerun the job once the API answers."
  echo "::error::${message}" >&2
  echo "Edge ${PROJECT_NAME}: ${message}" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
  return 1
}

decide() {
  echo "$2"
  if [ -n "${GITHUB_OUTPUT:-}" ]; then
    echo "deploy=$1" >> "$GITHUB_OUTPUT"
    echo "Edge ${PROJECT_NAME}: $2" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
  fi
  exit 0
}

if [ -n "${PROJECTS_JSON+set}" ]; then
  projects="$PROJECTS_JSON"
else
  projects="$(api_get "")"
fi

project="$(jq -c --arg name "$PROJECT_NAME" 'map(select(.name == $name)) | first // empty' <<< "$projects")"
if [ -z "$project" ]; then
  decide true "Docker Manager has no ${PROJECT_NAME} project yet: deploying it."
fi

stopped="$(jq -r '
  [.containers[]? | select(.state != "running" or ((.health // "") != "" and .health != "healthy"))
   | "\(.image) \(.state) \(.health // "")"] | join(", ")
' <<< "$project")"
if [ "$(jq '.containers // [] | length' <<< "$project")" = "0" ]; then
  decide true "${PROJECT_NAME} runs no container: redeploying it."
fi
if [ -n "$stopped" ]; then
  decide true "${PROJECT_NAME} is not fully running (${stopped}): redeploying it."
fi

if [ -n "${CONTENT_JSON+set}" ]; then
  content="$CONTENT_JSON"
else
  content="$(api_get "/${PROJECT_NAME}")"
fi

# Trailing newlines are the only difference a round trip through the API may
# add; anything else is a real change.
deployed="$(jq -r '.content // ""' <<< "$content")"
wanted="$(cat "$COMPOSE_FILE")"
if [ "$deployed" != "$wanted" ]; then
  changed="$(diff <(printf '%s\n' "$deployed") <(printf '%s\n' "$wanted") | grep -c '^[<>]' || true)"
  decide true "${PROJECT_NAME} holds a different ${COMPOSE_FILE} (${changed} lines differ): redeploying it."
fi

decide false "${PROJECT_NAME} already runs this ${COMPOSE_FILE}: leaving the edge untouched."
