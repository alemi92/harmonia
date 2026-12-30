// The plant view: equipment, pipes and gauges, tied to the same signals as the diagram. Mirrors src/Harmonia.Canvas/PlantView.cs.
const SIZE = { solar: [190, 122], inverter: [100, 108], battery: [124, 104], homes: [156, 108], shops: [140, 108], river: [170, 104], pump: [120, 108], blower: [112, 108], valve: [84, 92], vessel: [170, 168], tank: [180, 216], hopper: [110, 132], drain: [88, 62], taps: [150, 112], end: [152, 44], beacon: [64, 88], gauge: [190, 84], start: [178, 92], test: [206, 104], trend: [300, 176], meter: [104, 92], box: [128, 92] };
// How far down a pipe joins on the left and the right, where that isn't half way.
const PORT = { tank: [65, 177], valve: [60, 60], vessel: [84, 84], hopper: [66, 114], drain: [18, 18], taps: [47, 56], meter: [46, 46], pump: [54, 54], blower: [54, 54] };
// Sizes and joints before the drawings of December 2026. A diagram from then keeps its pipes straight.
const OLD = { solar: [150, 92, 46, 46], inverter: [92, 76, 38, 38], battery: [108, 88, 44, 44], homes: [128, 92, 46, 46], shops: [118, 92, 46, 46], river: [150, 88, 44, 44], pump: [68, 68, 34, 34], blower: [68, 68, 34, 34], valve: [64, 56, 34.72, 34.72], vessel: [150, 126, 63, 63], tank: [160, 190, 57, 155.8], hopper: [96, 116, 58, 58], drain: [70, 40, 20, 20], taps: [118, 92, 46, 46], beacon: [56, 72, 36, 36], meter: [96, 72, 36, 36], box: [120, 80, 40, 40] };
const joint = (t, right) => PORT[t]?.[right ? 1 : 0] ?? (SIZE[t] ?? SIZE.box)[1] / 2;
// Moves a symbol of an older diagram so that its left pipe stays where it was, and its middle too.
function regrow(it, t) { const o = OLD[t]; if (o) { it.x = Math.round(it.x + (o[0] - SIZE[t][0]) / 2); it.y = Math.round(it.y + o[2] - joint(t)); } }
const MACHINES = ["pump", "blower", "valve", "homes", "shops", "beacon"];
// Units that say how fast something runs now. A total, such as m³, doesn't.
const PACE = /\/\s?(s|min|h|d)$|^[kM]?W$|^A$/;
class PlantView {
  constructor(engine) { this.motion = null; this.set(engine); this.sel = null; this.pull = null; this.arrange = false; }
  set(engine) { this.e = engine; }
  get view() { return this.e.doc.view; }
  item(id) { return this.view.items.find(i => i.id === id); }
  own(it) { const n = it.type === "own" && this.e.doc.nodes.find(x => x.id === it.node); return n ? { n, d: this.e.cat[n.kind].own } : null; }
  shape(it) { return it.type === "own" ? this.own(it)?.d.shape ?? "box" : it.type; }
  size(it) { return SIZE[this.shape(it)] ?? SIZE.box; }
  side(it, s) { const [w, h] = this.size(it), t = this.shape(it); return s === "l" ? [it.x, it.y + joint(t)] : s === "r" ? [it.x + w, it.y + joint(t, true)] : s === "t" ? (t === "tank" && it.stir ? [it.x + 44, it.y + 12] : [it.x + w / 2, it.y]) : [it.x + w / 2, it.y + h]; }
  val(ref) { if (!ref) return undefined; const [i, p] = ref.split("."); return this.e.out[i]?.[+p] ?? null; }
  // The level that a symbol shows: its reading, or the first percentage among the readings of someone's own tank. Undefined when it has none.
  level(it) { if (it.value) return this.val(it.value); const own = this.shape(it) === "tank" && this.own(it); if (!own) return undefined; const j = own.d.reads.findIndex(r => r.type === "num" && r.unit === "%"); return j < 0 ? undefined : this.e.out[own.n.id]?.[j] ?? null; }
  unit(ref) { const [i, p] = ref.split("."); return this.e.doc.nodes.some(n => n.id === i) ? this.e.unit(i, +p) : { unit: "", digits: 1 }; }

