// The plant view: equipment, pipes and gauges, tied to the same signals as the diagram. Mirrors src/Harmonia.Canvas/PlantView.cs.
const SIZE = { solar: [150, 92], inverter: [92, 76], battery: [108, 88], homes: [128, 92], shops: [118, 92], river: [150, 88], pump: [68, 68], blower: [68, 68], valve: [64, 56], vessel: [150, 126], tank: [160, 190], hopper: [96, 116], drain: [70, 40], taps: [118, 92], end: [152, 44], beacon: [56, 72], gauge: [190, 84], start: [178, 92], test: [206, 104], trend: [300, 176], meter: [96, 72], box: [120, 80] };
const MACHINES = ["pump", "blower", "valve", "homes", "shops", "beacon"];
class PlantView {
  constructor(engine) { this.set(engine); this.sel = null; this.pull = null; this.arrange = false; }
  set(engine) { this.e = engine; }
  get view() { return this.e.doc.view; }
  item(id) { return this.view.items.find(i => i.id === id); }
  own(it) { const n = it.type === "own" && this.e.doc.nodes.find(x => x.id === it.node); return n ? { n, d: this.e.cat[n.kind].own } : null; }
  shape(it) { return it.type === "own" ? this.own(it)?.d.shape ?? "box" : it.type; }
  size(it) { return SIZE[this.shape(it)] ?? SIZE.box; }
  side(it, s) { const [w, h] = this.size(it), t = this.shape(it), low = t === "tank" && s === "r" ? 0.82 : t === "tank" && s === "l" ? 0.3 : t === "valve" ? 0.62 : t === "vessel" && s === "b" ? 1 : 0.5; return s === "l" ? [it.x, it.y + h * low] : s === "r" ? [it.x + w, it.y + h * low] : s === "t" ? [it.x + w / 2, it.y] : [it.x + w / 2, it.y + h]; }
  val(ref) { if (!ref) return undefined; const [i, p] = ref.split("."); return this.e.out[i]?.[+p] ?? null; }
  unit(ref) { const [i, p] = ref.split("."); return this.e.doc.nodes.some(n => n.id === i) ? this.e.unit(i, +p) : { unit: "", digits: 1 }; }

