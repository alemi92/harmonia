#!/usr/bin/env bash
# Opens the built program on a virtual screen, takes a picture, closes it the way a person does,
# and fails if it dies, never shows its window, writes an error, or doesn't close cleanly.
# Use: open.sh <program> <folder for pictures and logs>
set -euo pipefail
app=$(realpath "$1"); mkdir -p "$2"; out=$(realpath "$2"); export DISPLAY=:97
Xvfb :97 -screen 0 1600x1000x24 -nolisten tcp >"$out/xvfb.log" 2>&1 & xvfb=$!
trap 'kill $xvfb 2>/dev/null || true' EXIT
for _ in $(seq 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
openbox >"$out/openbox.log" 2>&1 & sleep 1
fail() { echo "::error::$1"; import -window root "$out/failed.png" || true; echo "--- the program said:"; cat "$out/program.log"; exit 1; }

"$app" >"$out/program.log" 2>&1 & pid=$!
window=
for _ in $(seq 100); do
  kill -0 $pid 2>/dev/null || { code=0; wait $pid || code=$?; fail "The program stopped by itself with code $code before its window opened."; }
  window=$(xdotool search --onlyvisible --name '^Harmonia canvas$' 2>/dev/null | head -1 || true); [ -n "$window" ] && break; sleep 0.3
done
[ -n "$window" ] || fail "No window after 30 seconds."
sleep 5; kill -0 $pid 2>/dev/null || fail "The window opened and then the program stopped."
import -window root "$out/00-opened.png"
xdotool windowactivate --sync "$window" key --clearmodifiers alt+F4
for _ in $(seq 50); do kill -0 $pid 2>/dev/null || break; sleep 0.2; done
if kill -0 $pid 2>/dev/null; then fail "The program was still running 10 seconds after its window was closed."; fi
code=0; wait $pid || code=$?
[ "$code" = 0 ] || fail "The program ended with code $code."
[ ! -s "$out/program.log" ] || fail "The program wrote something to its error output."
echo "Opened, stayed open, and closed cleanly."
