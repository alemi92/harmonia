// Draws the diagram and answers "what is under the pointer". Mirrors src/Harmonia.Canvas/Scene.cs.
// Everything goes through a painter with a handful of calls, so the same picture comes out here and in Avalonia.
const HEAD = 26, ROW = 22, P0 = HEAD + 17;
const inPort = (n, i) => [n.x, n.y + P0 + i * ROW], outPort = (n, i, k) => [n.x + k.w, n.y + P0 + i * ROW];
const fmt = (v, d) => (has(v) ? v.toFixed(clamp(num(d), 0, 4)) : "No data");
const clock = t => { const m = (Math.floor(t / 60) % 1440 + 1440) % 1440; return String(Math.floor(m / 60)).padStart(2, "0") + ":" + String(m % 60).padStart(2, "0"); };
const fit = (s, w, size) => { const k = Math.floor(w / (size * 0.52)); return s.length > k ? s.slice(0, Math.max(1, k - 1)) + "…" : s; };

// Rough text width, close enough to set a unit after its number.
const wide = (s, size) => { let w = 0; for (const c of s) w += c === "." || c === "," ? 0.29 : c === "-" ? 0.46 : 0.63; return w * size; };

const spanOf = s => { const m = Math.max(0, Math.round((s || 0) / 60)); return m >= 60 ? Math.floor(m / 60) + " h " + (m % 60) + " min" : m + " min"; };

class Scene {
  static span(s) { return spanOf(s); }
  constructor(engine) { this.set(engine); this.sel = null; this.wire = null; this.pull = null; this.group = new Set(); }
  // Parts with many inputs show the wired ones and one spare.
  grows(n) { return n.kind === "all" || n.kind === "any" || n.kind === "alarm"; }
  rows(n) { const k = this.kind(n); if (!this.grows(n)) return k.in.length; let last = -1; (this.e.src[n.id] || []).forEach((s, i) => { if (s) last = i; }); return clamp(last + 2, 2, k.in.length); }
  tall(n) { return this.grows(n) ? P0 + this.rows(n) * ROW + (n.kind === "alarm" ? 18 : -2) : this.kind(n).h; }
  set(engine) { this.e = engine; }
  node(id) { return this.e.doc.nodes.find(n => n.id === id); }
  kind(n) { return this.e.cat[n.kind]; }
  // The unit and decimals of whatever feeds an input, so that plots and screens can label it.
  source(n, i) { const s = this.e.src[n.id]?.[i]; if (!s) return null; const m = this.node(s[0]), o = this.kind(m).out[s[1]]; const u = this.e.unit(m.id, s[1]), k = this.kind(m); return { title: k.own ? m.title + ", " + o[0] : k.part && k.out.length > 1 ? o[0] : m.title, type: o[1], unit: o[1] === "num" ? u.unit : "", digits: u.digits, node: m }; }
  button(n) {
    const k = this.kind(n), s = this.e.st[n.id] || {}, b = (label, w = 92, y = n.y + this.tall(n) - 32) => ({ x: n.x + 12, y, w, h: 24, label });
    if (n.kind === "entry") return b(num(n.set.auto) ? "Miss the tests" : "Test now", 104);
    if (n.kind === "start") return b(s.run ? "Stop" : "Start", 74);
    if (n.kind === "toggle") return b(num(n.set.on) ? "Turn off" : "Turn on", 74, n.y + this.tall(n) - 34);
    if (n.kind === "dose" && s.fault) return b("Try again", 80);
    if (n.kind === "screen") return { x: n.x + k.w - 92, y: n.y + 2, w: 86, h: 22, label: "Open full size" };
    return null;
  }
  track(n) { const k = this.kind(n); return { x: n.x + 14, y: n.y + this.tall(n) - 22, w: k.w - 28 }; }

  bounds() { let a = 1e9, b = 1e9, c = -1e9, d = -1e9; for (const n of this.e.doc.nodes) { const k = this.kind(n); a = Math.min(a, n.x); b = Math.min(b, n.y); c = Math.max(c, n.x + k.w); d = Math.max(d, n.y + this.tall(n)); } return a > c ? [0, 0, 100, 100] : [a, b, c, d]; }

