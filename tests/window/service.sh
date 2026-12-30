#!/usr/bin/env bash
# Runs a site as a service of the computer, as src/Harmonia.Start/harmonia.service does, then kills and freezes the program that watches over it all.
# It needs a Linux computer with systemd that you may change: it makes a user, a service and /opt/harmonia. Use: service.sh <the built Harmonia.Start folder> <folder for logs>
set -euo pipefail
here=$(cd "$(dirname "$0")/../.." && pwd); mkdir -p "$2"; out=$(realpath "$2"); site=/var/lib/harmonia/site
bad() { echo "::error::$1"; sudo journalctl -u harmonia --no-pager | tail -80; exit 1; }
sudo cp -r "$1" /opt/harmonia; id harmonia >/dev/null 2>&1 || sudo useradd --system harmonia; sudo install -d -o harmonia /var/lib/harmonia
# The same file, with a pretend plant in place of a controller, the .NET that is here, and less patience.
sed -e "s|--controller 192.168.1.20|--speed 20|" -e "s|/usr/bin/dotnet|$(realpath "$(command -v dotnet)")|" -e "s|^WatchdogSec=.*|WatchdogSec=40|" "$here/src/Harmonia.Start/harmonia.service" | sudo tee /etc/systemd/system/harmonia.service >/dev/null
sudo systemctl daemon-reload; sudo systemctl enable --now harmonia
trap 'sudo journalctl -u harmonia --no-pager >"$out/service.log" 2>&1 || true; sudo systemctl stop harmonia || true' EXIT
main() { systemctl show -p MainPID --value harmonia; }
# Waits until the site says that all is well, with news from after the given moment.
well() { local since=$1 i; for i in $(seq "$2"); do if sudo test -f $site/status.json && [ "$(sudo stat -c %Y $site/status.json)" -gt "$since" ] && sudo grep -qs '"health":"\(Good\|Trouble\)"' $site/status.json; then return 0; fi; sleep 1; done; return 1; }
t=$(date +%s); well "$t" 120 || bad "It never said that the plant runs."; echo "ok     it starts as a service"
p=$(main); t=$(date +%s); sudo kill -9 "$p"; sleep 2; well "$((t + 5))" 120 || bad "Killed, it didn't come back."; [ "$(main)" != "$p" ] || bad "It wasn't killed."; echo "ok     killed, it is back after $(($(date +%s) - t)) s"
p=$(main); t=$(date +%s); sudo kill -STOP "$p"; for i in $(seq 90); do [ "$(main)" != "$p" ] && [ "$(main)" != 0 ] && break; sleep 1; done; [ "$(main)" != "$p" ] || bad "Frozen, it was never started afresh."; well "$((t + 41))" 120 || bad "Frozen, it didn't come back."; echo "ok     frozen, it is started afresh and back after $(($(date +%s) - t)) s"
n=$(pgrep -u harmonia -fc 'Harmonia' || true); [ "$n" = 4 ] || { pgrep -u harmonia -fa Harmonia; bad "$n programs run, and it should be four: none twice, none missing."; }; echo "ok     none of its four programs runs twice"
sudo systemctl stop harmonia; sleep 1; [ "$(pgrep -u harmonia -fc 'Harmonia' || true)" = 0 ] || bad "Something still runs after the service was stopped."; echo "ok     asked to stop, it stops everything"
