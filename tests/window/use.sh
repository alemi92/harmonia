#!/usr/bin/env bash
# Opens the window on a virtual screen and uses it with a real mouse and keyboard (tests/Harmonia.WindowTest).
# Use: use.sh <the built Harmonia.WindowTest program> <folder for pictures and logs> [the built Harmonia.Start program, for a real Rapid SCADA server to connect to]
set -euo pipefail
app=$(realpath "$1"); mkdir -p "$2"; out=$(realpath "$2"); export DISPLAY=:98
Xvfb :98 -screen 0 1600x1000x24 -nolisten tcp >"$out/xvfb-use.log" 2>&1 & xvfb=$!
start=; trap 'kill $xvfb $start 2>/dev/null || true' EXIT
for _ in $(seq 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
openbox >"$out/openbox-use.log" 2>&1 & sleep 1
if [ -n "${3:-}" ]; then
  # A pretend plant on a real server, twenty times faster than real time. Its folder holds passwords, so only its logs are kept.
  export HARMONIA_STARTER=$(realpath "$3") HARMONIA_SITE=$(mktemp -d)/site; "$(realpath "$3")" water-power --site "$HARMONIA_SITE" --no-window --speed 20 >"$out/site.log" 2>&1 & start=$!
  for _ in $(seq 120); do grep -qs '"health":"\(Good\|Trouble\)"' "$HARMONIA_SITE/status.json" && break; sleep 0.5; done
fi
code=0; timeout --kill-after=10 1300 "$app" "$out" 2>&1 | tee "$out/use.log" || code=${PIPESTATUS[0]}
if [ -n "$start" ]; then mkdir -p "$out/site"; cp "$HARMONIA_SITE"/watch.log "$HARMONIA_SITE"/Scada*/Log/*.log "$out/site/" || true; fi
[ "$code" = 0 ] || { [ "$code" != 124 ] || echo "::error::It was still running after twenty minutes."; echo "::error::Using the window failed (code $code). See use.log."; import -window root "$out/last.png" || true; exit 1; }
