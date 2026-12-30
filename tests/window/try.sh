#!/usr/bin/env bash
set -uo pipefail
app=$(realpath "$1"); export DISPLAY=:95
Xvfb :95 -screen 0 1600x1000x24 -nolisten tcp >/dev/null 2>&1 & sleep 2; openbox >/dev/null 2>&1 & sleep 1
sudo sysctl -q kernel.perf_event_paranoid=-1 kernel.kptr_restrict=0
used() { awk '{print $14 + $15}' "/proc/$1/stat"; }
one() { # name, then settings
  local name=$1; shift; env "$@" "$app" >/dev/null 2>&1 & pid=$!; sleep 9; local a=$(used $pid) n=$(cat /tmp/pictures); sleep 8; local b=$(used $pid) m=$(cat /tmp/pictures)
  echo "$name: $(( (b - a) * 100 / $(getconf CLK_TCK) / 8 )) % of a core, $(( (m - n) / 8 )) pictures a second" | tee -a said.txt; [ "$name" = "as it is" ] && { sudo perf record -q -F 800 -g -p $pid -o perf.data -- sleep 6 >/dev/null 2>&1; }; kill $pid; wait $pid 2>/dev/null
}
: > said.txt
one "as it is" DOTNET_PerfMapEnabled=1; one "without retaining" TRY_retain=0; one "16 places" TRY_rects=16; one "32 places" TRY_rects=32; one "no merging" TRY_rects=0; one "shared memory" TRY_shm=1; one "no cached back" TRY_cache=0; one "one place" TRY_region=0; one "at 60" TRY_rate=60; one "at 12" TRY_rate=12
echo "::notice::$(paste -sd';' said.txt)"
sudo perf report -i perf.data --no-children --percent-limit 0.7 --stdio -g none --sort dso,symbol 2>/dev/null | grep -v '^#' | grep . | head -60 | sed 's/  */ /g' > top.txt; echo "::notice::TOP $(head -45 top.txt | cut -c1-110 | paste -sd'|')"
sudo perf report -i perf.data --no-children --stdio -g none --sort comm 2>/dev/null | grep -v '^#' | grep . | head -12 | sed 's/  */ /g' > comm.txt; echo "::notice::THREADS $(paste -sd'|' comm.txt)"
sudo perf report -i perf.data --no-children --stdio -g none --sort dso 2>/dev/null | grep -v '^#' | grep . | head -12 | sed 's/  */ /g' > dso.txt; echo "::notice::DSO $(paste -sd'|' dso.txt)"
sudo perf report -i perf.data --children --percent-limit 4 --stdio -g none --sort symbol 2>/dev/null | grep -v '^#' | grep . | head -80 | sed 's/  */ /g' > kids.txt; echo "::notice::INCLUSIVE $(cut -c1-130 kids.txt | paste -sd'|')"
