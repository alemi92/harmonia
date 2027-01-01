#!/usr/bin/env bash
# Measures how much of one processor core the program takes while the plant view is open and the plant runs.
# There is no graphics card here, so the processor paints everything. That is the hardest case.
# Use: cost.sh <program> <a name for this measurement> [processor core to keep it on]
# With MINUTES=8 it also watches for that long whether the program swells.
set -euo pipefail
app=$(realpath "$1"); export DISPLAY=:95; keep=(); [ -z "${3:-}" ] || keep=(taskset -c "$3")
Xvfb :95 -screen 0 1600x1000x24 -nolisten tcp >/dev/null 2>&1 & xvfb=$!; pid=; trap 'kill $pid $xvfb 2>/dev/null || true; wait 2>/dev/null || true' EXIT
for _ in $(seq 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
openbox >/dev/null 2>&1 & sleep 1
plant=$(realpath "$(dirname "$0")/../../shared/water-power.json")
"${keep[@]}" "$app" "$plant" >/dev/null 2>&1 & pid=$!; sleep 20
used() { awk '{print $14 + $15}' "/proc/$pid/stat"; }
a=$(used); x=$(awk '{print $14 + $15}' "/proc/$xvfb/stat"); sleep 30; b=$(used); y=$(awk '{print $14 + $15}' "/proc/$xvfb/stat")
echo "::notice::Cost, $2: $(( (b - a) * 100 / $(getconf CLK_TCK) / 30 )) % of a core for the program, $(( (y - x) * 100 / $(getconf CLK_TCK) / 30 )) % for the screen it paints on, $(awk '/VmRSS/ {print int($2 / 1024)}' "/proc/$pid/status") MB of memory."
if [ -n "${MINUTES:-}" ]; then
  size() { awk '/VmRSS/ {print int($2 / 1024)}' "/proc/$pid/status"; }; sizes=$(size); for _ in $(seq $((MINUTES * 2))); do sleep 30; sizes="$sizes $(size)"; done
  echo "::notice::Memory, $2, every half minute, in MB: $sizes. In the end it takes $(( ($(used) - b) * 100 / $(getconf CLK_TCK) / (MINUTES * 60) )) % of a core on average."
fi
