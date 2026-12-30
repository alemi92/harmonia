#!/usr/bin/env bash
# Opens the window on a virtual screen and uses it with a real mouse and keyboard (tests/Harmonia.WindowTest).
# Use: use.sh <the built Harmonia.WindowTest program> <folder for pictures and logs>
set -euo pipefail
app=$(realpath "$1"); mkdir -p "$2"; out=$(realpath "$2"); export DISPLAY=:98
Xvfb :98 -screen 0 1600x1000x24 -nolisten tcp >"$out/xvfb-use.log" 2>&1 & xvfb=$!
trap 'kill $xvfb 2>/dev/null || true' EXIT
for _ in $(seq 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
openbox >"$out/openbox-use.log" 2>&1 & sleep 1
code=0; timeout --kill-after=10 600 "$app" "$out" 2>&1 | tee "$out/use.log" || code=${PIPESTATUS[0]}
[ "$code" = 0 ] || { [ "$code" != 124 ] || echo "::error::It was still running after ten minutes."; echo "::error::Using the window failed (code $code). See use.log."; import -window root "$out/last.png" || true; exit 1; }
