Object.assign(globalThis, require("./engine.js")); Object.assign(globalThis, require("./scene.js")); // the page is one script, so its parts expect each other
const fs = require("fs"), { PlantView } = require("./plant.js"), { Engine } = require("./engine.js"), S = __dirname + "/../shared/";
const cat = JSON.parse(fs.readFileSync(S + "catalog.json"));
module.exports = function (file, faults, steps) {
  const doc = JSON.parse(fs.readFileSync(S + file + ".json")), e = new Engine(doc, cat); const rows = [], looks = [], view = new PlantView(e);
  for (let k = 1; k <= steps; k++) { for (const [at, f] of faults) if (at === k) { if (f.startsWith("press ")) e.press(f.slice(6)); else if (/^(accept|aside|hold|free) /.test(f)) { const [w, id] = f.split(" "); if (w === "accept") e.accept(id); else if (w === "aside") e.setAside(id, 1); else doc.nodes.find(n => n.id === id).set.held = w === "hold" ? 1 : 0; } else e.plant.setFault(f === "ok" ? "" : f); }
    e.step(doc.step); if (k % 60 === 0) rows.push([e.t, ...doc.nodes.flatMap(n => e.out[n.id])]);
    if (k % 600 === 0) looks.push({ alarms: e.live().map(a => [a.key, a.text, a.level, a.active, a.seen].join("|")), items: doc.view.items.map(i => { const c = i.cmd && e.src[i.cmd]?.[0], from = c || (i.band ? [i.band, 0] : i.type === "start" ? [i.node, 0] : null), why = i.cmd && num(doc.nodes.find(n => n.id === i.cmd).set.held) ? [] : from ? e.why(...from) : []; return [i.id, view.state(i).text, view.alarm(i)?.key ?? "", ...new Set(why.map(r => (r.ok ? "+" : "-") + r.text))].join("|"); }), flows: doc.view.pipes.map(q => (view.flows(q) ? 1 : 0)).join("") }); }
  return { e, doc, rows, looks };
};
if (require.main === module) {
  for (const [f, faults, steps] of [["water-power", [], 17280], ["leach-tank", [], 14400]]) {
    const { e, doc, rows } = module.exports(f, faults, steps); console.log("==", f, "t(h)", (e.t / 3600).toFixed(1));
    const idx = []; doc.nodes.forEach(n => e.out[n.id].forEach((_, p) => idx.push(n.id + "." + p)));
    idx.forEach((k, c) => { const v = rows.map(r => r[c + 1]).filter(x => x !== null); console.log(k.padEnd(8), "min", Math.min(...v).toFixed(2), "max", Math.max(...v).toFixed(2), "mean", (v.reduce((a, b) => a + b, 0) / v.length).toFixed(2)); });
    e.log.slice(0, 14).reverse().forEach(l => console.log("  ", (l.t / 3600).toFixed(2), l.text));
  }
}
