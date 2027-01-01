#!/usr/bin/env bash
# Linux CPU. Synthetic inputs only; discard transient speech text and configuration paths.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
d=$(mktemp -d)
trap 'rm -rf "$d"' EXIT
run_host() {
  if ! python3 -B Tools/Gemini/r42/host.py "$1" "$2" "$3" "$4" >"$d/test" 2>"$d/native"; then
    grep -E 'AssertionError|Exception in thread|^Error:|^.*ERROR in ' "$d/native" | cut -c1-160 >&2 || true
    return 1
  fi
  grep -E '^(Linux_JVM|PASS|SIM )' "$d/test"
}
run_host "$1" "$2" "$3" suite
grep '^fixture ' "$d/test" >"$d/rows"
test "$(wc -l <"$d/rows")" = 180
for row in synthetic:1,60 wake-1:61,90 wake-2:91,120 wake-3:121,150 polite:151,180; do
    sed -n "${row#*:}p" "$d/rows" >"$d/${row%:*}.log"
done
AURA_SYNTHETIC_LOGS="$d" bash Tools/Gemini/tests/panel.sh
if [[ "${4:-}" == --fallback ]]; then
    run_host "$1" "$2" "$3" legacy
    run_host "$1" "$2" "$3" smoke
fi
