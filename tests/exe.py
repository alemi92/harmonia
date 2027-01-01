#!/usr/bin/env python3
"""Opens the one-file program and spoils it in every way we can think of: it must put itself right, or say in words what is wrong.
The program is the real one, compiled to machine code. What it carries is the .NET of this computer and a stand-in for the window, so this runs without a screen.
Use: exe.py <the compiled Harmonia> <the built Harmonia.Pack>"""
import os, pathlib, random, shutil, signal, subprocess, sys, tempfile, time
native, pack = (str(pathlib.Path(a).resolve()) for a in sys.argv[1:3]); work = pathlib.Path(tempfile.mkdtemp()); home = work / "home"; failed = 0
def ok(what, good, why=""):
    global failed
    print(("ok     " if good else "WRONG  ") + what + ("" if good else f"  {why}"), flush=True); failed += not good
    if not good and os.environ.get("CI"): print("::error::" + f"{what}: {why}".replace("%", "%25").replace("\n", "%0A"), flush=True)
inside = work / "inside"; runtime = subprocess.run(["dotnet", "--list-runtimes"], capture_output=True, text=True).stdout.split("Microsoft.NETCore.App ")[-1].split("\n")[0]; version, where = runtime.split(" ", 1)
shutil.copytree(pathlib.Path(where.strip("[]")) / version, inside / "dotnet" / "shared"); (inside / "programs/window").mkdir(parents=True); window = inside / "programs/window/Harmonia"
window.write_text('#!/bin/sh\n[ -s "$(dirname "$0")/rules.txt" ] && grep -q "^good" "$(dirname "$0")/rules.txt" || exit 3\nprintf "%s\\n" "$@" >> "$OPENED"; echo opened >> "$OPENED"; sleep 5\n'); window.chmod(0o755); (inside / "programs/window/rules.txt").write_text("good rules\n"); (inside / "programs/again").mkdir(); shutil.copy(inside / "programs/window/rules.txt", inside / "programs/again/the same.txt")
exe = work / "Harmonia"; out = subprocess.run([pack, native, str(inside), str(exe), "3"], capture_output=True, text=True); ok("it packs, and comes out as it went in", out.returncode == 0, out.stdout + out.stderr); exe.chmod(0o755); print("       " + out.stdout.strip().split("\n")[-1])
def start(program=exe, *args, home=home): return subprocess.Popen([str(program), *args], env={**os.environ, "XDG_DATA_HOME": str(home), "OPENED": str(work / "opened")}, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, cwd=work)
def run(program=exe, *args, home=home):
    (work / "opened").unlink(missing_ok=True); t = time.time(); p = start(program, *args, home=home); p.wait(100); took = time.time() - t; o, e = p.communicate(timeout=100); return p.returncode, e.strip(), (work / "opened").read_text() if (work / "opened").exists() else "", took
def folder(home=home): return next(d for d in (home / "Harmonia/program").iterdir() if d.is_dir())
def same(home=home):
    f = folder(home); mine = sorted(str(p.relative_to(inside)) for p in inside.rglob("*") if p.is_file()); theirs = sorted(str(p.relative_to(f)) for p in f.rglob("*") if p.is_file())
    return theirs == sorted(mine + ["complete.txt"]) and all((inside / m).read_bytes() == (f / m).read_bytes() for m in mine)
(work / "my plant.json").write_text("{}"); code, said, opened, first = run(exe, "my plant.json"); ok("the first time it unpacks everything, and opens the window", code == 0 and "opened" in opened and same(), f"{code} {said}"); ok("  with the plant that was dropped on it, by its whole path", str(work / "my plant.json") in opened, opened)
stamp = {p: p.stat().st_mtime_ns for p in folder().rglob("*")}; code, said, opened, second = run(); ok("the next time it writes nothing, and is quick", code == 0 and "opened" in opened and stamp == {p: p.stat().st_mtime_ns for p in folder().rglob("*")} and second < 7, f"{code} {said} {second:.1f} s"); print(f"       {first:.1f} s the first time, {second:.1f} s after that, and 4 of those are the wait for the window")
gone = folder() / "programs/again/the same.txt"; gone.unlink(); code, *_ = run(); ok("a file that is gone comes back", code == 0 and same())
bad = folder() / "programs/window/rules.txt"; bad.write_text("evil rules\n"); code, said, opened, _ = run(); ok("a file that was changed stops the window, is put right, and the window opens after all", code == 0 and "opened" in opened and same(), f"{code} {said}")
(folder() / "complete.txt").unlink(); big = max((p for p in folder().rglob("*") if p.is_file()), key=lambda p: p.stat().st_size); big.write_bytes(bytes(big.stat().st_size)); code, *_ = run(); ok("after a power cut that left a file full of zeros, it is put right", code == 0 and same())
other = work / "home2"; cut = []
for k in range(4):
    p = start(home=other); time.sleep(0.04 + 0.12 * k); p.send_signal(signal.SIGKILL); p.wait(); cut.append(sum(1 for q in other.rglob("*") if q.is_file()))