  hit(x, y) {
    const ns = this.e.doc.nodes;
    for (let q = ns.length - 1; q >= 0; q--) {
      const n = ns[q], k = this.kind(n), near = ([a, b]) => Math.hypot(a - x, b - y) < 11;
      for (let i = 0; i < k.out.length; i++) if (near(outPort(n, i, k))) return { what: "out", n, i };
      for (let i = 0; i < this.rows(n); i++) if (near(inPort(n, i))) return { what: "in", n, i };
      if (x < n.x || y < n.y || x > n.x + k.w || y > n.y + this.tall(n)) continue;
      const b = this.button(n); if (b && x >= b.x && x <= b.x + b.w && y >= b.y && y <= b.y + b.h) return { what: "button", n };
      if (n.kind === "number") { const t = this.track(n); if (y > t.y - 12) return { what: "slide", n }; }
      return { what: "node", n };
    }
    for (const w of this.e.doc.wires) { const c = this.curve(w); if (!c) continue; for (let u = 0; u <= 1; u += 0.04) { const [px, py] = this.at(c, u); if (Math.hypot(px - x, py - y) < 7) return { what: "wire", w }; } }
    return null;
  }
  curve([a, b]) { const [i, p] = a.split("."), [j, q] = b.split("."), m = this.node(i), n = this.node(j); if (!m || !n) return null; return this.bend(outPort(m, +p, this.kind(m)), inPort(n, +q)); }
  bend([x1, y1], [x2, y2]) { const d = clamp(Math.abs(x2 - x1) * 0.5, 30, 160); return [x1, y1, x1 + d, y1, x2 - d, y2, x2, y2]; }
  at(c, u) { const v = 1 - u, f = i => v ** 3 * c[i] + 3 * v * v * u * c[i + 2] + 3 * v * u * u * c[i + 4] + u ** 3 * c[i + 6]; return [f(0), f(1)]; }

  draw(p, C) {
    const e = this.e;
    // Wires that only feed a screen go first and stay faint, unless that screen or its source is picked.
    for (const pass of [0, 1]) for (const w of e.doc.wires) {
      const c = this.curve(w); if (!c) continue;
      const [i, k] = w[0].split("."), v = e.out[i]?.[+k], isBit = this.kind(this.node(i)).out[+k][1] === "bit", s = this.wire === w, to = this.node(w[1].split(".")[0]);
      const quiet = this.kind(to).group === "Screens" && this.sel !== to.id && this.sel !== i && !s; if (quiet === !!pass) continue;
      if (s) p.curve(c, C.pick, 7, 0);
      if (quiet) p.curve(c, C.off, 1.3, 0); else if (!has(v)) p.curve(c, C.bad, 2, 2); else if (isBit) p.curve(c, v ? C.on : C.idle, v ? 3 : 1.8, v ? 1 : 0); else p.curve(c, C.num, 2, 0);
    }
    if (this.pull) p.curve(this.pull.from === "out" ? this.bend(this.pull.a, this.pull.b) : this.bend(this.pull.b, this.pull.a), C.pick, 3, 2);
    for (const n of e.doc.nodes) this.box(p, C, n);
  }

