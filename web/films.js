// Plays the plant view as a window would, picture after picture, and writes down what is painted. The C# program plays the same and has to paint the same.
Object.assign(globalThis, require("./engine.js")); Object.assign(globalThis, require("./scene.js")); Object.assign(globalThis, require("./draw.js")); Object.assign(globalThis, require("./motion.js")); Object.assign(globalThis, require("./looks.js"));
const fs = require("fs"), path = require("path"), { PlantView } = require("./plant.js"), at = p => path.join(__dirname, "..", p), cat = JSON.parse(fs.readFileSync(at("shared/catalog.json"))), css = fs.readFileSync(at("web/page.html"), "utf8");
const LOOK = [[false, false], [true, false], [false, true], [true, true]].map(([dark, calm]) => coloursOf(css, dark, calm));
// Each film: name, diagram, engine steps between two readings, and what happens at which picture. A picture is 40 milliseconds, and new readings come with every third.
const FILMS = [
  ["water, a normal day", "shared/water-power.json", 1, {}], ["water, stop and start", "shared/water-power.json", 1, { 10: "press go", 60: "press go" }], ["water, pump fails", "shared/water-power.json", 6, { 5: "fault pump", 90: "accept eq.pump", 120: "fault " }], ["water, valve fails", "shared/water-power.json", 6, { 5: "fault valve" }], ["water, sensor fails", "shared/water-power.json", 6, { 5: "fault sensor", 100: "less" }], ["water, evening", "shared/water-power.json", 40, {}],
  ["leach, a normal day", "shared/leach-tank.json", 8, {}], ["leach, probe fails", "shared/leach-tank.json", 8, { 20: "fault probe" }], ["leach, blower fails", "shared/leach-tank.json", 8, { 20: "fault blower", 100: "pause" }],
  ["own equipment", "tests/own-equipment.json", 1, { 60: "fault silent", 110: "fault " }], ["readings stop coming", "shared/water-power.json", 1, { 20: "stuck" }]
];
const LAST = 160, SHOTS = [0, 6, 15, 25, 40, 64, 70, 76, 90, 110, 130, 160];
function play([, file, steps, events], shot) {
  const doc = JSON.parse(fs.readFileSync(at(file))), e = new Engine(doc, cat); for (let i = 0; i < doc.warm / doc.step; i++) e.step(doc.step); e.log = []; e.alarms = e.alarms.filter(a => a.active);
  const v = new PlantView(e), m = new Motion(v); v.plotter = new Scene(e); v.motion = m; let running = true, stuck = false;
  for (let k = 0; k <= LAST; k++) {
    const [what, arg] = (events[k] ?? "").split(/ (.*)/); if (what === "fault") e.plant.setFault(arg); else if (what === "press") e.press(arg); else if (what === "accept") e.accept(arg); else if (what === "less") m.less = true; else if (what === "pause") running = false; else if (what === "stuck") stuck = true;
    if (k % 3 === 0 && running && !stuck) for (let i = 0; i < steps; i++) e.step(doc.step); m.tick(k * 40, running); shot(k, v, m, e);
  }
}
const tape = draw => { const t = new Tape(); draw(t); return t; };
// One line for each picture: the background, each pipe, and the moving part, words and alarm mark of each item, as the last four signs of what was painted.
function lines() {
  const out = []; for (const film of FILMS) play(film, (k, v, m) => {
    const n = SHOTS.indexOf(k); if (n < 0) return; const C = LOOK[n % 4], all = [tape(p => v.back(p, C)), ...v.view.pipes.map(q => tape(p => v.pipeLive(p, C, q, m))), ...v.view.items.flatMap(it => [tape(p => v.live(p, C, it, m)), tape(p => v.words(p, C, it)), tape(p => v.marks(p, C, it, m, k * 40))])];
    out.push(film[0] + "|" + k + "|" + all.map(t => t.hash().slice(4)).join(" "));
  }); return out;
}
module.exports = { FILMS, LOOK, play, lines, tape };
if (require.main === module) { // node web/films.js "water, pump fails" 40 "live pump" : the calls of one layer in words
  const [, , name, k0, layer] = process.argv; play(FILMS.find(f => f[0] === name), (k, v, m) => { if (k !== +k0) return; const C = LOOK[SHOTS.indexOf(k) % 4], [w, id, b] = layer.split(" "), it = v.view.items.find(i => i.id === id); console.log(String(tape(p => (w === "back" ? v.back(p, C) : w === "pipe" ? v.pipeLive(p, C, v.view.pipes.find(q => q.a === id && q.b === b), m) : w === "marks" ? v.marks(p, C, it, m, k * 40) : v[w](p, C, it, m))))); });
}
