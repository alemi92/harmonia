#!/usr/bin/env bash
# Opens the window on a virtual screen, plays three scenes with a real mouse, and films them (FilmIt in tests/Harmonia.WindowTest).
# Use: film.sh <the built Harmonia.WindowTest program> <folder for the films>
set -euo pipefail
app=$(realpath "$1"); mkdir -p "$2"; out=$(realpath "$2"); export DISPLAY=:96; work=$(mktemp -d)
Xvfb :96 -screen 0 1600x1000x24 -nolisten tcp >"$work/xvfb.log" 2>&1 & xvfb=$!; trap 'kill $xvfb 2>/dev/null || true' EXIT
for _ in $(seq 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
openbox >"$work/openbox.log" 2>&1 & sleep 1
code=0; timeout --kill-after=10 240 "$app" "$work" film 2>&1 | tee "$work/film.log" || code=${PIPESTATUS[0]}
cp "$work"/*.mp4 "$out/" || true
[ "$code" = 0 ] || { echo "::error::Filming the window failed (code $code)."; import -window root "$out/film-failed.png" || true; exit 1; }