  box(p, C, n) {
    const k = this.kind(n), kh = this.tall(n), e = this.e, ins = e.inp[n.id] || [], out = e.out[n.id] || [], s = e.st[n.id] || {}, g = n.set, x = n.x, y = n.y, ring = n.kind === "alarm" && out[0] === 1;
    if (this.sel === n.id || this.group.has(n.id)) p.rect(x - 4, y - 4, k.w + 8, kh + 8, 9, "none", C.pick, 3);
    p.rect(x, y, k.w, kh, 6, ring ? C.badSoft : C.face, ring ? C.bad : C.edge, ring ? 2 : 1);
    p.head(x, y, k.w, HEAD, 6, ring ? C.bad : C[k.group]);
    p.text(x + 10, y + 18, fit(n.title, k.w - (n.kind === "screen" ? 112 : 20), 13), 13, 600, C.onHead);
    k.in.forEach(([label, type], i) => {
      if (i >= this.rows(n)) return;
      const [px, py] = inPort(n, i), w = e.src[n.id]?.[i], src = w && this.source(n, i);
      if (k.group !== "Screens" || n.kind === "lamp" || n.kind === "tank") p.text(px + 10, py + 4, n.kind === "all" || n.kind === "any" || n.kind === "alarm" ? (src ? fit(src.title, k.w - 62, 12) : "") : k.part ? fit(label, partRoom(k, i)[0], 12) : label, 12, 400, w ? C.ink : C.mute);
      p.dot(px, py, 4.5, w ? (type === "bit" || src.type === "bit" ? (ins[i] === 1 ? C.on : has(ins[i]) ? C.face : C.bad) : has(ins[i]) ? C.num : C.bad) : C.face, w ? C.wireEdge : C.edge);
    });
    k.out.forEach(([label, type], i) => {
      const [px, py] = outPort(n, i, k), v = out[i];
      if (k.own) { const r = k.own.reads[i]; p.text(px - 10, py + 4, fit(label + ": " + (!has(v) ? "no data" : type === "bit" ? (v ? "on" : "off") : (fmt(v, r.digits) + " " + (r.unit || "")).trim()), k.in.length ? 118 : 184, 12), 12, 400, has(v) ? C.ink : C.bad, "end"); }
      else if (k.out.length > 1 || type === "bit") p.text(px - 10, py + 4, k.part ? fit(label, partRoom(k, i)[1], 12) : label, 12, 400, C.ink, "end");
      p.dot(px, py, 4.5, !has(v) ? C.bad : type === "bit" ? (v ? C.on : C.face) : C.num, C.wireEdge);
    });
    const big = (v, unit, d, yy, size = 26) => { if (!has(v)) { p.text(x + 12, yy, "No data", 18, 600, C.bad); return; } const t = fmt(v, d); p.text(x + 12, yy, t, size, 600, C.ink); p.text(x + 17 + wide(t, size), yy, unit || "", 13, 400, C.mute); };
    const small = (t, yy, c = C.mute) => p.text(x + 12, yy, fit(t, k.w - 24, 12), 12, 400, c);
    switch (n.kind) {
      case "reading": big(out[0], g.unit, g.digits, y + 60); small("Channel " + g.channel, y + 81); break;
      case "entry": {
        big(out[0], g.unit, g.digits, y + 56, 22); const late = out[2] === 1, h = e.t / 3600 % 24, shift = h >= num(g.from) && h < num(g.to);
        small(late ? (shift ? "Test is late" : "Off shift, no test in date") : "Next test in " + this.span(s.due), y + 92, late && shift ? C.bad : C.mute); break;
      }
      case "number": { p.text(x + 12, y + 48, fmt(num(g.value), g.digits) + " " + (g.unit || ""), 16, 600, C.ink); const t = this.track(n), u = clamp((num(g.value) - num(g.min)) / (num(g.max) - num(g.min) || 1), 0, 1); p.rect(t.x, t.y, t.w, 4, 2, C.off, "none", 0); p.dot(t.x + t.w * u, t.y + 2, 7, C.pick, C.face); break; }
      case "alarms": { const k = e.standing(n).length; small(k ? k + (k === 1 ? " alarm stands" : " alarms stand") : "Quiet", y + 86, k ? C.bad : C.mute); break; }
      case "range": small("From " + g.lo + " to " + g.hi, y + 86); break;
      case "switch": small(num(g.on) <= num(g.off) ? "On below " + g.on + ", off above " + g.off : "On above " + g.on + ", off below " + g.off, y + 74); break;
      case "dose": small(s.say || "", y + (s.fault ? 88 : 98), s.fault ? C.bad : C.mute); break;
      case "hold": small("At least " + g.min + " min each way", y + 71); break;
      case "maths": p.text(x + 12, y + 86, has(out[0]) ? "a " + g.op + " b = " + fmt(out[0], g.digits) + " " + (g.unit || "") : "No data", 12, 400, has(out[0]) ? C.mute : C.bad); break;
      case "start": small(s.run ? "Running" : ins[0] === 1 ? "Ready, press Start" : "Can't start yet", y + 68); break;
      case "command": p.text(x + 78, y + 47, s.held ? "Held off" : s.sent === 1 ? "On" : s.sent === 0 ? "Off" : "Not wired", 18, 600, s.held ? C.bad : s.sent === 1 ? C.on : C.mute); small("Channel " + g.channel + " · " + (s.n || 0) + (s.n === 1 ? " change" : " changes"), y + 81); break;
      case "alarm": small(ring ? s.why[0] || "" : "Quiet", y + kh - 10, ring ? C.bad : C.mute); break;
      case "lamp": p.dot(x + k.w - 34, y + 54, 13, ins[0] === 1 ? C.on : C.off, C.edge); break;
      case "tank": {
        const tx = x + 48, ty = y + 78, tw = k.w - 64, th = 104, u = clamp((ins[0] ?? 0) / 100, 0, 1);
        p.rect(tx, ty, tw, th, 4, C.ground, C.edge, 1.5); if (u > 0) p.rect(tx + 2, ty + th - (th - 3) * u - 1, tw - 4, (th - 3) * u, 2, C.water, "none", 0);
        if (ins[1] === 1) p.line([[tx + 14, ty - 8], [tx + 14, ty + th - (th - 3) * u]], C.water, 4);
        p.text(tx + tw / 2, y + 201, has(ins[0]) ? ins[0].toFixed(0) + " %" : "No data", 13, 600, has(ins[0]) ? C.ink : C.bad, "middle"); break;
      }
      case "plot": this.plot(p, C, n, s, x + 44, y + 36, k.w - 58, kh - 74); break;
      case "screen": this.tiles(p, C, n, s, ins, x + 14, y + 36, k.w - 24, kh - 44); break;
    }
    const b = this.button(n); if (b) { p.rect(b.x, b.y, b.w, b.h, 4, n.kind === "screen" ? C.headBtn : C.btn, n.kind === "screen" ? "none" : C.edge, 1); p.text(b.x + b.w / 2, b.y + b.h / 2 + 4, b.label, 12, 600, n.kind === "screen" ? C.onHead : C.ink, "middle"); }
  }
  span(s) { return spanOf(s); }

