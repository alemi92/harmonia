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

// Diagrams put together at random, with what the page says is wrong with each. They hold every kind of part, sound and unsound.
Object.assign(globalThis, require("./engine.js")); const { inspect, makePart } = require("./safety.js"), S = path.join(__dirname, "../shared/"), cat = JSON.parse(fs.readFileSync(S + "catalog.json")).kinds, read = f => JSON.parse(fs.readFileSync(S + f + ".json"));
const r = new Noise(77), pick = l => l[Math.floor((r.next() + 0.5) * l.length * 0.999999)], chance = p => r.next() + 0.5 < p, made = [];
for (let k = 0; k < 120; k++) {
  const nodes = [], wires = [], add = kind => { const set = {}; for (const [a, , v] of cat[kind].set) set[a] = v; const n = { id: kind + nodes.length, kind, x: nodes.length * 40, y: 0, title: cat[kind].name + " " + nodes.length, set }; nodes.push(n); return n; };
  for (let i = 0; i < 3; i++) { const n = add("reading"); n.set.channel = 101 + i; n.set.unit = pick(["kW", "%"]); if (chance(0.7)) { n.set.least = 0; n.set.most = 100; } } if (chance(0.6)) Object.assign(add("entry").set, { channel: 101, auto: 0 }); if (chance(0.5)) add("toggle").set.on = 1; add("number"); if (chance(0.4)) add("alarms").set.level = pick([1, 2, 3]);
  const outs = type => nodes.flatMap(n => cat[n.kind].out.map((o, p) => [n.id + "." + p, o[1]])).filter(o => type === "any" || o[1] === type).map(o => o[0]);
  for (let i = 0; i < 9; i++) {
    const n = add(pick(["range", "range", "switch", "switch", "all", "any", "not", "not", "hold", "start", "alarm", "dose", "maths"])), k2 = cat[n.kind], before = nodes.pop(), wide = ["all", "any", "alarm"].includes(n.kind);
    if (n.kind === "range") { n.set.lo = pick([20, 40, 90]); n.set.hi = pick([60, 80]); } if (n.kind === "switch") { n.set.on = pick([30, 70]); n.set.off = pick([40, 60, 70]); n.set.lost = pick([0, 0, 0, 1]); } if (n.kind === "hold") n.set.min = 1; if (n.kind === "alarm") { n.set.after = 0; n.set.level = pick([1, 2, 3]); } if (n.kind === "maths") n.set.op = pick(["+", "-", "*", "/"]); if (n.kind === "dose") Object.assign(n.set, { below: 50, until: pick([40, 60]), max: 90 });
    k2.in.forEach(([, type], q) => { if (wide ? q < 3 : chance(0.95)) { const from = outs(type); if (from.length) wires.push([pick(from), n.id + "." + q]); } }); nodes.push(before);
  }
  const bits = outs("bit"); for (let i = 0; i < 3; i++) { const n = add("command"); n.set.channel = pick([201, 202, 203, 204]); n.set.doubt = pick([0, 0, 1]); wires.push([pick(bits), n.id + ".0"]); }
  const items = nodes.filter(n => n.kind === "command" && chance(0.7)).map((n, i) => ({ id: "m" + i, type: "pump", x: i * 90, y: 0, label: "Machine " + (i + 1), cmd: n.id, run: 401 + i }));
  const doc = { format: "harmonia-canvas/1", name: "Random " + k, plant: "", step: 1, speed: 1, start: 0, warm: 0, nodes, wires, types: [], parts: [], view: { items, pipes: [] } }; made.push({ doc, says: inspect(doc, cat).map(f => f.level + "|" + f.node + "|" + f.text) });
}
fs.writeFileSync(path.join(dir, "safety.txt"), made.map(m => JSON.stringify(m)).join("\n"));
// Parts made of other parts: the new diagram, and that it still does the same as the old one.
fs.writeFileSync(path.join(dir, "parts.txt"), [["water-power", ["rntu", "rcl", "fill"], "Water passes"], ["water-power", ["rdy", "run"], "x"], ["water-power", ["rdy", "ppc"], "x"], ["water-power", ["shed", "noh"], "Power order"], ["water-power", ["go"], "x"], ["leach-tank", ["low", "hold", "safe", "air"], "Air control"], ["leach-tank", ["lime", "cl"], "Lime"]].map(([f, ids, name]) => { const doc = read(f), m = makePart(doc, cat, ids, name); return JSON.stringify({ file: f + ".json", ids, name, id: m.id ?? null, why: m.why ?? null, nodes: doc.nodes, wires: doc.wires, parts: doc.parts, items: doc.view.items, pipes: doc.view.pipes }); }).join("\n"));
// What the plant view paints, picture after picture.
fs.writeFileSync(path.join(dir, "drawing.txt"), require("./films.js").lines().join("\n"));