code, said, opened, _ = run(home=other); ok(f"killed four times while it unpacked ({', '.join(map(str, cut))} files there), it still gets there", code == 0 and "opened" in opened and same(other), f"{code} {said}")
third = work / "home3"; (work / "opened").unlink(missing_ok=True); two = [start(home=third) for _ in range(3)]; codes = [p.wait(100) for p in two]; ok("opened three times at once, all three open", codes == [0, 0, 0] and (work / "opened").read_text().count("opened") == 3 and same(third), f"{codes} {[p.stderr.read() for p in two]}")
whole = exe.read_bytes(); hurt = work / "hurt"; rest = len(whole) - os.path.getsize(native); quiet = True
for name, spoilt in {"cut short": whole[:-rest // 3], "a byte changed in the middle": whole[:-rest // 2] + bytes([whole[-rest // 2] ^ 0x55]) + whole[-rest // 2 + 1:], "a byte changed in its list": whole[:os.path.getsize(native) + 200] + bytes([whole[os.path.getsize(native) + 200] ^ 1]) + whole[os.path.getsize(native) + 201:], "nothing behind it": whole[:os.path.getsize(native)]}.items():
    hurt.write_bytes(spoilt); hurt.chmod(0o755); h = work / ("home " + name); code, said, opened, _ = run(hurt, home=h); ok(f"a damaged copy ({name}) says so, and opens nothing", code == 1 and "damaged" in said and opened == "" and "damaged" in (h / "Harmonia/errors.txt").read_text() and not list(h.rglob("*.part")) and not list(h.rglob("complete.txt")), f"{code} {said} {opened}")
r = random.Random(7); odd = []
for k in range(25):
    at = r.randrange(os.path.getsize(native) + 20, len(whole)); hurt.write_bytes(whole[:at] + bytes([whole[at] ^ (1 << r.randrange(8))]) + whole[at + 1:]); hurt.chmod(0o755); h = work / "homes"; shutil.rmtree(h, ignore_errors=True); code, said, opened, _ = run(hurt, home=h)
    if not (code == 1 and "damaged" in said and opened == ""): odd.append((at, code, said))
ok("one bit changed anywhere in what it carries is always noticed (25 places)", not odd, str(odd))
window.write_text("#!/bin/sh\nexit 7\n"); subprocess.run([pack, native, str(inside), str(hurt), "1"], check=True, capture_output=True); hurt.chmod(0o755); code, said, *_ = run(hurt, home=work / "home4"); ok("a window that always stops is spoken of, with its code", code == 1 and "stopped while it was starting (code 7)" in said, f"{code} {said}")
if os.geteuid() == 0 or os.environ.get("CI"):
    small = work / "small"; small.mkdir(); sudo = [] if os.geteuid() == 0 else ["sudo"]
    if subprocess.run([*sudo, "mount", "-t", "tmpfs", "-o", f"size=30m,uid={os.getuid()}", "tmpfs", str(small)]).returncode == 0:
        code, said, opened, _ = run(home=small); subprocess.run([*sudo, "umount", str(small)]); ok("a disk without enough room is spoken of", code == 1 and "enough room" in said and opened == "", f"{code} {said}")
shutil.rmtree(work, ignore_errors=True); print("All is well." if not failed else f"{failed} things are wrong."); sys.exit(failed > 0)