  // Lines for readings, a band along the bottom for on and off.
  plot(p, C, n, s, x, y, w, h) {
    const g = n.set, H = s.h || [], src = [0, 1, 2].map(i => this.source(n, i)), T = num(g.hours) * 3600, t1 = this.e.t, t0 = t1 - T;
    const nums = src.map((q, i) => (q && q.type === "num" ? i : -1)).filter(i => i >= 0), bits = src.map((q, i) => (q && q.type === "bit" ? i : -1)).filter(i => i >= 0);
    const band = bits.length * 12, ph = h - band; let lo = Infinity, hi = -Infinity;
    for (const r of H) for (const i of nums) if (has(r[i + 1])) { lo = Math.min(lo, r[i + 1]); hi = Math.max(hi, r[i + 1]); }
    const none = lo > hi; if (none) { lo = 0; hi = 1; } const pad = (hi - lo || 1) * 0.08; lo = g.min === "" ? lo - pad : none ? num(g.min) : Math.min(num(g.min), lo); hi = g.max === "" ? hi + pad : none ? num(g.max) : Math.max(num(g.max), hi); // the scale stretches rather than hide a reading
    if (hi <= lo) hi = lo + 1;
    const X = t => x + (t - t0) / T * w, Y = v => y + ph - (clamp(v, lo, hi) - lo) / (hi - lo) * ph, dg = hi - lo < 3 ? 1 : 0;
    p.rect(x, y, w, h, 0, C.ground, "none", 0);
    for (let q = 0; q <= 2; q++) { const v = lo + (hi - lo) * q / 2, yy = Y(v); p.line([[x, yy], [x + w, yy]], C.grid, 1); p.text(x - 6, yy + 4, v.toFixed(dg), 11, 400, C.mute, "end"); }
    const colours = [C.l1, C.l2, C.l3];
    for (const i of nums) { let run = []; const flush = () => { if (run.length > 1) p.line(run, colours[i], 2); run = []; }; for (const r of H) { if (r[0] < t0) continue; if (has(r[i + 1])) run.push([X(r[0]), Y(r[i + 1])]); else flush(); } flush(); }
    bits.forEach((i, j) => { const by = y + ph + j * 12 + 3; let from = null; for (const r of H) { if (r[0] < t0) continue; const on = r[i + 1] === 1; if (on && from === null) from = r[0]; if (!on && from !== null) { p.rect(X(from), by, Math.max(1.5, X(r[0]) - X(from)), 8, 0, C.on, "none", 0); from = null; } } if (from !== null) p.rect(X(from), by, Math.max(1.5, X(t1) - X(from)), 8, 0, C.on, "none", 0); });
    p.text(x, y + h + 14, clock(t0), 11, 400, C.mute); p.text(x + w, y + h + 14, clock(t1), 11, 400, C.mute, "end");
    let lx = x; const row = [...nums, ...bits]; row.forEach(i => { const q = src[i], tw = w * (q.title.length + 4) / row.reduce((t, k) => t + src[k].title.length + 4, 0); p.rect(lx, y + h + 21, 12, 4, 0, q.type === "bit" ? C.on : colours[i], "none", 0); p.text(lx + 17, y + h + 27, fit(q.title, tw - 24, 12), 12, 400, C.ink); lx += tw; });
    if (!row.length) p.text(x + w / 2, y + h / 2, "Wire a reading in on the left", 13, 400, C.mute, "middle");
  }
  tiles(p, C, n, s, ins, x, y, w, h) {
    const cw = (w - 8) / 2, ch = (h - 12) / 4;
    for (let i = 0; i < 8; i++) {
      const q = this.source(n, i), tx = x + (i % 2) * (cw + 8), ty = y + Math.floor(i / 2) * (ch + 4), v = ins[i];
      p.rect(tx, ty, cw, ch, 3, C.ground, "none", 0); if (!q) continue;
      p.text(tx + 8, ty + 16, fit(q.title, cw - 16, 12), 12, 400, C.mute);
      if (!has(v)) p.text(tx + 8, ty + 38, "No data", 16, 600, C.bad); else if (q.type === "bit") { p.dot(tx + 15, ty + 33, 6, v ? C.on : C.off, C.edge); p.text(tx + 28, ty + 38, v ? "On" : "Off", 16, 600, C.ink); }
      else { p.text(tx + 8, ty + 39, fmt(v, q.digits) + " " + q.unit, 17, 600, C.ink); this.spark(p, C.l1, s.h || [], i, tx + cw - 74, ty + 20, 66, 20); }
    }
  }
  spark(p, colour, H, i, x, y, w, h) {
    let lo = Infinity, hi = -Infinity; for (const r of H) if (has(r[i + 1])) { lo = Math.min(lo, r[i + 1]); hi = Math.max(hi, r[i + 1]); } if (lo > hi) return; const d = hi - lo || 1;
    let run = []; H.forEach((r, j) => { if (has(r[i + 1])) run.push([x + j / 240 * w, y + h - (r[i + 1] - lo) / d * h]); else { if (run.length > 1) p.line(run, colour, 1.5); run = []; } }); if (run.length > 1) p.line(run, colour, 1.5);
  }
}

