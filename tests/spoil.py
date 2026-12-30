"""Checks the checks. It spoils one safety rule at a time in a copy of the code, and the checks must notice each one.

    python3 tests/spoil.py            every rule, several at a time
    python3 tests/spoil.py movement   only the rules for movement on the plant view
"""
import concurrent.futures, os, shutil, subprocess, sys, tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BOX, HOST, MEMORY, ENGINE = "src/Harmonia.Controller/PretendController.cs", "src/Harmonia.Canvas/RuleHost.cs", "src/Harmonia.Canvas/Memory.cs", "src/Harmonia.Canvas/Engine.cs"
VIEW, MOTION, STAGE = "src/Harmonia.Canvas/PlantView.cs", "src/Harmonia.Canvas/Motion.cs", "src/Harmonia.Canvas/Stage.cs"
RULES = [
    ("nothing, so every check must pass", BOX, "", ""),
    ("the controller takes an old heartbeat for a new one", BOX, "if (age < Registers.BeatTimeout)", "if (age < 99999)"),
    ("the controller never goes safe by itself", BOX, "sinceBeat > Registers.BeatTimeout) GoSafe()", "sinceBeat > 1e9) GoSafe()"),
    ("the controller takes orders while it is safe", BOX, "if (!Safe) Switch(a, on)", "Switch(a, on)"),
    ("holding a machine off isn't saved at once", HOST, "dirty = true; Remember(engine); Remember(engine); } }", "} }"),
    ("orders go into a dead line", HOST, "if (live && wired && up - ctlMovedAt < 3) SendOrders", "if (live) SendOrders"),
    ("the heartbeat goes on when an order to the safe side isn't taken", HOST, "if (up - unsafeAt > 6) return;", "if (up - unsafeAt > 1e9) return;"),
    ("the last values of a dead line count for ever", HOST, "wired = tick != null && up - ctlMovedAt < set.LinkPatience", "wired = true"),
    ("Start is brought back after a restart", MEMORY, 's.Held = B(o["held"]);', 's.Held = B(o["held"]); s.Running = B(o["running"]);'),
    ("a dead reading keeps its last value", ENGINE, "s.Say = NoSignal; s.Last = null; return [null]; }", "s.Say = NoSignal; return [s.Last]; }"),
    # Movement on the plant view is a claim about the plant.
    ("a machine turns when it was only asked to run", VIEW, "return Engine.WatchOf(it).Ran == 1;", "return Engine.WatchOf(it).Asked == true;"),
    ("everything goes on turning when the readings stop coming", MOTION, "running && now - clockAt < Stale", "running"),
    ("a pipe goes on flowing when its signal is lost", MOTION, 'if (q.Key == "lost") q.Fill = q.Tone = q.Pace = 0;', 'if (q.Key == "lost") { q.Phase += 1; }'),
    ("a pipe with nothing to prove it flows all the same", MOTION, "q.Fill = q.Tone = 1; q.Pace = 0; }", "q.Fill = q.Tone = 1; q.Pace = 1; }"),
    ("a changed state isn't painted again", STAGE, "was != k || view.LiveMoved(it, Motion)", "view.LiveMoved(it, Motion)"),
]

if sys.argv[1:] == ["movement"]: RULES = [r for r in RULES if r[1] in (VIEW, MOTION, STAGE)]; RULES.insert(0, ("nothing, so every check must pass", VIEW, "", ""))

def spoil(rule):
    name, file, good, bad = rule
    with tempfile.TemporaryDirectory(prefix="harmonia-spoil-") as t:
        here = Path(t) / "code"; shutil.copytree(ROOT, here, ignore=shutil.ignore_patterns("bin", "obj", ".git", "external", "site"))
        code = (here / file).read_text(encoding="utf-8")
        if good and code.count(good) != 1: return name, None, f"the line to spoil was found {code.count(good)} times"
        (here / file).write_text(code.replace(good, bad) if good else code, encoding="utf-8")
        build = subprocess.run(["dotnet", "build", "tests/Harmonia.Checks", "-c", "Release", "-v", "q", "--nologo"], cwd=here, capture_output=True, text=True)
        if build.returncode: return name, None, "it doesn't build: " + build.stdout[-400:]
        try: run = subprocess.run(["dotnet", "tests/Harmonia.Checks/bin/Release/net10.0/Harmonia.Checks.dll", "movement" if file in (VIEW, MOTION, STAGE) else "host"], cwd=here, capture_output=True, text=True, timeout=400)
        except subprocess.TimeoutExpired: return name, None, "the checks took too long"
        failed = [l for l in run.stdout.splitlines() if l.startswith("FAIL") and "paints the same as the page" not in l]  # that one notices any change at all
        return name, len(failed) if failed or run.returncode == 0 else None, run.stderr[-300:]

with concurrent.futures.ThreadPoolExecutor(max(1, (os.cpu_count() or 2) // 2)) as pool: results = list(pool.map(spoil, RULES))
whole, bad = results.pop(0), 0
if whole[1] != 0: print(f"The checks fail before anything is spoiled ({whole[1]} of them). {whole[2]}"); sys.exit(1)
for name, n, why in results:
    good = bool(n); bad += not good; print(("ok    noticed" if good else "FAIL  not noticed") + f": {name}" + (f" ({n} checks fail)" if n else f" {why}"))
print("The checks notice every spoiled rule." if not bad else f"{bad} spoiled rules went unnoticed."); sys.exit(1 if bad else 0)
