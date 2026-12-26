#!/usr/bin/env bash
# Fails when a source file is over its line limit: neither ESLint nor the backend analyzers have a
# file-length rule. A file over its limit is split, never recorded as an exception.
#
# Run: .github/scripts/check-file-size.sh

set -euo pipefail

# Overridable so the test suite can run the same logic against a scratch tree.
cd "${FILE_SIZE_ROOT:-$(dirname "$0")/../..}"

# Limits are deliberately generous — they mark "this file has stopped being one thing", not a style
# preference. A .vue file carries a template and a script block, hence the higher bar.
LIMIT_CS=500
LIMIT_VUE=400
LIMIT_TS=300
LIMIT_RS=500

# Not covered, on purpose:
#   backend/**/Migrations, backend/**/CompiledModels  generated
#   backend/tests, web/tests, admin/tests             a long test file is far cheaper to read
#   web/server/dev/                                   dev-only mount and fixtures, never built
#   web/shared/contract/api.ts                        generated from the API's OpenAPI document
#   **/generated/*                                    generated
#   desktop/**/target, desktop/**/node_modules        build output and dependencies
#   desktop/**/tests, Rust #[cfg(test)] mod blocks    tests; Rust keeps its unit tests inline (count_lines)
list_sources() {
  # Only search roots that exist: the test suite runs the same logic against scratch trees that
  # carry a subset of them.
  existing() { for d in "$@"; do [ -d "$d" ] && printf '%s\n' "$d"; done; return 0; }

  existing backend | while read -r root; do
    find "$root" -name '*.cs' \
      -not -path '*/obj/*' -not -path '*/bin/*' \
      -not -path '*/Migrations/*' -not -path '*/CompiledModels/*' \
      -not -path "$root/tests/*" -print | sed "s/$/\t$LIMIT_CS/"
  done

  existing web/app web/layers/common/app web/shared admin/app admin/shared desktop/app/app | while read -r root; do
    find "$root" -name '*.vue' -print | sed "s/$/\t$LIMIT_VUE/"
  done

  existing web/app web/layers/common/app web/layers/nitro/server web/shared web/server admin/app admin/shared admin/server desktop/app/app | while read -r root; do
    find "$root" -name '*.ts' -not -path '*/generated/*' -print
  done | { grep -v -e '^web/server/dev/' -e '^web/shared/contract/api\.ts$' || true; } | sed "s/$/\t$LIMIT_TS/"

  existing desktop | while read -r root; do
    find "$root" \( -name target -o -name node_modules \) -prune -o \
      -name '*.rs' -not -path '*/tests/*' -not -path '*/generated/*' -print | sed "s/$/\t$LIMIT_RS/"
  done
}

# A file's line count. A Rust file's leaves out its inline unit tests — a column-0 `#[cfg(test)]` on a
# `mod … {` block, down to the block's column-0 closing brace, the layout rustfmt always gives — so the
# limit weighs the code the file ships, as it does everywhere else where tests live in their own files.
count_lines() {
  case "$1" in
    *.rs)
      awk '
        pending && /^mod [A-Za-z0-9_]+ \{$/ { pending = 0; skipping = 1; next }
        pending { n++; pending = 0 }
        skipping { if ($0 == "}") skipping = 0; next }
        $0 == "#[cfg(test)]" { pending = 1; next }
        { n++ }
        END { print n + pending }
      ' "$1"
      ;;
    *) wc -l < "$1" | tr -d ' ' ;;
  esac
}

# "path — lines (limit N)" for every file over its limit, sorted by path.
offenders() {
  list_sources | while IFS='	' read -r file limit; do
    lines=$(count_lines "$file")
    if [ "$lines" -gt "$limit" ]; then
      printf '  %s — %s lines (limit %s)\n' "$file" "$lines" "$limit"
    fi
  done | sort
}

over=$(offenders)

if [ -n "$over" ]; then
  echo "Files over the size limit:"
  printf '%s\n' "$over"
  echo
  echo "Split each file along its seams until it is under its limit."
  exit 1
fi

echo "File sizes OK — no file over its limit."