  // What state a machine is in, in words. "on" is what it reports, "asked" is what the rules asked for.
  state(it) {
    const w = this.e.watch[it.id] ?? {}, t = this.shape(it), line = t === "homes" || t === "shops", own = this.own(it);
    if (own) { const j = own.d.reads.findIndex(r => r.type === "bit"), v = j < 0 ? undefined : this.e.out[own.n.id]?.[j]; return { on: v === 1, key: v === undefined ? "none" : v === null ? "lost" : v ? "on" : "off", text: v === undefined ? "" : v === null ? "No signal" : own.d.reads[j].label + ": " + (v ? "on" : "off") }; }
    if (!it.run && !it.cmd) return { on: true, key: "none", text: "" };
    const on = it.run ? w.ran === 1 : w.asked === 1; if (it.run && !has(w.ran)) return { on: false, key: "lost", text: t === "tank" ? "Stirrer: no signal" : "No signal" };
    if (w.bad) return { on, key: "bad", text: w.bad[0].toUpperCase() + w.bad.slice(1) };
    const held = it.cmd && !!this.e.st[it.cmd]?.held;
    return { on, key: on ? "on" : "off", held, text: held ? "Held off by hand" : t === "valve" ? (on ? "Open" : "Closed") : t === "tank" ? (on ? "Stirrer running" : "Stirrer stopped") : line ? (on ? "Power on" : "Power off") : t === "beacon" ? (on ? "Ringing" : "Quiet") : on ? "Running" : "Stopped" };
  }
  // Whether anything is known now about what stands at one end of a pipe.
  known(end) { const it = this.item(end.split(".")[0]); return !it || (!it.value || has(this.val(it.value))) && this.state(it).key !== "lost"; }
  // How much of its full speed a reading stands for, from -1 to 1. Null when the reading isn't known, undefined when there is none.
  rate(x) { if (!x.rate) return undefined; const v = this.val(x.rate); return has(v) ? clamp(v / (num(x.full) || 1), -1, 1) : null; }
  // Whether a machine itself reports that it runs, or a reading shows that it does. Being asked to run is no proof.
  proof(it) {
    const own = this.own(it), t = this.shape(it); if (own) { const j = own.d.reads.findIndex(r => r.type === "bit"), o = this.e.out[own.n.id] ?? [], k = own.d.reads.findIndex(r => r.type === "num" && PACE.test(r.unit ?? "")); return j >= 0 ? o[j] === 1 : t === "meter" && k >= 0 && (o[k] ?? 0) > 0; }
    if (it.run) return this.e.watch[it.id]?.ran === 1; return (t === "solar" || t === "inverter") && (this.val(it.value) ?? 0) > 0.05;
  }
  // How fast it goes while it runs. One steady speed, unless a reading tells more.
  speed(it) { const r = this.shape(it) === "solar" ? clamp((this.val(it.value) ?? 0) / (num(it.full) || 30), 0, 1) : this.rate(it); return has(r) ? 0.3 + 0.7 * Math.abs(r) : 1; }
  // What is known about a pipe. flow: something runs through it, and that is proven. still: nothing does. full: nobody can tell, because the diagram names no proof. lost: the proof isn't known now.
  runs(p) {
    const r = this.rate(p), no = { key: "still", share: 0 }, lost = { key: "lost", share: 0 }; if (r === null) return lost; let sure = true, all = true;
    for (const f of p.flow) { const off = f[0] === "!", it = this.item(off ? f.slice(1) : f); if (!it) return no; const by = it.value && !it.run, st = by ? null : this.state(it); if (by ? !has(this.val(it.value)) : st.key === "lost") return lost; if ((by ? this.val(it.value) > 0.05 : st.on) === off) all = false; if (!by && !it.run && !this.own(it)) sure = false; }
    if (!all) return no; if (r === undefined) return !p.flow.length ? (this.known(p.a) && this.known(p.b) ? { key: "full", share: 0 } : lost) : sure ? { key: "flow", share: 1 } : { key: "full", share: 0 };
    return Math.abs(r) < 0.01 ? no : sure ? { key: "flow", share: r } : { key: "full", share: 0 };
  }
  flows(p) { return this.runs(p).key === "flow"; }
  long(p) { const r = this.route(p) ?? []; let n = 0; for (let k = 1; k < r.length; k++) n += Math.abs(r[k][0] - r[k - 1][0]) + Math.abs(r[k][1] - r[k - 1][1]); return n; }
  route(p) {
    const [i, s] = p.a.split("."), [j, r] = p.b.split("."), a = this.item(i), b = this.item(j); if (!a || !b) return null;
    const [x1, y1] = this.side(a, s), [x2, y2] = this.side(b, r), h1 = s === "l" || s === "r", h2 = r === "l" || r === "r", mx = Math.round((x1 + x2) / 2), my = Math.round((y1 + y2) / 2);
    if (h1 && h2 && Math.abs(y1 - y2) <= 5) return [[x1, y1], [x2, y1]]; if (!h1 && !h2 && Math.abs(x1 - x2) <= 5) return [[x1, y1], [x1, y2]];
    const q = h1 && h2 ? [[x1, y1], [mx, y1], [mx, y2], [x2, y2]] : h1 ? [[x1, y1], [x2, y1], [x2, y2]] : h2 ? [[x1, y1], [x1, y2], [x2, y2]] : [[x1, y1], [x1, my], [x2, my], [x2, y2]];
    return q.filter((c, k) => !k || c[0] !== q[k - 1][0] || c[1] !== q[k - 1][1]);
  }
  // The most urgent live alarm that belongs to a piece of equipment.
  alarm(it) { return this.e.live().find(a => a.active && (a.from === it.id && a.key.startsWith("eq.") || (it.alarms ?? []).includes(a.from) || it.node && a.from === it.node || it.band === a.from)); }
  bounds() { let a = 1e9, b = 1e9, c = -1e9, d = -1e9; for (const i of this.view.items) { const [w, h] = this.size(i); a = Math.min(a, i.x); b = Math.min(b, i.y); c = Math.max(c, i.x + w); d = Math.max(d, i.y + h + 38); } return a > c ? [0, 0, 100, 100] : [a, b, c, d]; }
  hit(x, y) {
    const I = this.view.items;
    for (let q = I.length - 1; q >= 0; q--) { const it = I[q], [w, h] = this.size(it); if (this.arrange && this.pipes(it)) for (const s of "lrtb") { const [a, b] = this.side(it, s); if (Math.hypot(a - x, b - y) < 10) return { what: "side", it, s }; } const b = this.button(it); if (!this.arrange && b && x >= b.x && x <= b.x + b.w && y >= b.y && y <= b.y + b.h) return { what: "button", it }; if (x >= it.x - 4 && x <= it.x + w + 4 && y >= it.y - 4 && y <= it.y + h + 36) return { what: "item", it }; }
    if (this.arrange) for (const p of this.view.pipes) { const r = this.route(p); if (r) for (let k = 1; k < r.length; k++) { const [a, b] = r[k - 1], [c, d] = r[k]; if (x > Math.min(a, c) - 7 && x < Math.max(a, c) + 7 && y > Math.min(b, d) - 7 && y < Math.max(b, d) + 7) return { what: "pipe", p }; } }
    return null;
  }
  pipes(it) { return !["gauge", "start", "test", "trend"].includes(it.type); }
  button(it) {
    const s = this.e.st[it.node] ?? {}, n = this.e.all[it.node]; if (!n) return null;
    if (it.type === "start") return { x: it.x + 12, y: it.y + 56, w: 74, h: 26, label: s.run ? "Stop" : "Start", dim: !s.run && this.e.inp[it.node]?.[0] !== 1 };
    if (it.type === "test") return { x: it.x + 12, y: it.y + 70, w: 108, h: 26, label: this.e.simulated && num(n.set.auto) ? "Miss the tests" : "Test now" }; return null;
  }