// Paints as SVG text.
class SvgPainter {
  constructor() { this.o = []; }
  static esc(s) { return String(s).replace(/[&<>"']/g, c => "&#" + c.charCodeAt(0) + ";"); }
  rect(x, y, w, h, r, fill, stroke, sw) { this.o.push(`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${fill}"${stroke === "none" ? "" : ` stroke="${stroke}" stroke-width="${sw}"`}/>`); }
  head(x, y, w, h, r, fill) { this.o.push(`<path d="M${x} ${y + h}V${y + r}a${r} ${r} 0 0 1 ${r} ${-r}H${x + w - r}a${r} ${r} 0 0 1 ${r} ${r}V${y + h}z" fill="${fill}"/>`); }
  text(x, y, s, size, weight, fill, anchor = "start") { this.o.push(`<text x="${x}" y="${y}" font-size="${size}" font-weight="${weight}" fill="${fill}" text-anchor="${anchor}">${SvgPainter.esc(s)}</text>`); }
  dot(x, y, r, fill, stroke, sw = 1.4) { this.o.push(`<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r.toFixed(1)}" fill="${fill}"${stroke === "none" ? "" : ` stroke="${stroke}" stroke-width="${sw}"`}/>`); }
  line(pts, stroke, w, style = 0) { this.o.push(`<polyline points="${pts.map(q => q[0].toFixed(1) + "," + q[1].toFixed(1)).join(" ")}" fill="none" stroke="${stroke}" stroke-width="${w}" stroke-linejoin="round" stroke-linecap="${style ? "butt" : "round"}"${style === 2 ? ' stroke-dasharray="3 5"' : style === 1 ? ' class="flow"' : ""}/>`); }
  curve(c, stroke, w, style) { this.o.push(`<path d="M${c[0]} ${c[1]}C${c[2]} ${c[3]} ${c[4]} ${c[5]} ${c[6]} ${c[7]}" fill="none" stroke="${stroke}" stroke-width="${w}"${style === 2 ? ' stroke-dasharray="6 5"' : style === 1 ? ' class="live"' : ""}/>`); }
  poly(pts, fill, stroke, sw = 1) { this.o.push(`<polygon points="${pts.map(q => q[0].toFixed(1) + "," + q[1].toFixed(1)).join(" ")}" fill="${fill}"${stroke === "none" ? "" : ` stroke="${stroke}" stroke-width="${sw}" stroke-linejoin="round"`}/>`); }
  toString() { return this.o.join(""); }
}
if (typeof module !== "undefined") module.exports = { Scene, SvgPainter, fmt, fit, wide, clock };