  // What state a machine is in, in words. "on" is what it reports, "asked" is what the rules asked for.
  state(it) {
    const w = this.e.watch[it.id] ?? {}, t = this.shape(it), line = t === "homes" || t === "shops", own = this.own(it);
    if (own) { const j = own.d.reads.findIndex(r => r.type === "bit"), v = j < 0 ? undefined : this.e.out[own.n.id]?.[j]; return { on: v === 1, key: v === undefined ? "none" : v === null ? "lost" : v ? "on" : "off", text: v === undefined ? "" : v === null ? "No signal" : own.d.reads[j].label + ": " + (v ? "on" : "off") }; }
    if (!it.run && !it.cmd) return { on: true, key: "none", text: "" };
    const on = it.run ? w.ran === 1 : w.asked === 1; if (it.run && !has(w.ran)) return { on: false, key: "lost", text: "No signal" };
    if (w.bad) return { on, key: "bad", text: w.bad[0].toUpperCase() + w.bad.slice(1) };
    const held = it.cmd && !!this.e.st[it.cmd]?.held;
    return { on, key: on ? "on" : "off", held, text: held ? "Held off by hand" : t === "valve" ? (on ? "Open" : "Closed") : line ? (on ? "Power on" : "Power off") : t === "beacon" ? (on ? "Ringing" : "Quiet") : on ? "Running" : "Stopped" };
  }
  // Whether anything is known now about what stands at one end of a pipe.
  known(end) { const it = this.item(end.split(".")[0]); return !it || (!it.value || has(this.val(it.value))) && this.state(it).key !== "lost"; }
  flows(p) { return !p.flow.length ? this.known(p.a) && this.known(p.b) : p.flow.every(f => { const no = f[0] === "!", it = this.item(no ? f.slice(1) : f); if (!it) return false; const v = it.value && !it.run ? (this.val(it.value) ?? 0) > 0.05 : this.state(it).on; return no ? !v : v; }); }
  route(p) {
    const [i, s] = p.a.split("."), [j, r] = p.b.split("."), a = this.item(i), b = this.item(j); if (!a || !b) return null;
    const [x1, y1] = this.side(a, s), [x2, y2] = this.side(b, r), h1 = s === "l" || s === "r", h2 = r === "l" || r === "r", mx = Math.round((x1 + x2) / 2), my = Math.round((y1 + y2) / 2);
    if (h1 && h2 && Math.abs(y1 - y2) <= 5) return [[x1, y1], [x2, y1]];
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

  draw(p, C, now = 0) {
    for (const q of this.view.pipes) {
      const r = this.route(q); if (!r) continue; const f = this.flows(q), power = q.kind === "power", w = power ? 4 : 9;
      if (this.pipe === q) p.line(r, C.pick, w + 8); if (!power) p.line(r, C.steelDark, w + 3); p.line(r, f ? C[q.kind] : C.pipe, w); if (f) p.line(r, power ? C.ground : C.shine, power ? 1.6 : 3, 1);
    }
    for (const it of this.view.items) if (it.at) { const o = this.item(it.at); if (o) { const [w, h] = this.size(it), [ow] = this.size(o), up = it.y + h < o.y; p.line([[it.x + w / 2, up ? it.y + h : it.y], [clamp(it.x + w / 2, o.x + 8, o.x + ow - 8), up ? o.y : o.y + this.size(o)[1]]], C.mute, 1.2, 2); } }
    if (this.pull) p.line([this.pull.a, this.pull.b], C.pick, 4, 2);
    for (const it of this.view.items) this.symbol(p, C, it, now);
  }
  symbol(p, C, it, now) {
    const { x, y } = it, [w, h] = this.size(it), t = this.shape(it), st = this.state(it), on = st.on, v = this.val(it.value), a = this.alarm(it), card = ["gauge", "start", "test", "trend"].includes(it.type);
    const body = st.key === "lost" ? C.face : st.key === "none" ? C.steel : on ? C.run : C.stop, spin = on && MACHINES.includes(t) ? now / 160 : 0.5;
    if (this.sel === it.id) p.rect(x - 7, y - 7, w + 14, h + (card ? 14 : 48), 8, "none", C.pick, 3);
    if (card) { p.rect(x, y, w, h, 6, C.face, a ? C.bad : C.edge, a ? 2 : 1); p.text(x + 12, y + 20, fit(it.label, w - 50, 13), 13, 600, C.ink); }
    switch (t) {
      case "solar": {
        const u = clamp((v ?? 0) / 28, 0, 1); p.dot(x + w - 18, y + 14, 9 + 5 * u, u > 0.02 ? C.power : C.pipe, "none"); p.line([[x + 44, y + 74], [x + 44, y + h]], C.steelDark, 5); p.line([[x + 106, y + 74], [x + 106, y + h]], C.steelDark, 5);
        for (let r = 0; r < 2; r++) for (let c = 0; c < 4; c++) { const px = q => x + 26 - (r + q[1]) * 11 + (c + q[0]) * 29, py = q => y + 18 + (r + q[1]) * 29; p.poly([[0, 0], [1, 0], [1, 1], [0, 1]].map(q => [px(q), py(q)]), C.solar, C.shine, 1.4); } break;
      }
      case "inverter": p.rect(x, y, w, h, 5, C.steel, C.steelDark, 2); p.rect(x + 14, y + 12, w - 28, 34, 2, C.ground, "none", 0); if (has(v) || !it.value) p.line(Array.from({ length: 25 }, (_, k) => [x + 20 + k / 24 * (w - 40), y + 29 - 11 * Math.sin(k / 24 * Math.PI * 2 + (now / 300) % 6.283)]), C.power, 2.4); p.dot(x + 20, y + 60, 4, has(v) || !it.value ? C.run : C.stop, "none"); break;
      case "battery": { const u = clamp((v ?? 0) / 100, 0, 1), low = u < 0.35; p.rect(x + 18, y, 18, 10, 2, C.steelDark, "none", 0); p.rect(x + w - 36, y, 18, 10, 2, C.steelDark, "none", 0); p.rect(x, y + 8, w, h - 8, 5, C.ground, C.steelDark, 3); for (let k = 0; k < 5; k++) p.rect(x + 9 + k * (w - 14) / 5, y + 18, (w - 14) / 5 - 5, h - 28, 2, u * 5 > k + 0.25 ? (low ? C.warn : C.run) : C.pipe, "none", 0); break; }
      case "homes": for (let k = 0; k < 3; k++) { const q = x + 2 + k * 42; p.poly([[q, y + 46], [q + 20, y + 24 - (k === 1 ? 8 : 0)], [q + 40, y + 46]], C.roof, "none"); p.rect(q + 4, y + 45, 32, h - 46, 0, C.wall, C.steelDark, 1); p.rect(q + 9, y + 54, 9, 11, 0, on ? C.power : C.pipe, C.steelDark, 0.8); p.rect(q + 23, y + 62, 9, h - 63, 0, C.steelDark, "none", 0); } break;
      case "shops": p.rect(x + 6, y + 30, w - 12, h - 31, 0, C.wall, C.steelDark, 1); for (let k = 0; k < 6; k++) p.poly([[x + k * w / 6 + 3, y + 14], [x + (k + 1) * w / 6 - 2, y + 14], [x + (k + 1) * w / 6, y + 36], [x + k * w / 6, y + 36]], k % 2 ? C.wall : C.roof, C.steelDark, 0.8); p.rect(x + 16, y + 46, 46, 26, 0, on ? C.power : C.pipe, C.steelDark, 1); p.rect(x + 76, y + 46, 22, h - 47, 0, C.steelDark, "none", 0); break;
      case "river": p.rect(x, y, w, h, 8, C.water, "none", 0); for (let k = 0; k < 3; k++) p.line(Array.from({ length: 16 }, (_, q) => [x + 10 + q * (w - 20) / 15, y + 22 + k * 22 + 4 * Math.sin(q * 0.9 + k * 2 + now / 500)]), C.shine, 2.4); break;
      case "pump": case "blower": {
        const cx = x + w / 2, cy = y + 30; p.poly([[cx - 26, y + h], [cx - 14, y + 46], [cx + 14, y + 46], [cx + 26, y + h]], C.steelDark, "none"); p.line([[x, y + 34], [x + w, y + 34]], C.steelDark, 11); p.dot(cx, cy, 28, body, st.key === "bad" || st.key === "lost" ? C.bad : C.steelDark, 2.4);
        if (t === "pump") p.poly([[cx - 11, cy - 16], [cx + 18, cy], [cx - 11, cy + 16]], on ? C.shine : C.face, "none"); else for (let k = 0; k < 3; k++) { const q = spin + k * 2.094; p.poly([[cx, cy], [cx + 21 * Math.cos(q), cy + 21 * Math.sin(q)], [cx + 19 * Math.cos(q + 0.75), cy + 19 * Math.sin(q + 0.75)]], on ? C.shine : C.face, "none"); } break;
      }
      case "valve": { const cy = y + h * 0.62, m = x + w / 2; p.line([[m, cy], [m, y + 12]], C.steelDark, 4); p.rect(m - 16, y, 32, 15, 7, body, C.steelDark, 1.6); const e = st.key === "bad" || st.key === "lost" ? C.bad : C.steelDark; p.poly([[x + 2, cy - 17], [m, cy], [x + 2, cy + 17]], body, e, 2.2); p.poly([[x + w - 2, cy - 17], [m, cy], [x + w - 2, cy + 17]], body, e, 2.2); break; }
      case "vessel": p.rect(x + 14, y + h - 8, 12, 14, 0, C.steelDark, "none", 0); p.rect(x + w - 26, y + h - 8, 12, 14, 0, C.steelDark, "none", 0); p.rect(x, y, w, h, 20, C.steel, C.steelDark, 2.4); p.rect(x + 16, y + 18, w - 32, h - 36, 6, C.ground, C.steelDark, 1.2); [[C.water, 0, 0.34], [C.lime, 0.34, 0.3], [C.slurry, 0.64, 0.36]].forEach(([c, q, d]) => p.rect(x + 18, y + 20 + q * (h - 40), w - 36, d * (h - 40), 0, c, "none", 0)); p.rect(x + 5, y + 22, 5, h - 44, 2, C.shine, "none", 0); break;
      case "tank": {
        const u = clamp((v ?? 0) / 100, 0, 1), th = h - 34, top = y + 24, ly = top + th - 4 - (th - 8) * u; p.poly([[x, top + 4], [x + w * 0.2, y + 6], [x + w * 0.8, y + 6], [x + w, top + 4]], C.steel, C.steelDark, 2.4); p.rect(x, top, w, th + 8, 5, C.steel, C.steelDark, 2.4); p.rect(x + 16, top + 6, w - 32, th - 4, 3, C.ground, C.steelDark, 1.2); if (u > 0) p.rect(x + 18, ly, w - 36, top + th - ly, 2, it.slurry ? C.slurry : C.water, "none", 0); p.rect(x + 5, top + 8, 5, th - 8, 2, C.shine, "none", 0);
        const up = it.bubbles && this.item(it.bubbles) && this.state(this.item(it.bubbles)).on; if (up) for (let k = 0; k < 9; k++) { const q = ((now / 1800 + k * 0.37) % 1); p.dot(x + 28 + (k * 47) % (w - 56), top + th - 10 - q * (top + th - 20 - ly), 3 + (k % 3), C.shine, "none"); }
        if (it.stir) { const q = Math.cos(now / 260) * 30; p.rect(x + w / 2 - 13, y - 10, 26, 16, 3, C.run, C.steelDark, 1.4); p.line([[x + w / 2, y + 6], [x + w / 2, top + th - 24]], C.steelDark, 4); p.line([[x + w / 2 - q, top + th - 24], [x + w / 2 + q, top + th - 24]], C.steelDark, 7); }
        p.text(it.stir ? x + w * 0.73 : x + w / 2, top + th / 2 + 8, has(v) ? fmt(v, 0) + " %" : "No data", it.stir ? 16 : 24, 600, has(v) ? (u > 0.45 ? "#ffffff" : C.ink) : C.bad, "middle"); break;
      }
      case "hopper": p.poly([[x, y], [x + w, y], [x + w, y + h * 0.5], [x + w * 0.62, y + h], [x + w * 0.38, y + h], [x, y + h * 0.5]], C.steel, C.steelDark, 2.4); p.poly([[x + 9, y + 18], [x + w - 9, y + 18], [x + w - 9, y + h * 0.48], [x + w * 0.58, y + h - 8], [x + w * 0.42, y + h - 8], [x + 9, y + h * 0.48]], C.lime, "none"); break;
      case "drain": p.poly([[x, y + 10], [x + 40, y + 10], [x + 40, y + 30], [x, y + 30]], C.steel, C.steelDark, 2); for (let k = 0; k < 3; k++) p.line([[x + 46 + k * 8, y + 34 - k * 2], [x + 52 + k * 8, y + 40]], C.water, 2.4); break;
      case "taps": p.line([[x, y + 46], [x + 40, y + 46], [x + 40, y + 60]], C.steelDark, 9); p.rect(x + 30, y + 28, 20, 8, 3, C.steelDark, "none", 0); p.line([[x + 40, y + 32], [x + 40, y + 42]], C.steelDark, 5); p.poly([[x + 28, y + 70], [x + 54, y + 70], [x + 50, y + h], [x + 32, y + h]], C.water, C.steelDark, 1.6); p.poly([[x + 64, y + 48], [x + 90, y + 26], [x + 116, y + 48]], C.roof, "none"); p.rect(x + 69, y + 47, 42, h - 48, 0, C.wall, C.steelDark, 1); p.rect(x + 84, y + 62, 13, h - 63, 0, C.steelDark, "none", 0); break;
      case "end": p.poly([[x, y], [x + w - 22, y], [x + w, y + h / 2], [x + w - 22, y + h], [x, y + h]], C.face, C.steelDark, 1.6); p.text(x + (w - 14) / 2, y + h / 2 + 5, fit(it.label, w - 26, 13), 13, 600, C.ink, "middle"); break;
      case "beacon": p.rect(x + 8, y + h - 16, w - 16, 16, 2, C.steelDark, "none", 0); p.poly([[x + 13, y + h - 16], [x + 13, y + 26], [x + 20, y + 12], [x + w - 20, y + 12], [x + w - 13, y + 26], [x + w - 13, y + h - 16]], on ? (Math.floor(now / 450) % 2 ? C.warn : C.bad) : C.stop, C.steelDark, 2); break;
      case "meter": p.rect(x, y, w, h, 8, C.steel, C.steelDark, 2.4); p.rect(x + 12, y + 14, w - 24, 26, 2, C.ground, C.steelDark, 1.2); p.dot(x + w / 2, y + 55, 7, on ? C.run : C.stop, C.steelDark); break;
      case "box": p.rect(x, y, w, h, 6, C.steel, C.steelDark, 2.4); p.rect(x + 12, y + 12, w - 24, h - 24, 3, body, C.steelDark, 1.2); break;
      case "gauge": {
        const [lo, hi] = this.band(it), u = this.unit(it.value), min = num(it.min), max = num(it.max) || 1, X = q => x + 12 + clamp((q - min) / (max - min), 0, 1) * (w - 24), ok = has(v) && v >= lo && v <= hi;
        p.text(x + 12, y + 46, has(v) ? fmt(v, u.digits) : "No data", 20, 600, ok ? C.ink : C.bad); if (has(v)) p.text(x + 18 + wide(fmt(v, u.digits), 20), y + 46, u.unit, 13, 400, C.mute);
        p.rect(x + 12, y + 60, w - 24, 9, 2, C.pipe, "none", 0); p.rect(X(lo), y + 60, Math.max(2, X(hi) - X(lo)), 9, 0, C.good, "none", 0); if (has(v)) p.poly([[X(v), y + 62], [X(v) - 7, y + 76], [X(v) + 7, y + 76]], ok ? C.ink : C.bad, C.face, 1); break;
      }
      case "start": { const s = this.e.st[it.node] ?? {}; p.text(x + 12, y + 44, s.run ? "Running the plant" : this.e.inp[it.node]?.[0] === 1 ? "Ready to start" : "Not ready yet", 14, 400, C.mute); break; }
      case "test": { const o = this.e.out[it.node] ?? [], s = this.e.st[it.node] ?? {}, [lo, hi] = this.band(it), u = this.unit(it.node + ".0"), ok = has(o[0]) && o[0] >= lo && o[0] <= hi; p.text(x + 12, y + 44, has(o[0]) ? (fmt(o[0], u.digits) + " " + u.unit) : "No test yet", 18, 600, ok ? C.ink : C.bad); p.text(x + 12, y + 61, o[1] === 1 ? "Next in " + Scene.span(s.due) : "No test in date", 12, 400, o[1] === 1 ? C.mute : C.warn); break; }
      case "trend": { const n = this.e.all[it.node]; if (n) this.plotter.plot(p, C, n, this.e.st[n.id] ?? {}, x + 40, y + 34, w - 54, h - 72); break; }
    }
    const b = this.button(it); if (b) { p.rect(b.x, b.y, b.w, b.h, 4, b.dim ? C.ground : C.btn, C.edge, 1); p.text(b.x + b.w / 2, b.y + 17, b.label, 13, 600, b.dim ? C.mute : C.ink, "middle"); }
    if (!card && t !== "end") {
      const below = this.view.pipes.some(q => q.a === it.id + ".b" || q.b === it.id + ".b"), lx = below ? x + w / 2 + 14 : x + w / 2, la = below ? "start" : "middle"; // step aside for a pipe that leaves below
      p.text(lx, y + h + 18, it.label, 13, 600, C.ink, la); const own = this.own(it), u = it.value && t !== "tank" ? this.unit(it.value) : null;
      const say = own ? own.d.reads.filter(r => r.type === "num").slice(0, 2).map(r => { const z = this.e.out[own.n.id]?.[own.d.reads.indexOf(r)]; return r.label + " " + (has(z) ? fmt(z, r.digits) + " " + (r.unit || "") : "no data"); }).join(", ") || st.text : u ? (has(v) ? fmt(v, u.digits) + " " + u.unit : "No data") : t === "tank" ? "" : st.text;
      p.text(lx, y + h + 34, say, 12, 400, st.key === "bad" || st.key === "lost" || u && !has(v) ? C.bad : st.held ? C.warn : C.mute, la);
    }
    if (a) this.mark(p, C, card ? x + w - 16 : x + w - 4, card ? y + 15 : y + 2, a, now);
    if (this.arrange && this.pipes(it)) for (const s of "lrtb") { const [q, r] = this.side(it, s); p.dot(q, r, 5, C.face, C.pick); }
  }
  band(it) { const n = this.e.doc.nodes.find(q => q.id === it.band); return n ? [num(n.set.lo), num(n.set.hi)] : [has(it.lo) ? num(it.lo) : -Infinity, has(it.hi) ? num(it.hi) : Infinity]; }
  // Colour, shape and a number together, so that it reads without colour too. It blinks until someone accepts it.
  mark(p, C, x, y, a, now) {
    const fill = a.level === 1 ? C.bad : a.level === 2 ? C.warn : C.note; if (!a.seen && Math.floor(now / 500) % 2) p.dot(x, y, 17, C.face, fill, 2.4);
    if (a.level === 1) p.rect(x - 11, y - 11, 22, 22, 2, fill, C.face, 1.6); else if (a.level === 2) p.poly([[x, y - 13], [x + 13, y + 10], [x - 13, y + 10]], fill, C.face, 1.6); else p.dot(x, y, 11, fill, C.face);
    p.text(x, y + (a.level === 2 ? 7 : 5), String(a.level), 13, 600, a.level === 2 ? "#1d2422" : "#ffffff", "middle");
  }
}
if (typeof module !== "undefined") module.exports = { PlantView };
