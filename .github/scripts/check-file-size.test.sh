#!/usr/bin/env bash
#
# Tests for check-file-size.sh. Plain shell, same reasoning as the other script tests here: the unit
# under test walks a directory tree, so the only fixture it needs is a scratch tree — FILE_SIZE_ROOT
# exists to point it at one.
#
# Run: .github/scripts/check-file-size.test.sh
set -uo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
check="${script_dir}/check-file-size.sh"

failures=0
scratch="$(mktemp -d)"
trap 'rm -rf "${scratch}"' EXIT

# A file of exactly $2 lines at $1, inside the scratch tree.
make_file() {
  mkdir -p "${scratch}/$(dirname "$1")"
  awk -v n="$2" 'BEGIN { for (i = 1; i <= n; i++) print "line" i }' > "${scratch}/$1"
}

run_check() {
  FILE_SIZE_ROOT="${scratch}" "${check}" 2>&1
}

expect() {
  local label="$1" expected_status="$2" expected_text="$3" output status
  output="$(run_check)"
  status=$?
  if [ "${status}" -ne "${expected_status}" ]; then
    echo "FAIL ${label}: expected exit ${expected_status}, got ${status}"
    echo "${output}" | sed 's/^/     /'
    failures=$((failures + 1))
    return
  fi
  if ! grep -qF "${expected_text}" <<< "${output}"; then
    echo "FAIL ${label}: output does not mention '${expected_text}'"
    echo "${output}" | sed 's/^/     /'
    failures=$((failures + 1))
    return
  fi
  echo "ok   ${label}"
}

# A tree whose files all sit under their limit: 500 for .cs, 400 for .vue, 300 for .ts.
make_file "backend/Api/Small.cs" 100
make_file "web/app/pages/small.vue" 100
make_file "web/app/utils/small.ts" 100
expect "a tree under the limits passes" 0 "File sizes OK"

# The limits themselves: at the limit is fine, one line over is not.
make_file "backend/Api/Edge.cs" 500
expect "a file exactly at its limit is not an offender" 0 "File sizes OK"

make_file "backend/Api/Edge.cs" 501
expect "a file one line over its limit fails" 1 "backend/Api/Edge.cs — 501 lines (limit 500)"

# Every offender is listed, not only the first.
make_file "web/app/utils/also.ts" 301
expect "two offenders: the first is listed" 1 "backend/Api/Edge.cs — 501 lines (limit 500)"
expect "two offenders: the second is listed" 1 "web/app/utils/also.ts — 301 lines (limit 300)"
rm "${scratch}/backend/Api/Edge.cs" "${scratch}/web/app/utils/also.ts"

# Per-extension limits: 350 is over the .ts limit but under the .vue one.
make_file "web/app/utils/big.ts" 350
expect "the .ts limit is 300" 1 "web/app/utils/big.ts"

rm "${scratch}/web/app/utils/big.ts"
make_file "web/app/pages/big.vue" 350
expect "the .vue limit is 400, so 350 lines pass" 0 "File sizes OK"

# Exclusions.
make_file "backend/tests/TrueMain.IntegrationTests/Huge.cs" 2000
expect "backend tests are not covered" 0 "File sizes OK"

make_file "backend/Data/Migrations/20250101_Huge.cs" 2000
expect "migrations are not covered" 0 "File sizes OK"

make_file "backend/Data/CompiledModels/Huge.cs" 2000
expect "the compiled model is not covered" 0 "File sizes OK"

make_file "backend/Api/obj/Debug/Huge.cs" 2000
expect "build output is not covered" 0 "File sizes OK"

make_file "web/server/dev/api-mock.ts" 2000
expect "the dev API mock is not covered" 0 "File sizes OK"

make_file "web/layers/nitro/server/utils/big.ts" 350
expect "the Nitro layer's server code is held to the .ts limit" 1 "web/layers/nitro/server/utils/big.ts"
rm "${scratch}/web/layers/nitro/server/utils/big.ts"

# Rust under desktop/: 500 lines, unit tests left out.
make_file "desktop/src-tauri/src/big.rs" 501
expect "the .rs limit is 500" 1 "desktop/src-tauri/src/big.rs"

# 400 lines of code, then an inline test module of 300: only the code counts.
make_file "desktop/src-tauri/src/big.rs" 400
printf '#[cfg(test)]\nmod tests {\n' >> "${scratch}/desktop/src-tauri/src/big.rs"
awk 'BEGIN { for (i = 1; i <= 300; i++) print "    line" i }' >> "${scratch}/desktop/src-tauri/src/big.rs"
printf '}\n' >> "${scratch}/desktop/src-tauri/src/big.rs"
expect "a Rust file's inline test module is not counted" 0 "File sizes OK"

# A #[cfg(test)] on anything but a module block leaves the code after it counted.
make_file "desktop/src-tauri/src/big.rs" 400
printf '#[cfg(test)]\nfn helper() {}\n' >> "${scratch}/desktop/src-tauri/src/big.rs"
awk 'BEGIN { for (i = 1; i <= 100; i++) print "line" i }' >> "${scratch}/desktop/src-tauri/src/big.rs"
expect "a test-only item outside a module block is counted" 1 "desktop/src-tauri/src/big.rs — 502 lines"
rm "${scratch}/desktop/src-tauri/src/big.rs"

make_file "desktop/crates/lcu/tests/scenarios.rs" 2000
expect "Rust integration tests are not covered" 0 "File sizes OK"

make_file "desktop/target/debug/build/out/bindings.rs" 2000
expect "Rust build output is not covered" 0 "File sizes OK"

if [ "${failures}" -ne 0 ]; then
  echo "${failures} failure(s)"
  exit 1
fi
echo "All check-file-size tests passed."
