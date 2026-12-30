"""Types the README's one command, as a person would on a new computer, and checks everything it promises (Linux).

    python3 tests/window/one.py <folder for pictures and logs>
It needs xvfb, openbox, xdotool and imagemagick, and it leaves the folder site/ behind, as the command does.
"""
import json, os, signal, subprocess, sys, time
from pathlib import Path

root = Path(__file__).resolve().parents[2]; out = Path(sys.argv[1]).resolve(); out.mkdir(parents=True, exist_ok=True); site = root / "site" / "water-power"
if site.exists(): sys.exit(f"{site} is there already, and this check is about a first start.")
os.environ["DISPLAY"] = ":96"; helpers = [subprocess.Popen(["Xvfb", ":96", "-screen", "0", "1600x1000x24", "-nolisten", "tcp"], stderr=subprocess.DEVNULL)]; time.sleep(2); helpers.append(subprocess.Popen(["openbox"], stderr=subprocess.DEVNULL)); time.sleep(1)
log = open(out / "one.log", "w+")

def end(code):
    for h in helpers: h.kill()
    sys.exit(code)
def fail(why):
    print("::error::" + why); subprocess.run(["import", "-window", "root", str(out / "one-failed.png")]); print((out / "one.log").read_text()[-6000:])
    try: os.killpg(run.pid, signal.SIGKILL)
    except ProcessLookupError: pass
    end(1)
def until(so, seconds):
    t = time.time()
    while time.time() - t < seconds:
        if so(): return round(time.time() - t)
        time.sleep(0.5)
    return None
def health():
    try: s = json.loads((site / "status.json").read_text()); return s["health"], s["at"]
    except (OSError, ValueError): return "", ""
def ours(part=""): return [p for p in subprocess.run(["ps", "-eo", "pid=,args="], capture_output=True, text=True).stdout.splitlines() if (str(site) in p or "Harmonia.Start" in p) and part in p and "one.py" not in p]
def window(name): return subprocess.run(["xdotool", "search", "--onlyvisible", "--name", name], capture_output=True, text=True).stdout.split()

# The command itself, in a terminal of its own, so that Ctrl+C reaches it as it would there.
run = subprocess.Popen(["dotnet", "run", "--project", "src/Harmonia.Start"], cwd=root, stdout=log, stderr=log, start_new_session=True, preexec_fn=lambda: signal.signal(signal.SIGINT, signal.SIG_DFL))
t = until(lambda: health()[0] in ("Good", "Trouble") or run.poll() is not None, 420)
if t is None or run.poll() is not None: fail("The one command didn't bring up the plant.")
print(f"ok     the README's one command builds it all and brings up the plant ({t} s)")
if until(lambda: window("^Harmonia canvas$"), 40) is None: fail("No window opened.")
time.sleep(5); subprocess.run(["import", "-window", "root", str(out / "one-command.png")]); print("ok     the window opens by itself")
if not (site / "passwords.txt").exists() or (site / "passwords.txt").stat().st_mode & 0o077: fail("The passwords aren't there, or others can read them.")
print("ok     the names and passwords are there, for their owner alone")
for _ in range(4):
    if not ours("/window/Harmonia"): break
    w = window("^(Harmonia canvas|Connect to Rapid SCADA)$")
    if w: subprocess.run(["xdotool", "windowactivate", "--sync", w[-1], "key", "--clearmodifiers", "alt+F4"], timeout=20)
    until(lambda: not ours("/window/Harmonia"), 6)
if ours("/window/Harmonia"): fail("The window didn't close.")
before = health()[1]
if until(lambda: health()[1] > before and health()[0] in ("Good", "Trouble"), 20) is None: fail("The plant didn't go on without the window.")
time.sleep(8)
if health()[0] not in ("Good", "Trouble") or len(ours("ScadaServer")) != 1: fail("The plant didn't go on without the window.")
print("ok     with the window closed, the plant goes on"); os.killpg(run.pid, signal.SIGINT)
if until(lambda: run.poll() is not None and not ours(), 60) is None: fail("Ctrl+C didn't stop everything: " + "; ".join(ours()))
print("ok     Ctrl+C stops everything"); end(0)