  // The picture in five layers, back to front: what never moves, pipes, equipment, words, and alarms. The first is kept as a picture of its own, and the others are painted when something in them changes.
  draw(p, C, now = 0, m = this.motion) {
    if (!m) { m = new Motion(this); m.tick(0, now > 0); }
    this.back(p, C); for (const q of this.view.pipes) this.pipeLive(p, C, q, m); for (const it of this.view.items) this.live(p, C, it, m); for (const it of this.view.items) this.words(p, C, it); for (const it of this.view.items) this.marks(p, C, it, m, now);
  }
  bent(q) { const r = this.route(q); if (!r) return null; const key = r.join(), kept = (this.bends ??= new Map()).get(q); if (kept?.key === key) return kept; const b = { key, r, mid: bend(r, 0), up: bend(r, -2.6), down: bend(r, 2.6), long: this.long(q) }; this.bends.set(q, b); return b; }
  back(p, C) {
    const S = skin(C); for (const q of this.view.pipes) { const b = this.bent(q); if (!b) continue; if (this.pipe === q) p.stroke(b.mid, C.pick, 24); pipeStill(p, C, S, q, b); }
    for (const it of this.view.items) if (it.at) { const o = this.item(it.at); if (o) { const [w, h] = this.size(it), [ow] = this.size(o), up = it.y + h < o.y; p.line([[it.x + w / 2, up ? it.y + h : it.y], [clamp(it.x + w / 2, o.x + ow * 0.32, o.x + ow * 0.68), up ? o.y + 14 : o.y + this.size(o)[1] - 14]], C.mute, 1.2, 2); } }
    for (const it of this.view.items) {
      const [w, h] = this.size(it), t = this.shape(it), card = !this.pipes(it); if (this.sel === it.id) p.rect(it.x - 7, it.y - 7, w + 14, h + (card ? 14 : 48), 8, "none", C.pick, 3); p.push(it.x, it.y);
      if (card) { p.rect(1.5, 3, w, h, 7, veil("#0b1216", C.dark ? 0.35 : 0.12)); p.rect(0, 0, w, h, 6, C.face, C.edge, 1); } else if (t === "end") p.poly([[0, 0], [w - 22, 0], [w, h / 2], [w - 22, h], [0, h]], C.face, C.dark ? C.edge : S.edge, 1.4); else LOOKS[t].still(p, C, S, { it }); p.pop();
    }
    if (this.pull) p.line([this.pull.a, this.pull.b], C.pick, 4, 2); if (this.arrange) for (const it of this.view.items) if (this.pipes(it)) for (const s of "lrtb") { const [q, r] = this.side(it, s); p.dot(q, r, 5, C.face, C.pick); }
  }
  pipeLive(p, C, q, m) { const b = this.bent(q); if (b) pipeFlow(p, C, skin(C), q, b, m.flow(q), m); }
  // What a drawing needs to know about its own equipment.
  about(it, m) {
    const t = this.shape(it), o = { it, q: m.pose(it), st: this.state(it), asked: this.e.watch[it.id]?.asked === 1, blank: it.type === "own" && t === "tank" && this.level(it) === undefined }; if (t === "battery") o.share = this.rate(it) ?? 0;
    if (t === "tank" || t === "taps" || t === "drain") { const into = this.view.pipes.find(q => q.b === it.id + ".l"); if (into && m.flow(into).fall > 0) o.falls = m.flow(into); }
    if (t === "tank" && it.bubbles) { const b = this.item(it.bubbles); if (b) { const q = m.pose(b), air = this.view.pipes.find(x => x.a.split(".")[0] === b.id); o.blows = { glow: this.proof(b) || q.pace > 0 ? Math.min(1, q.pace * 2) : 0, rise: (air ? m.flow(air).phase : 0) * 0.012 }; } }
    if (t === "meter") { const own = this.own(it), j = own ? own.d.reads.findIndex(r => r.type === "num") : -1; o.digits = j < 0 ? "" : has(this.e.out[own.n.id]?.[j]) ? fmt(this.e.out[own.n.id][j], own.d.reads[j].digits) : "--"; }
    return o;
  }
  live(p, C, it, m) {
    const t = this.shape(it), S = skin(C); if (t === "end") return; p.push(it.x, it.y); if (t !== "gauge" && LOOKS[t]) LOOKS[t].live(p, C, S, this.about(it, m));
    if (t === "gauge") {
      const [w] = this.size(it), [lo, hi] = this.band(it), min = num(it.min), max = num(it.max) || 1, X = q => 12 + clamp((q - min) / (max - min || 1), 0, 1) * (w - 24), v = this.val(it.value), q = m.pose(it), ok = has(v) && v >= lo && v <= hi;
      p.rect(12, 60, w - 24, 9, 4.5, along(0, 60, 0, 69, [0, mix(C.pipe, BLACK, 0.22)], [1, mix(C.pipe, WHITE, 0.12)])); p.fill(Outline.box(X(lo), 60, Math.max(2, X(hi) - X(lo)), 9, Math.min(4.5, Math.max(2, X(hi) - X(lo)) / 2)), along(0, 60, 0, 69, [0, mix(C.good, WHITE, 0.25)], [1, mix(C.good, BLACK, 0.12)]));
      if (q.level !== null && has(v)) { const x = X(q.level); p.poly([[x, 61], [x - 7.5, 77], [x + 7.5, 77]], ok ? C.ink : C.bad, C.face, 1.4); }
      // The dot beats once when a new reading comes in. When it stops, the sensor has nothing new to say.
      const u = q.beat, x = w - 17, c = has(v) ? C.good : C.bad; if (u < 1) p.dot(x, 41, 3.5 + 7 * u, veil(mix(C.good, C.run, 0.6), 0.55 * (1 - u))); p.dot(x, 41, 3.5, mix(c, C.dark ? WHITE : BLACK, 0.18));
    }
    p.pop();
  }
  words(p, C, it) {
    const { x, y } = it, [w, h] = this.size(it), t = this.shape(it), st = this.state(it), v = this.level(it), a = this.alarm(it), card = !this.pipes(it);
    if (card) { if (a) p.rect(x, y, w, h, 6, "none", C.bad, 2); p.text(x + 12, y + 20, fit(it.label, w - 50, 13), 13, 600, C.ink); }
    switch (t) {
      case "tank": { if (v === undefined && it.type === "own") break; const side = it.stir ? 128 : 90; p.text(x + side, y + (it.stir ? 143 : 130), has(v) ? fmt(v, 0) + " %" : "No data", it.stir ? 17 : 26, 600, has(v) ? "#ffffff" : C.bad, "middle"); break; }
      case "end": p.text(x + (w - 14) / 2, y + h / 2 + 5, fit(it.label, w - 26, 13), 13, 600, C.ink, "middle"); break;
      case "gauge": { const [lo, hi] = this.band(it), u = this.unit(it.value), ok = has(v) && v >= lo && v <= hi; p.text(x + 12, y + 46, has(v) ? fmt(v, u.digits) : "No data", 20, 600, ok ? C.ink : C.bad); if (has(v)) p.text(x + 18 + wide(fmt(v, u.digits), 20), y + 46, u.unit, 13, 400, C.mute); break; }
      case "start": { const s = this.e.st[it.node] ?? {}; p.text(x + 12, y + 44, s.run ? "Running the plant" : this.e.inp[it.node]?.[0] === 1 ? "Ready to start" : "Not ready yet", 14, 400, C.mute); break; }
      case "test": { const o = this.e.out[it.node] ?? [], s = this.e.st[it.node] ?? {}, [lo, hi] = this.band(it), u = this.unit(it.node + ".0"), ok = has(o[0]) && o[0] >= lo && o[0] <= hi; p.text(x + 12, y + 44, has(o[0]) ? (fmt(o[0], u.digits) + " " + u.unit) : "No test yet", 18, 600, ok ? C.ink : C.bad); p.text(x + 12, y + 61, o[1] === 1 ? "Next in " + Scene.span(s.due) : "No test in date", 12, 400, o[1] === 1 ? C.mute : C.warn); break; }
      case "trend": { const n = this.e.all[it.node]; if (n) this.plotter.plot(p, C, n, this.e.st[n.id] ?? {}, x + 40, y + 34, w - 54, h - 72); break; }
    }
    const b = this.button(it); if (b) { p.rect(b.x, b.y, b.w, b.h, 4, b.dim ? C.ground : C.btn, C.edge, 1); p.text(b.x + b.w / 2, b.y + 17, b.label, 13, 600, b.dim ? C.mute : C.ink, "middle"); }
    if (!card && t !== "end") {
      const below = this.view.pipes.some(q => q.a === it.id + ".b" || q.b === it.id + ".b"), lx = below ? x + w / 2 + 18 : x + w / 2, la = below ? "start" : "middle"; // step aside for a pipe that leaves below
      p.text(lx, y + h + 18, it.label, 13, 600, C.ink, la); const own = this.own(it), u = it.value && t !== "tank" ? this.unit(it.value) : null, r = t === "battery" ? this.rate(it) : undefined, two = own ? own.d.reads.filter(r => r.type === "num").slice(0, 2).map(r => [r, this.e.out[own.n.id]?.[own.d.reads.indexOf(r)]]) : [];
      const say = own ? two.map(([r, z]) => r.label + " " + (has(z) ? fmt(z, r.digits) + " " + (r.unit || "") : "no data")).join(", ") || st.text : u ? (has(v) ? fmt(v, u.digits) + " " + u.unit + (!has(r) || Math.abs(r) < 0.01 ? "" : r > 0 ? ", charging" : ", supplying") : "No data") : st.text;
      p.text(lx, y + h + 34, say, 12, 400, st.key === "bad" || st.key === "lost" || u && !has(v) || two.some(q => !has(q[1])) ? C.bad : st.held ? C.warn : C.mute, la);
    }
  }
  marks(p, C, it, m, now) { const a = this.alarm(it); if (!a) return; const [w, h] = this.size(it), card = !this.pipes(it), x = card ? it.x + w - 16 : it.x + w - 6, y = card ? it.y + 15 : it.y + 6; if (!card && m.pose(it).ring < 1) { const u = m.pose(it).ring, c = this.tint(C, a); p.stroke(Outline.oval(it.x + w / 2, it.y + h / 2, w * (0.42 + 0.42 * u), h * (0.42 + 0.42 * u)), veil(c, 0.85 * (1 - u)), 5 * (1 - u) + 1); } this.mark(p, C, x, y, a, m.less ? 0 : now, m.less); }
  tint(C, a) { return a.level === 1 ? C.bad : a.level === 2 ? C.warn : C.note; }
  band(it) { const n = this.e.doc.nodes.find(q => q.id === it.band); return n ? [num(n.set.lo), num(n.set.hi)] : [has(it.lo) ? num(it.lo) : -Infinity, has(it.hi) ? num(it.hi) : Infinity]; }
  // Colour, shape and a number together, so that it reads without colour too. Until someone accepts it, a ring swells and fades around it once a second, which is slow enough for everyone's eyes.
  mark(p, C, x, y, a, now, less) {
    const fill = this.tint(C, a); if (!a.seen) { const u = less ? 0.45 : 0.5 - 0.5 * Math.cos(now / 1000 * TAU); p.dot(x, y, 19 + 5 * u, veil(fill, 0.12 + 0.2 * u)); p.dot(x, y, 17, C.face, fill, 1.6 + 1.6 * u); }
    if (a.level === 1) p.rect(x - 11, y - 11, 22, 22, 3, fill, C.face, 1.6); else if (a.level === 2) p.poly([[x, y - 13], [x + 13, y + 10], [x - 13, y + 10]], fill, C.face, 1.6); else p.dot(x, y, 11, fill, C.face);
    p.text(x, y + (a.level === 2 ? 7 : 5), String(a.level), 13, 600, a.level === 2 ? "#1d2422" : "#ffffff", "middle");
  }
}

