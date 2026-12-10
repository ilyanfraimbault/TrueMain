#!/usr/bin/env bash
#
# Tests for verify-edge-running.sh, in the same plain shell as
# verify-rollout.test.sh. Every case runs with TIMEOUT_SECONDS=0 so a failing
# state is reported on the first pass.
#
# Run: .github/scripts/verify-edge-running.test.sh
set -uo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
verify="${script_dir}/verify-edge-running.sh"

failures=0

projects() {
  printf '[{"name":"truemain","containers":[{"image":"x:1","state":"exited","health":""}]},'
  printf '{"name":"truemain-edge","containers":[{"image":"caddy:2-alpine","state":"%s","health":"%s"}]}]' \
    "${1:-running}" "${2:-}"
}

run_verify() {
  PROJECT_NAME="${PROJECT_NAME:-truemain-edge}" TIMEOUT_SECONDS=0 POLL_SECONDS=1 \
    PROJECTS_JSON="$1" "${verify}" 2>&1
}

expect_pass() {
  local out
  if out="$(run_verify "$2")"; then
    echo "ok   $1"
  else
    echo "FAIL $1: expected success, got:"
    printf '%s\n' "${out}" | sed 's/^/       /'
    failures=$((failures + 1))
  fi
}

expect_fail() {
  local out
  if out="$(run_verify "$2")"; then
    echo "FAIL $1: expected a non-zero exit"
    failures=$((failures + 1))
  elif grep -qF "$3" <<< "${out}"; then
    echo "ok   $1"
  else
    echo "FAIL $1: no error mentioning '$3', got:"
    printf '%s\n' "${out}" | sed 's/^/       /'
    failures=$((failures + 1))
  fi
}

# Caddy has no healthcheck: an empty health is not a problem.
expect_pass "a running Caddy passes" "$(projects running)"
expect_pass "another project's exited container is ignored" "$(projects running)"
expect_fail "a Caddy that could not start fails" "$(projects created)" "caddy:2-alpine: created"
expect_fail "an unhealthy container fails" "$(projects running unhealthy)" "unhealthy"
PROJECT_NAME=truemain-absent expect_fail "a missing project fails" "$(projects)" "does not exist"
expect_fail "an empty project fails" '[{"name":"truemain-edge","containers":[]}]' "no container at all"

# API outage cases (#2762), through a curl stub on the PATH: each call gets the
# next status from $CURL_STATUSES, the last one repeating ("down" = no answer),
# and a 200 serves $STUB_DIR/docker.
scratch="$(mktemp -d)"
trap 'rm -rf "${scratch}"' EXIT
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
if [ "$status" = "200" ]; then
  cat "$STUB_DIR/docker"
else
  printf '{"error":"[VPS:9999] Request failed"}'
fi
printf '\n%s' "$status"
STUB
chmod +x "${scratch}/bin/curl"

run_stubbed() {
  local stub="${scratch}/stub.$1"
  mkdir -p "${stub}"
  printf '%s' "$4" > "${stub}/docker"
  : > "${scratch}/summary"
  PATH="${scratch}/bin:${PATH}" STUB_DIR="${stub}" CURL_STATUSES="$2" \
    PROJECT_NAME=truemain-edge TIMEOUT_SECONDS="$3" POLL_SECONDS=1 HOSTINGER_API_KEY=x VM_ID=1 \
    GITHUB_STEP_SUMMARY="${scratch}/summary" "${verify}" 2>&1
}

if out="$(run_stubbed transient "down 500 200" 4 "$(projects running)")"; then
  echo "ok   failed reads inside the window are polled through"
else
  echo "FAIL failed reads inside the window must be polled through, got:"
  printf '%s\n' "${out}" | sed 's/^/       /'
  failures=$((failures + 1))
fi

out="$(run_stubbed outage "500" 0 "$(projects running)")"
status=$?
if [ "${status}" -ne 0 ] && grep -qF "API outage, not an edge that failed to start" <<< "${out}" \
    && ! grep -qF "is not running after" <<< "${out}" \
    && grep -qF "state of truemain-edge is unknown" "${scratch}/summary"; then
  echo "ok   an API down for the whole window fails as an outage"
else
  echo "FAIL an API down for the whole window, exit ${status}, got:"
  printf '%s\n' "${out}" | sed 's/^/       /'
  failures=$((failures + 1))
fi

out="$(run_stubbed recovered "500 200" 1 "$(projects created)")"
status=$?
if [ "${status}" -ne 0 ] && grep -qF "caddy:2-alpine: created" <<< "${out}" \
    && ! grep -qF "API outage" <<< "${out}"; then
  echo "ok   an API back before the deadline is judged on what it reports"
else
  echo "FAIL an API back before the deadline, exit ${status}, got:"
  printf '%s\n' "${out}" | sed 's/^/       /'
  failures=$((failures + 1))
fi

if [ "${failures}" -gt 0 ]; then
  echo "${failures} failure(s)"
  exit 1
fi
echo "all verify-edge-running cases pass"
