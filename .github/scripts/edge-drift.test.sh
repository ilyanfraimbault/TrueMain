#!/usr/bin/env bash
#
# Tests for edge-drift.sh. Plain shell, like verify-rollout.test.sh: the unit
# under test is a few jq filters over two API responses, PROJECTS_JSON and
# CONTENT_JSON already exist to feed them. The retry on a failed read is the one
# thing they cannot reach, so its cases go through a curl stub instead, with
# RETRY_DELAYS of zeros so the backoff costs nothing.
#
# Run: .github/scripts/edge-drift.test.sh
set -uo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
drift="${script_dir}/edge-drift.sh"

failures=0
scratch="$(mktemp -d)"
trap 'rm -rf "${scratch}"' EXIT

# A curl stub on the PATH stands in for the Hostinger API. It answers each call
# with the next status from $CURL_STATUSES, repeating the last one once the list
# runs out ("down" = no answer at all), and on a 200 with the file of $STUB_DIR
# named after the last segment of the URL.
mkdir -p "${scratch}/bin"
cat > "${scratch}/bin/curl" <<'STUB'
#!/usr/bin/env bash
n="$(cat "$STUB_DIR/calls" 2>/dev/null || echo 0)"
n=$((n + 1))
echo "$n" > "$STUB_DIR/calls"
read -r -a statuses <<< "$CURL_STATUSES"
i=$(( n <= ${#statuses[@]} ? n - 1 : ${#statuses[@]} - 1 ))
status="${statuses[i]}"
[ "$status" != "down" ] || exit 7
url="${*: -1}"
if [ "$status" = "200" ]; then
  cat "$STUB_DIR/${url##*/}"
else
  printf '{"error":"[VPS:9999] Request failed"}'
fi
printf '\n%s' "$status"
STUB
chmod +x "${scratch}/bin/curl"

compose="${scratch}/compose.edge.yaml"
cat > "${compose}" <<'YAML'
services:
  caddy:
    image: caddy:2-alpine
YAML

container() {
  printf '{"image":"%s","state":"%s","health":"%s"}' "$1" "$2" "$3"
}

projects() {
  local state="${1:-running}"
  cat <<JSON
[
  {"name":"truemain","containers":[$(container "ghcr.io/owner/truemain-web:2.0.0" exited "")]},
  {"name":"truemain-edge","containers":[$(container "caddy:2-alpine" "${state}" "")]}
]
JSON
}

content_of() {
  jq -n --arg content "$1" '{content: $content, environment: null}'
}

# Runs the script with $1 as the project list and $2 as the content response,
# and checks the decision it wrote to GITHUB_OUTPUT, and that its reason names $4.
expect() {
  local label="$1" projects_json="$2" content_json="$3" want="$4" reason="$5" out decision
  : > "${scratch}/output"
  if ! out="$(COMPOSE_FILE="${compose}" PROJECT_NAME=truemain-edge \
      PROJECTS_JSON="${projects_json}" CONTENT_JSON="${content_json}" \
      GITHUB_OUTPUT="${scratch}/output" GITHUB_STEP_SUMMARY=/dev/null "${drift}" 2>&1)"; then
    echo "FAIL ${label}: exited non-zero:"
    printf '%s\n' "${out}" | sed 's/^/       /'
    failures=$((failures + 1))
    return
  fi
  decision="$(sed -n 's/^deploy=//p' "${scratch}/output")"
  if [ "${decision}" != "${want}" ]; then
    echo "FAIL ${label}: expected deploy=${want}, got deploy=${decision}: ${out}"
    failures=$((failures + 1))
  elif ! grep -qF "${reason}" <<< "${out}"; then
    echo "FAIL ${label}: no reason mentioning '${reason}', got: ${out}"
    failures=$((failures + 1))
  else
    echo "ok   ${label}"
  fi
}

same="$(content_of "$(cat "${compose}")")"

expect "an edge running this compose file is left alone" \
  "$(projects)" "${same}" false "leaving the edge untouched"

# Docker Manager may hand the file back without its final newline; that is not
# a change worth recreating Caddy for.
expect "a trailing newline is not a change" \
  "$(projects)" "$(content_of "$(cat "${compose}")"$'\n\n')" false "leaving the edge untouched"

expect "a changed compose file is redeployed" \
  "$(projects)" "$(content_of "services: {}")" true "holds a different"

expect "a missing project is deployed" \
  '[{"name":"truemain","containers":[]}]' "${same}" true "has no truemain-edge project"

expect "a project with no container is redeployed" \
  '[{"name":"truemain-edge","containers":[]}]' "${same}" true "runs no container"

# The cutover case: the edge project exists but Caddy could not start (the old
# in-stack Caddy still held the ports). Same compose file, yet it needs a deploy.
expect "a stopped edge is redeployed even when its file matches" \
  "$(projects exited)" "${same}" true "is not fully running"

# The app project's own exited container must not leak into the edge decision.
expect "another project's state is ignored" \
  "$(projects)" "${same}" false "leaving the edge untouched"

# Runs the script against the curl stub, answering with the statuses in $2 and
# serving $3 as the project list and $4 as the project content.
run_stubbed() {
  local stub="${scratch}/stub.$1"
  mkdir -p "${stub}"
  printf '%s' "$3" > "${stub}/docker"
  printf '%s' "$4" > "${stub}/truemain-edge"
  : > "${scratch}/output"
  : > "${scratch}/summary"
  PATH="${scratch}/bin:${PATH}" STUB_DIR="${stub}" CURL_STATUSES="$2" RETRY_DELAYS="0 0 0" \
    COMPOSE_FILE="${compose}" PROJECT_NAME=truemain-edge HOSTINGER_API_KEY=x VM_ID=1 \
    GITHUB_OUTPUT="${scratch}/output" GITHUB_STEP_SUMMARY="${scratch}/summary" "${drift}" 2>&1
}

# The incident (#2762): one 500 on the first read failed the edge job at once.
if out="$(run_stubbed transient "500 200" "$(projects)" "${same}")" \
    && grep -qx 'deploy=false' "${scratch}/output"; then
  echo "ok   a transient 500 is retried, then the edge is judged on the real answer"
else
  echo "FAIL a transient 500 must be retried: ${out}"
  failures=$((failures + 1))
fi

if out="$(run_stubbed content "200 down 200" "$(projects)" "${same}")" \
    && grep -qx 'deploy=false' "${scratch}/output"; then
  echo "ok   a failed content read is retried too"
else
  echo "FAIL a failed content read must be retried: ${out}"
  failures=$((failures + 1))
fi

# An API that stays down must fail the step, never read as "missing", and say
# it is an outage rather than drift.
if out="$(run_stubbed outage "500" "$(projects)" "${same}")"; then
  echo "FAIL an API that stays down fails: exited zero: ${out}"
  failures=$((failures + 1))
elif [ -s "${scratch}/output" ]; then
  echo "FAIL an API that stays down must decide nothing, wrote: $(cat "${scratch}/output")"
  failures=$((failures + 1))
elif [ "$(cat "${scratch}/stub.outage/calls")" != "4" ]; then
  echo "FAIL an API that stays down is read 4 times, got $(cat "${scratch}/stub.outage/calls")"
  failures=$((failures + 1))
elif ! grep -qF "API is unavailable" <<< "${out}" || ! grep -qF "unknown" "${scratch}/summary"; then
  echo "FAIL an API that stays down must be reported as an outage, got: ${out}"
  failures=$((failures + 1))
else
  echo "ok   an API that stays down fails as an outage after 4 reads"
fi

if [ "${failures}" -gt 0 ]; then
  echo "${failures} failure(s)"
  exit 1
fi
echo "all edge-drift cases pass"