// A pipe's way as an outline with round corners, or beside it: aside is how far to its right.
function bend(r, aside) {
  const o = new Outline(), n = r.length, dirs = []; for (let k = 1; k < n; k++) { const dx = r[k][0] - r[k - 1][0], dy = r[k][1] - r[k - 1][1], l = Math.abs(dx) + Math.abs(dy) || 1; dirs.push([dx / l, dy / l, l]); }
  if (!dirs.length) return o.m(r[0][0], r[0][1]); const off = ([x, y], d) => [x - d[1] * aside, y + d[0] * aside]; o.m(...off(r[0], dirs[0]));
  for (let k = 1; k < n - 1; k++) {
    const a = dirs[k - 1], b = dirs[k], c = Math.min(13, a[2] / 2, b[2] / 2), [x, y] = r[k], p1 = off([x - a[0] * c, y - a[1] * c], a), p2 = off([x + b[0] * c, y + b[1] * c], b), q = 0.5523 * (c - (a[0] * b[1] - a[1] * b[0]) * aside);
    o.l(...p1).c(p1[0] + a[0] * q, p1[1] + a[1] * q, p2[0] - b[0] * q, p2[1] - b[1] * q, ...p2);
  }
  return o.l(...off(r[n - 1], dirs[n - 2]));
}
function pipeStill(p, C, S, q, b) {
  if (q.kind === "power") { p.stroke(b.mid, veil(BLACK, S.shadow * 0.6), 9); p.stroke(b.mid, S.dark.edge, 7); p.stroke(b.mid, S.dark.mid, 5); return; }
  p.push(1, 3); p.stroke(b.mid, veil(BLACK, S.shadow * 0.55), 17, null, 0, false); p.pop(); p.stroke(b.mid, S.edge, 17, null, 0, false); p.stroke(b.mid, S.lo, 14.6, null, 0, false); p.stroke(b.mid, S.mid, 12.6, null, 0, false); p.stroke(b.up, S.hi, 4.6, null, 0, false); p.stroke(b.mid, S.well, 9, null, 0, false); p.stroke(b.mid, C.pipe, 7.4, null, 0, false);
}
// What runs through a pipe. Its front moves along when the flow starts, and it fades when the flow stops.
function pipeFlow(p, C, S, q, b, f, m) {
  const lost = f.key === "lost"; if (lost) { p.stroke(b.mid, q.kind === "power" ? C.pipe : C.face, q.kind === "power" ? 2 : 3, [2, 9], 0, false); return; }
  if (f.fill <= 0 || f.tone <= 0) return; const L = b.long, len = L * f.fill, part = f.fill < 1 ? [len, L + 20] : null, from = f.dir < 0 ? L - len : 0, go = f.pace !== 0, quiet = f.tone * (1 - 0.5 * m.hush), k = f.phase; p.fade(f.tone);
  if (q.kind === "power") {
    p.stroke(b.mid, veil(C.power, 0.28), 8, part, from, false); p.stroke(b.mid, C.power, 3, part, from, false); if (go && !part) { const s = k * 2.2; p.stroke(b.mid, veil(S.lamp, 0.55 * quiet), 5, [20, 34], s, true); p.stroke(b.mid, veil(WHITE, 0.95 * quiet), 2.4, [9, 45], s + (f.pace > 0 ? -1 : 12), true); }
  } else {
    const c = C[q.kind] ?? C.water; p.stroke(b.mid, mix(c, BLACK, 0.2), 7.4, part, from, false); p.stroke(b.mid, c, 5.6, part, from, false); p.stroke(b.up, veil(WHITE, 0.3), 1.6, part, from, false);
    if (go && !part) {
      if (q.kind === "air") { p.stroke(b.mid, veil(WHITE, 0.95 * quiet), 4.6, [0.1, 19], k * 2.4, true); p.stroke(b.down, veil(WHITE, 0.7 * quiet), 2.6, [0.1, 13], k * 2.9, true); }
      else if (q.kind === "lime" || q.kind === "slurry") { const g = q.kind === "lime" ? mix(c, WHITE, 0.75) : mix(c, WHITE, 0.55), e = mix(c, BLACK, 0.45); p.stroke(b.up, veil(g, 0.9 * quiet), 2.4, [0.1, 11], k * 2, true); p.stroke(b.down, veil(e, 0.75 * quiet), 2.4, [0.1, 14], k * 1.7, true); p.stroke(b.mid, veil(g, 0.8 * quiet), 3, [0.1, 23], k * 1.85, true); }
      else { p.stroke(b.up, veil(WHITE, 0.55 * quiet), 1.6, [16, 12, 7, 17], k * 2.2, true); p.stroke(b.down, veil(WHITE, 0.38 * quiet), 1.5, [9, 21, 15, 11], k * 1.9, true); }
    }
  }
  // Arrows show which way it goes, also in a still picture. They stand on the pipe, come up as the water reaches them, and never move.
  if (f.key === "flow" || f.tone < 1) for (const [x, y, dx, dy, l, s] of legs(b.r)) if (l > 44) { const u = clamp((len - (f.dir < 0 ? L - s : s)) / 14, 0, 1); if (u <= 0) continue; const c = q.kind === "power" ? C.power : C[q.kind] ?? C.water; p.push(x, y, Math.atan2(dy, dx) + (f.dir < 0 ? Math.PI : 0), u); p.poly([[7, 0], [-5, -7.5], [-5, 7.5]], mix(c, WHITE, 0.78), mix(c, BLACK, 0.4), 1.2); p.pop(); }
  p.pop();
}
// The middle, direction and length of each straight piece, and how far along the pipe its middle is.
const legs = r => { let gone = 0; return r.slice(1).map((q, k) => { const a = r[k], dx = q[0] - a[0], dy = q[1] - a[1], l = Math.abs(dx) + Math.abs(dy); gone += l; return [(a[0] + q[0]) / 2, (a[1] + q[1]) / 2, dx, dy, l, gone - l / 2]; }); };
if (typeof module !== "undefined") module.exports = { PlantView, SIZE, regrow };
