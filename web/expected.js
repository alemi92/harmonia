// Writes what the web engine does with each diagram, so the C# engine can be held to the same answers.
const fs = require("fs"), path = require("path"), run = require("./dump.js"), dir = path.join(__dirname, "../tests/expected");
fs.mkdirSync(dir, { recursive: true });
for (const [name, file, faults, steps] of [
  ["water-day", "water-power", [], 8640], ["water-mud", "water-power", [[6120, "mud"], [6840, "ok"], [7200, "press go"]], 8640], ["water-cloud", "water-power", [[5400, "cloud"]], 15000],
  ["water-pump", "water-power", [[5700, "pump"], [5900, "accept eq.pump"], [6300, "ok"], [6900, "valve"], [7100, "aside eq.valve"], [7400, "ok"], [7500, "hold cpump"], [7900, "free cpump"]], 8640],
  ["leach-blower", "leach-tank", [[900, "blower"], [4000, "ok"], [5000, "hold cl"], [6500, "free cl"]], 7200],
  ["leach-day", "leach-tank", [], 7200], ["leach-probe", "leach-tank", [[1800, "probe"], [4000, "ok"]], 7200], ["leach-empty", "leach-tank", [[1800, "empty"], [6000, "ok"], [6100, "press lime"]], 9000]]) {
  const { e, rows, looks } = run(file, faults, steps), short = v => (v === null ? null : +v.toPrecision(12));
  fs.writeFileSync(path.join(dir, name + ".json"), JSON.stringify({ file: file + ".json", faults, steps, rows: rows.map(r => r.map(short)), log: e.log.map(l => l.text), looks }).replace(/\],\[/g, "],\n["));
}
