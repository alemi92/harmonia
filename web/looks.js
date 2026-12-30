// How equipment looks. Mirrors src/Harmonia.Canvas/Looks.cs, call for call: tests/expected/drawing.txt holds both to the same picture.
// Each symbol comes in two layers. "still" never moves, so it's painted once and kept. "live" is painted again whenever something in it moves.
const TAU = Math.PI * 2, BLACK = "#0b1216", WHITE = "#ffffff";
// Colours worked out from the palette: light from the upper left, on metal, glass, water and paint.
const skins = new Map();
// Grain for sand and gravel: numbers from 0 to 1 that look random and are the same every time, in both programs.
const GRAIN = (() => { const g = []; let s = 20261230; for (let i = 0; i < 400; i++) { s = s * 48271 % 2147483647; g.push(s / 2147483647); } return g; })();
function skin(C) {
  const key = C.steel + C.water + C.run + C.bg; let S = skins.get(key); if (S) return S; const d = C.dark, k = C.calm;
  const metal = c => ({ hi: mix(c, WHITE, d ? 0.34 : 0.62), mid: c, lo: mix(c, BLACK, d ? 0.42 : 0.3), edge: mix(c, BLACK, d ? 0.62 : 0.55) });
  S = { ...metal(C.steel), dark: metal(mix(C.steel, BLACK, d ? 0.28 : 0.46)), shadow: d ? 0.5 : 0.24, gleam: d ? 0.3 : 0.55, well: mix(C.steel, BLACK, d ? 0.62 : 0.66), back: mix(C.steel, BLACK, d ? 0.42 : 0.2), water: metal(C.water), top: mix(C.water, WHITE, d ? 0.22 : 0.34), deep: mix(C.water, BLACK, 0.28), murk: mix(C.water, C.slurry, 0.34),
    sand: mix(C.lime, C.slurry, 0.22), gravel: mix(C.steelDark, C.slurry, 0.25), cell: metal(C.solar), lamp: k ? mix(C.run, WHITE, 0.4) : mix(C.power, WHITE, 0.45), glow: k ? C.run : C.power, fluid: d ? mix(C.water, BLACK, 0.2) : C.water, wood: mix(C.slurry, BLACK, 0.35), leaf: k ? mix(C.steel, BLACK, 0.12) : mix(C.run, C.slurry, 0.45), paint: c => metal(c) };
  skins.set(key, S); return S;
}
// Metal that is round like a pipe, lying down or standing up.
const lying = (m, y0, y1) => along(0, y0, 0, y1, [0, mix(m.mid, m.lo, 0.35)], [0.22, m.hi], [0.5, m.mid], [1, m.lo]), standing = (m, x0, x1) => along(x0, 0, x1, 0, [0, mix(m.mid, m.lo, 0.5)], [0.2, m.hi], [0.5, m.mid], [1, m.lo]);
const both = (p, o, paint, edge, w = 1.2) => { p.fill(o, paint); p.stroke(o, edge, w); };
const shadow = (p, S, x, y, r, flat = 0.15) => { p.push(x, y, 0, 1, flat); p.fill(Outline.oval(0, 0, r), around(0, 0, r, [0, veil(BLACK, S.shadow)], [0.55, veil(BLACK, S.shadow * 0.55)], [1, veil(BLACK, 0)])); p.pop(); };
// The ring at the end of a pipe, where it's bolted on. x, y is its middle.
const flange = (p, S, x, y, tall = 26, wide = 7) => both(p, Outline.box(x - wide / 2, y - tall / 2, wide, tall, 2), lying(S, y - tall / 2, y + tall / 2), S.edge, 1);
const pipeEnd = (p, S, x, y, w, tall = 18) => both(p, Outline.box(x, y - tall / 2, w, tall), lying(S, y - tall / 2, y + tall / 2), S.edge, 1);
const bolts = (p, S, x, y, r, n, size = 1.9, turn = 0) => { for (let i = 0; i < n; i++) { const a = turn + i / n * TAU, bx = x + r * Math.cos(a), by = y + r * Math.sin(a); p.dot(bx, by, size, S.lo); p.dot(bx - 0.4, by - 0.5, size * 0.6, S.hi); } };
// A small lamp. What it says: on, off, bad, lost, or asked (it should run, and hasn't said that it does).
function lamp(p, C, S, x, y, r, says) {
  const c = says === "on" ? C.run : says === "bad" ? C.bad : C.stop; if (says === "on" || says === "bad") p.dot(x, y, r * 2.1, around(x, y, r * 2.1, [0, veil(c, 0.42)], [1, veil(c, 0)]));
  p.dot(x, y, r, says === "lost" || says === "asked" ? C.face : around(x - r * 0.3, y - r * 0.4, r * 1.5, [0, mix(c, WHITE, 0.6)], [0.6, c], [1, mix(c, BLACK, 0.25)]), says === "asked" ? C.run : says === "lost" ? C.bad : S.edge, says === "asked" || says === "lost" ? 1.8 : 1);
}
const says = o => (o.st.key === "bad" || o.st.key === "lost" ? o.st.key : o.st.on ? "on" : o.asked && !o.st.held ? "asked" : "off");
// The colour of the part that works, from standing still to running.
const working = (C, o) => mix(C.stop, C.run, o.q.glow), rim = (C, S, o) => (o.st.key === "bad" || o.st.key === "lost" ? C.bad : S.edge);
const unknown = (p, C, x, y, size = 20) => p.text(x, y + size * 0.36, "?", size, 700, C.bad, "middle");

const LOOKS = {
  river: {
    still(p, C, S) {
      const bed = Outline.box(0, 0, 170, 104, 12); both(p, bed, along(0, 0, 0, 104, [0, S.top], [0.35, C.water], [1, S.deep]), mix(C.water, BLACK, 0.45), 1.4); p.clip(bed);
      p.fill(new Outline().m(0, 0).l(170, 0).l(170, 12).c(130, 20, 96, 8, 60, 15).c(34, 20, 14, 14, 0, 18).z(), along(0, 0, 0, 20, [0, S.leaf], [1, mix(S.leaf, BLACK, 0.3)])); p.fill(new Outline().m(0, 104).l(170, 104).l(170, 92).c(120, 86, 70, 98, 0, 88).z(), along(0, 86, 0, 104, [0, mix(S.sand, BLACK, 0.12)], [1, mix(S.sand, BLACK, 0.38)]));
      p.pop(); pipeEnd(p, S, 132, 52, 38); both(p, Outline.box(112, 34, 24, 36, 4), standing(S.dark, 112, 136), S.edge); for (let i = 0; i < 4; i++) p.line([[115, 40 + i * 8], [133, 40 + i * 8]], S.edge, 2); flange(p, S, 166, 52);
    },
    live(p, C, S, o) {
      p.clip(new Outline().m(0, 18).c(14, 14, 34, 20, 60, 15).c(96, 8, 130, 20, 170, 12).l(170, 92).c(120, 86, 70, 98, 0, 88).z());
      for (let k = 0; k < 5; k++) { const y = 28 + k * 13, w = 30 + k * 7, move = (o.q.wave * (22 + k * 5) + k * 41) % 90, ring = new Outline(); for (let i = -1; i < 3; i++) { const x = i * 90 + move - 20; ring.m(x, y).c(x + w * 0.3, y - 4, x + w * 0.35, y + 4, x + w * 0.62, y).c(x + w * 0.8, y - 3, x + w * 0.9, y + 2, x + w, y); } p.stroke(ring, veil(WHITE, C.calm ? 0.22 : 0.42), 1.8); }
      p.pop(); both(p, Outline.box(112, 34, 24, 36, 4), standing(S.dark, 112, 136), S.edge); for (let i = 0; i < 4; i++) p.line([[115, 40 + i * 8], [133, 40 + i * 8]], S.edge, 2);
      if (o.q.swell > 0) for (let i = 0; i < 5; i++) { const u = (o.q.wave * 0.9 + i * 0.21) % 1, a = Math.sin(u * Math.PI) * 0.7 * o.q.swell; p.dot(88 + u * 24, 40 + (i * 17) % 27 + (0.5 - Math.abs(0.5 - u)) * (i % 2 ? 5 : -5), 1.7, veil(WHITE, a)); }
    }
  },
  pump: {
    // The casing is a snail: it widens on its way round to the outlet.
    snail: (() => { const o = new Outline(); for (let i = 0; i <= 48; i++) { const u = i / 48, a = 0.42 + u * 5.55, r = 35 + 8 * u, x = 60 + r * Math.cos(a), y = 54 + r * Math.sin(a); if (i) o.l(x, y); else o.m(x, y); } return o.l(114, 41).l(114, 67).l(94, 67).z(); })(),
    blade: new Outline().m(4, -4).c(9, -12, 15, -17, 21.5, -10).c(17, -12, 12, -7, 6, 3).z(),
    still(p, C, S) {
      shadow(p, S, 62, 104, 56); both(p, Outline.of([[36, 97], [46, 78], [76, 78], [86, 97]]), lying(S.dark, 76, 98), S.edge); both(p, Outline.box(20, 95, 84, 9, 2), lying(S.dark, 95, 104), S.edge);
      pipeEnd(p, S, 3, 54, 30); flange(p, S, 4, 54); both(p, this.snail, around(44, 32, 78, [0, S.hi], [0.42, S.mid], [1, S.lo]), S.edge, 1.4); flange(p, S, 116, 54, 30);
      p.stroke(new Outline().arc(60, 54, 32, 32, 3.5, 5.3), veil(WHITE, S.gleam), 2); bolts(p, S, 60, 54, 31.5, 8, 2, 0.39);
    },
    live(p, C, S, o) {
      const c = working(C, o), out = o.st.key === "lost"; p.dot(60, 54, 27, along(40, 32, 80, 78, [0, S.lo], [1, S.hi]), rim(C, S, o), o.st.key === "bad" || out ? 2.6 : 1.2);
      p.dot(60, 54, 23.5, out ? C.face : around(54, 46, 34, [0, mix(c, BLACK, 0.12)], [1, mix(c, BLACK, 0.55)])); if (out) { unknown(p, C, 60, 54, 26); }
      else { p.push(60, 54, o.q.spin); for (let k = 0; k < 6; k++) { p.push(0, 0, k * TAU / 6); p.fill(this.blade, along(4, -16, 20, 0, [0, WHITE], [1, mix(c, WHITE, 0.55)])); p.pop(); } p.pop(); p.dot(60, 54, 6.5, around(58, 51, 9, [0, S.hi], [1, S.lo]), S.edge, 1); p.stroke(new Outline().arc(60, 54, 20, 20, 3.6, 4.9), veil(WHITE, 0.35), 3); }
      lamp(p, C, S, 95, 99.5, 3, says(o));
    }
  },
  blower: {
    blade: new Outline().m(0, -5).c(6, -17, 14, -27, 24, -21).c(27, -14, 18, -5, 5, 4).z(),
    still(p, C, S) {
      shadow(p, S, 56, 104, 52); both(p, Outline.of([[28, 97], [36, 80], [72, 80], [80, 97]]), lying(S.dark, 78, 98), S.edge); both(p, Outline.box(16, 95, 78, 9, 2), lying(S.dark, 95, 104), S.edge);
      both(p, Outline.of([[54, 32], [106, 40], [106, 68], [54, 88]]), lying(S, 34, 80), S.edge); flange(p, S, 109, 54, 36); p.dot(54, 54, 43, around(38, 32, 82, [0, S.hi], [0.42, S.mid], [1, S.lo]), S.edge, 1.4); p.stroke(new Outline().arc(54, 54, 39.5, 39.5, 3.4, 5.2), veil(WHITE, S.gleam), 2); bolts(p, S, 54, 54, 38, 10, 1.8);
    },
    live(p, C, S, o) {
      const c = working(C, o), out = o.st.key === "lost"; p.dot(54, 54, 33, along(30, 28, 78, 82, [0, S.lo], [1, S.hi]), rim(C, S, o), o.st.key === "bad" || out ? 2.6 : 1.2); p.dot(54, 54, 30, out ? C.face : around(48, 46, 42, [0, mix(c, BLACK, 0.2)], [1, mix(c, BLACK, 0.6)])); if (!out) { p.push(54, 54, o.q.spin); for (let k = 0; k < 4; k++) { p.push(0, 0, k * TAU / 4); p.fill(this.blade, along(2, -22, 20, 2, [0, WHITE], [1, mix(c, WHITE, 0.4)])); p.pop(); } p.pop(); p.dot(54, 54, 7.5, around(52, 51, 10, [0, S.hi], [1, S.lo]), S.edge, 1); }
      for (const r of [11, 18, 25]) p.stroke(Outline.oval(54, 54, r), veil(S.edge, 0.5), 1.1); for (let k = 0; k < 4; k++) { const a = 0.4 + k * TAU / 8; p.line([[54 + 30 * Math.cos(a), 54 + 30 * Math.sin(a)], [54 - 30 * Math.cos(a), 54 - 30 * Math.sin(a)]], veil(S.edge, 0.5), 1.1); } if (out) { p.dot(54, 54, 17, C.face); unknown(p, C, 54, 54, 28); } lamp(p, C, S, 86, 99.5, 3, says(o));
    }
  },
  valve: {
    still(p, C, S) {
      shadow(p, S, 42, 86, 40); for (const s of [1, -1]) { p.push(42, 60, 0, s, 1); both(p, new Outline().m(-37, -15).c(-26, -15, -24, -10, -14, -10).l(-14, 10).c(-24, 10, -26, 15, -37, 15).z(), lying(S, -15, 15), S.edge); p.pop(); } flange(p, S, 4, 60, 34); flange(p, S, 80, 60, 34);
      both(p, Outline.box(38, 26, 8, 20), standing(S, 38, 46), S.edge, 1); p.dot(42, 60, 20, around(34, 50, 38, [0, S.hi], [0.5, S.mid], [1, S.lo]), S.edge, 1.3); both(p, Outline.box(33, 34, 18, 7, 2), lying(S, 34, 41), S.edge, 1);
    },
    live(p, C, S, o) {
      const c = working(C, o), out = o.st.key === "lost", u = soft(o.q.open), cap = out ? C.face : c; both(p, new Outline().m(18, 25).l(18, 19).c(18, 7, 30, 3, 42, 3).c(54, 3, 66, 7, 66, 19).l(66, 25).z(), standing(S.paint(cap), 18, 66), rim(C, S, o), 1.3); both(p, Outline.box(15, 18, 54, 6, 2), lying(S, 18, 24), S.edge, 1);
      both(p, Outline.box(35, 39 - 9 * u, 14, 4, 1.5), S.hi, S.edge, 0.9); // the mark on the stem goes up as it opens
      p.dot(42, 60, 14.5, along(32, 48, 52, 72, [0, S.lo], [1, S.hi]), rim(C, S, o), o.st.key === "bad" || out ? 2.6 : 1.1); p.dot(42, 60, 12, out ? C.face : around(38, 55, 18, [0, mix(c, WHITE, 0.12)], [1, mix(c, BLACK, 0.42)])); if (out) { unknown(p, C, 42, 60, 17); return; }
      p.push(42, 60, (1 - u) * Math.PI / 2); p.clip(Outline.oval(0, 0, 12)); p.fill(Outline.box(-13, -4, 26, 8), along(0, -4, 0, 4, [0, mix(S.well, BLACK, 0.2)], [1, S.well])); p.fill(Outline.box(-13, -2.8, 26, 5.6), mix(C.stop, WHITE, 0.35 + 0.6 * u)); p.pop(); p.pop(); p.stroke(new Outline().arc(42, 60, 10, 10, 3.6, 4.8), veil(WHITE, 0.4), 2);
    }
  },
  tank: {
    glass: new Outline().m(24, 46).c(60, 54, 120, 54, 156, 46).l(156, 184).c(120, 194, 60, 194, 24, 184).z(), left: 24, right: 156, top: 56, foot: 186,
    line(u) { return this.foot - (this.foot - this.top) * u; },
    still(p, C, S, o) {
      shadow(p, S, 90, 208, 92, 0.12); const body = new Outline().m(8, 24).l(8, 196).c(8, 214, 172, 214, 172, 196).l(172, 24).z(); both(p, body, standing(S, 8, 172), S.edge, 1.4);
      for (const y of [70, 128]) p.stroke(new Outline().m(8, y).c(8, y + 16, 172, y + 16, 172, y), veil(S.edge, 0.28), 1.2); both(p, new Outline().m(5, 194).c(5, 215, 175, 215, 175, 194).l(175, 201).c(175, 222, 5, 222, 5, 201).z(), standing(S.dark, 5, 175), S.edge, 1);
      both(p, new Outline().m(4, 25).c(24, 10, 66, 3, 90, 3).c(114, 3, 156, 10, 176, 25).c(176, 44, 4, 44, 4, 25).z(), along(20, 6, 140, 44, [0, S.hi], [0.6, S.mid], [1, S.lo]), S.edge, 1.4); if (!o.it.stir) both(p, new Outline().arc(90, 12, 15, 5, 0, TAU).z(), S.mid, S.edge, 1);
      flange(p, S, 4, 65); flange(p, S, 176, 177); p.fill(this.glass, along(24, 0, 156, 0, [0, mix(S.back, BLACK, 0.3)], [0.4, S.back], [1, mix(S.back, BLACK, 0.4)])); if (o.it.bubbles) { pipeEnd(p, S.dark, 36, 180, 108, 6); for (let i = 0; i < 7; i++) p.dot(44 + i * 15.3, 178, 1.5, S.edge); }
    },
    live(p, C, S, o) {
      const q = o.q, slurry = !!o.it.slurry, base = slurry ? C.slurry : S.fluid, L = S.paint(base), u = q.level === null ? 0 : clamp(q.level / 100, 0, 1), y = this.line(u), rx = 66, sway = 1.5 * q.swell; if (o.blank) { both(p, this.glass, standing(S, 24, 156), S.edge, 1.2); return; } p.clip(this.glass); // nobody said how full it is, so there's no window
      if (q.level !== null && u > 0) {
        const wave = new Outline().m(24, y); for (let i = 1; i <= 22; i++) { const x = 24 + i * 6; wave.l(x, y + 6 * Math.sin((x - 24) / 132 * Math.PI) + sway * Math.sin(x * 0.11 - q.wave * 5)); } wave.l(156, 200).l(24, 200).z();
        p.fill(wave, along(0, y, 0, 194, [0, mix(base, WHITE, 0.1)], [0.5, base], [1, mix(base, BLACK, 0.34)])); p.fill(wave, along(24, 0, 156, 0, [0, veil(BLACK, 0.3)], [0.28, veil(BLACK, 0)], [0.62, veil(BLACK, 0)], [1, veil(BLACK, 0.34)]));
        const face = Outline.oval(90, y, rx, 6.5); p.fill(face, along(24, 0, 156, 0, [0, mix(base, WHITE, 0.18)], [0.45, mix(base, WHITE, 0.42)], [1, mix(base, WHITE, 0.14)])); p.stroke(face, veil(WHITE, 0.4), 1);
        if (q.swell > 0) { p.clip(face); const cx = o.falls ? 42 : 90; for (let i = 0; i < 3; i++) { const r = (q.wave * 0.7 + i / 3) % 1; p.stroke(Outline.oval(cx, y, 6 + r * 46, 1 + r * 5), veil(WHITE, (1 - r) * 0.55 * q.swell), 1.2); } p.pop(); }
      }
      // Water falls in from the pipe on the left, down to the surface.
      if (o.falls && y > 74) { const w = 3.5 * o.falls.tone, end = y + 1, len = (end - 66) * soft(o.falls.fall); if (len > 0) { const jet = new Outline().m(24, 62).c(36, 62, 40 + w, 66, 40 + w, 78).l(40 + w * 0.8, 66 + len).l(40 - w * 0.8, 66 + len).l(40 - w, 80).c(38, 71, 32, 69, 24, 69).z(); p.fill(jet, along(36, 0, 44, 0, [0, mix(base, WHITE, 0.25)], [0.4, mix(base, WHITE, 0.65)], [1, mix(base, WHITE, 0.15)])); p.stroke(new Outline().m(40, 76).l(40, 66 + len), veil(WHITE, 0.6), 1.4, [7, 9], o.falls.phase * 3); if (o.falls.fall === 1) for (let i = 0; i < 4; i++) { const r = (q.wave * 1.6 + i * 0.25) % 1, s = i % 2 ? 1 : -1; p.dot(40 + s * (3 + r * (8 + i * 2)), y - 9 * Math.sin(r * Math.PI), 1.5, veil(WHITE, (1 - r) * 0.8 * q.swell)); } } }
      if (o.blows && q.level !== null) for (let k = 0; k < 14; k++) { const r = (o.blows.rise + k * 0.37) % 1, bx = 40 + (k * 47) % (o.it.stir ? 66 : 100) + 4 * Math.sin(r * 9 + k), by = 178 - r * (178 - y - 4); if (o.blows.glow > 0) p.dot(bx, by, (1.6 + (k % 3)) * (0.7 + r * 0.6), veil(WHITE, 0.5 * o.blows.glow * Math.min(1, (1 - r) * 6)), veil(WHITE, 0.55 * o.blows.glow), 0.8); }
      if (o.it.stir) {
        for (let k = 0; k < 16 && q.level !== null; k++) { const a = k * 2.4 + q.spin * 0.55, r = 0.35 + (k % 5) * 0.14, gy = y + 16 + (k * 31) % Math.max(20, 176 - y); if (Math.sin(a) > 0) p.dot(90 + 62 * r * Math.cos(a), gy, 1.3 + (k % 3) * 0.4, veil(mix(base, WHITE, 0.5), 0.55 * Math.sin(a))); }
        p.fill(Outline.box(87.5, 30, 5, 136), standing(S, 87, 93)); for (const [yy, turn] of [[112, 0], [160, 1.2]]) for (const side of [0, Math.PI]) { const a = q.spin + turn + side, r = Math.cos(a) * 34, front = Math.sin(a) > 0, tilt = 5 * Math.sin(a); p.fill(Outline.of([[90, yy - 4], [90 + r, yy - 5 + tilt * 0.5], [90 + r, yy + 5 + tilt * 0.5], [90, yy + 4]]), front ? S.hi : S.lo); p.stroke(Outline.of([[90, yy - 4], [90 + r, yy - 5 + tilt * 0.5], [90 + r, yy + 5 + tilt * 0.5], [90, yy + 4]]), S.edge, 0.8); } p.fill(Outline.box(84, 107, 12, 10, 2), S.mid); p.fill(Outline.box(84, 155, 12, 10, 2), S.mid);
      }
      if (q.level === null) for (let i = -10; i < 14; i++) p.line([[24 + i * 14, 200], [24 + i * 14 + 160, 40]], veil(C.bad, 0.22), 2);
      for (let i = 0; i <= 4; i++) { const yy = this.line(i / 4) + 2; p.line([[146, yy], [156, yy - 1.5]], veil(WHITE, 0.7), i % 2 ? 1 : 1.8); } p.fill(new Outline().m(31, 52).l(41, 54).l(41, 189).l(31, 187).z(), veil(WHITE, 0.13)); p.pop(); p.stroke(this.glass, S.edge, 1.4);
      if (o.it.stir) { const m = S.paint(working(C, o)), lost = o.st.key === "lost"; both(p, Outline.box(74, -13, 32, 19, 3), lost ? C.face : lying(o.st.key === "none" ? S : m, -13, 6), lost ? C.bad : S.edge, 1.2); for (let i = 0; i < 5; i++) p.line([[79 + i * 5.5, -10], [79 + i * 5.5, 3]], veil(S.edge, 0.45), 1); both(p, Outline.box(80, 6, 20, 6, 1), lying(S.dark, 6, 12), S.edge, 1); if (lost) unknown(p, C, 90, -4, 14); }
    }
  },
  vessel: {
    glass: Outline.box(38, 38, 94, 96, 8), specks: Array.from({ length: 11 }, (_, i) => [GRAIN[i + 370] * 84, GRAIN[i + 381] * 17, 0.6 + (i * 29 % 10) / 20]),
    still(p, C, S) {
      shadow(p, S, 85, 162, 76); for (const x of [30, 128]) both(p, Outline.of([[x, 132], [x + 12, 132], [x + 10, 160], [x + 2, 160]]), standing(S.dark, x, x + 12), S.edge, 1); both(p, Outline.box(76, 146, 18, 20), standing(S, 76, 94), S.edge, 1); flange(p, S, 85, 165, 7, 26);
      pipeEnd(p, S, 3, 84, 18); pipeEnd(p, S, 149, 84, 18); flange(p, S, 4, 84); flange(p, S, 166, 84); const body = new Outline().m(16, 44).c(16, 18, 46, 8, 85, 8).c(124, 8, 154, 18, 154, 44).l(154, 124).c(154, 144, 124, 152, 85, 152).c(46, 152, 16, 144, 16, 124).z(); both(p, body, standing(S, 16, 154), S.edge, 1.4);
      p.stroke(new Outline().m(16, 34).c(40, 44, 130, 44, 154, 34), veil(S.edge, 0.3), 1.2); both(p, Outline.box(72, 1, 26, 9, 3), lying(S.dark, 1, 10), S.edge, 1);
      p.clip(this.glass); const bands = [[38, 30, S.murk], [68, 26, S.sand], [94, 18, S.gravel], [112, 22, C.water]]; for (const [y, h, c] of bands) p.rect(38, y, 94, h, 0, along(0, y, 0, y + h, [0, mix(c, WHITE, 0.12)], [1, mix(c, BLACK, 0.12)]));
      for (let i = 0; i < 110; i++) p.dot(39 + GRAIN[i] * 92, 69 + GRAIN[i + 110] * 24, 0.6 + (i % 3) * 0.2, veil(mix(S.sand, i % 4 ? BLACK : WHITE, 0.45), 0.55)); for (let i = 0; i < 46; i++) p.dot(39 + (i % 23) * 4.1 + GRAIN[i + 220] * 3, 98 + (i > 22 ? 7 : 0) + GRAIN[i + 270] * 5, 2 + GRAIN[i + 320] * 1.5, mix(S.gravel, i % 2 ? WHITE : BLACK, 0.12 + GRAIN[i + 340] * 0.25), veil(BLACK, 0.3), 0.5); p.pop();
    },
    live(p, C, S, o) {
      const q = o.q; p.clip(this.glass);
      if (q.swell > 0) {
        for (const [x, y, s] of this.specks) { const u = (q.wave * s * 0.55 + x / 84) % 1, yy = 42 + y * 0.6 + u * (27 - y * 0.6), a = Math.min(1, u * 5) * Math.min(1, (1 - u) * 5); p.dot(40 + (x + u * 26) % 90, yy, 1.5 + s * 0.6, veil(mix(C.slurry, BLACK, 0.25), a * 0.8 * q.swell)); }
        for (let i = 0; i < 9; i++) { const u = (q.wave * 0.8 + i * 0.31) % 1, x = 46 + (i * 31) % 78; p.stroke(new Outline().m(x, 70 + u * 46).l(x, 74 + u * 46), veil(WHITE, Math.sin(u * Math.PI) * 0.5 * q.swell), 1.5); }
        p.stroke(new Outline().m(38, 124).c(60, 121, 100, 127, 132, 124), veil(WHITE, 0.35 * q.swell), 1.6, [12, 14], q.wave * 34);
      }
      p.fill(Outline.box(44, 38, 9, 96), veil(WHITE, 0.16)); p.pop(); p.stroke(this.glass, S.edge, 1.4);
    }
  },
  hopper: {
    slot: new Outline().m(38, 30).l(72, 30).l(72, 66).l(60, 98).l(50, 98).l(38, 66).z(),
    still(p, C, S) {
      shadow(p, S, 55, 126, 46); for (const x of [16, 86]) both(p, Outline.box(x, 62, 6, 62), standing(S.dark, x, x + 6), S.edge, 1); pipeEnd(p, S, 55, 114, 48, 16); flange(p, S, 106, 114, 24); both(p, new Outline().m(8, 14).l(8, 66).l(44, 104).l(44, 122).l(66, 122).l(66, 104).l(102, 66).l(102, 14).z(), standing(S, 8, 102), S.edge, 1.4);
      both(p, new Outline().m(5, 15).c(20, 4, 90, 4, 105, 15).c(105, 25, 5, 25, 5, 15).z(), along(10, 4, 100, 24, [0, S.hi], [1, S.lo]), S.edge, 1.3); p.fill(this.slot, S.back); p.clip(this.slot); const heap = new Outline().m(36, 46).c(44, 40, 50, 37, 56, 37).c(62, 38, 68, 42, 74, 47).l(74, 100).l(36, 100).z(); p.fill(heap, along(0, 36, 0, 98, [0, mix(C.lime, WHITE, 0.45)], [1, mix(C.lime, BLACK, 0.1)])); p.pop();
    },
    live(p, C, S, o) { const q = o.q; p.clip(this.slot); if (q.swell > 0) for (let i = 0; i < 14; i++) { const u = (q.wave * 0.7 + i * 0.37) % 1, y = 46 + u * 52, half = y < 66 ? 15 : 15 - (y - 66) * 0.33; p.dot(55 + (((i * 29) % 21) / 10 - 1) * half, y, 1.3, veil(mix(C.lime, BLACK, 0.45), Math.sin(u * Math.PI) * 0.75 * q.swell)); } p.pop(); p.stroke(this.slot, S.edge, 1.2); if (q.swell > 0) p.stroke(new Outline().m(66, 114).l(100, 114), veil(WHITE, 0.6 * q.swell), 3, [4, 8], q.wave * 26); }
  },
  solar: {
    panel: Outline.of([[40, 24], [172, 24], [146, 92], [14, 92]]),
    still(p, C, S) {
      shadow(p, S, 88, 116, 78, 0.1); for (const x of [46, 118]) { both(p, Outline.of([[x, 84], [x + 7, 84], [x + 7, 116], [x, 116]]), standing(S.dark, x, x + 7), S.edge, 1); } p.line([[146, 78], [160, 78], [160, 61], [190, 61]], S.dark.mid, 3);
      p.push(3, 4); p.fill(this.panel, veil(BLACK, S.shadow)); p.pop(); both(p, this.panel, along(40, 20, 120, 100, [0, S.cell.hi], [0.35, S.cell.mid], [1, S.cell.lo]), S.hi, 3); p.stroke(this.panel, S.edge, 1);
      const at = (u, v) => [40 - 26 * v + 132 * u, 24 + 68 * v]; for (let i = 1; i < 6; i++) p.line([at(i / 6, 0), at(i / 6, 1)], veil(WHITE, i === 3 ? 0.7 : 0.35), i === 3 ? 2 : 1); for (let i = 1; i < 4; i++) p.line([at(0, i / 4), at(1, i / 4)], veil(WHITE, i === 2 ? 0.6 : 0.3), 1);
    },
    live(p, C, S, o) {
      const q = o.q, sun = q.level === null ? 0 : clamp(q.level / (o.it.full || 30), 0, 1), x = 24, y = 18; if (sun > 0.004) {
        const c = C.power, r = 9 + 4 * sun; p.dot(x, y, 30, around(x, y, 30, [0, veil(c, 0.25 + 0.3 * sun)], [1, veil(c, 0)])); p.push(x, y, q.spin); for (let k = 0; k < 8; k++) { p.push(0, 0, k * TAU / 8); p.line([[r + 3.5, 0], [r + 5 + 6 * sun, 0]], c, 2.6); p.pop(); } p.pop(); p.dot(x, y, r, around(x - 3, y - 4, r * 1.6, [0, mix(c, WHITE, 0.6)], [1, c]), mix(c, BLACK, 0.18), 1);
        const g = (q.wave * 0.16) % 1.6; if (q.pace > 0 && g < 1) { p.clip(this.panel); const gx = -20 + g * 220; p.fill(Outline.of([[gx, 20], [gx + 26, 20], [gx, 96], [gx - 26, 96]]), along(gx - 13, 0, gx + 13, 0, [0, veil(WHITE, 0)], [0.5, veil(WHITE, 0.34 * Math.sin(g * Math.PI))], [1, veil(WHITE, 0)])); p.pop(); }
      } else p.dot(x, y, 9, C.pipe, S.edge, 1);
    }
  },
  inverter: {
    still(p, C, S) {
      shadow(p, S, 50, 106, 50); for (const x of [2, 90]) pipeEnd(p, S.dark, x, 54, 8, 12); pipeEnd(p, S.dark, 43, 101, 14, 14); both(p, Outline.box(7, 3, 86, 98, 8), along(10, 4, 92, 100, [0, S.hi], [0.45, S.mid], [1, S.lo]), S.edge, 1.4); p.stroke(Outline.box(10, 6, 80, 92, 6), veil(WHITE, S.gleam * 0.7), 1.2);
      both(p, Outline.box(18, 16, 64, 42, 4), along(0, 16, 0, 58, [0, mix(S.well, BLACK, 0.35)], [1, S.well]), S.edge, 1.2); for (let i = 0; i < 4; i++) p.line([[30, 80 + i * 5], [70, 80 + i * 5]], veil(S.edge, 0.55), 2);
    },
    live(p, C, S, o) {
      const q = o.q, on = q.level !== null || !o.it.value, load = q.level === null ? 0 : clamp(q.level / (o.it.full || 10), 0, 1), high = on ? 5 + 9 * load : 0, w = new Outline(); p.clip(Outline.box(19, 17, 62, 40, 3)); for (let i = 1; i < 4; i++) p.line([[18, 16 + i * 10.5], [82, 16 + i * 10.5]], veil(WHITE, 0.09), 1);
      for (let i = 0; i <= 32; i++) { const x = 18 + i * 2, y = 37 - high * Math.sin(i / 32 * TAU * 1.5 - q.wave * 5); if (i) w.l(x, y); else w.m(x, y); } if (on) p.stroke(w, veil(C.power, 0.3), 6); p.stroke(w, on ? S.lamp : C.bad, 2); p.pop(); p.fill(Outline.of([[20, 18], [52, 18], [34, 56], [20, 56]]), veil(WHITE, 0.07)); for (let i = 0; i < 3; i++) lamp(p, C, S, 40 + i * 10, 69, 2.6, on && (i === 0 || i === 1 && load > 0.01) ? "on" : "off");
    }
  },
  battery: {
    still(p, C, S) { shadow(p, S, 62, 101, 60); for (const x of [30, 74]) both(p, Outline.box(x, 1, 20, 12, 3), lying(S.dark, 1, 13), S.edge, 1); both(p, Outline.box(3, 10, 118, 90, 9), along(6, 10, 118, 100, [0, S.hi], [0.45, S.mid], [1, S.lo]), S.edge, 1.4); p.stroke(Outline.box(6, 13, 112, 84, 7), veil(WHITE, S.gleam * 0.7), 1.2); for (let k = 0; k < 5; k++) both(p, Outline.box(12 + k * 20.4, 20, 17.6, 70, 4), along(0, 20, 0, 90, [0, mix(S.well, BLACK, 0.3)], [1, S.well]), S.edge, 1); },
    live(p, C, S, o) {
      const q = o.q, u = q.level === null ? 0 : clamp(q.level / 100, 0, 1), c = u < 0.35 ? C.warn : C.run, m = S.paint(c), way = o.share < 0 ? -1 : 1; for (let k = 0; k < 5; k++) {
        const x = 14 + k * 20.4, part = clamp(u * 5 - k, 0, 1), h = 66 * part; if (q.level === null) { p.line([[x + 2, 84], [x + 11, 26]], veil(C.bad, 0.5), 2); continue; } if (h < 1) continue; const cell = Outline.box(x, 88 - h, 13.6, h, Math.min(2.5, h / 2)); p.fill(cell, along(x, 0, x + 14, 0, [0, m.mid], [0.3, m.hi], [0.6, m.mid], [1, m.lo]));
        if (q.swell > 0) { p.clip(cell); const g = ((way > 0 ? 1 : -1) * q.wave * 0.55 + 10 - k * 0.08) % 1, y = 100 - ((g + 1) % 1) * 96; p.fill(Outline.box(x, y - 13, 13.6, 26), along(0, y - 13, 0, y + 13, [0, veil(WHITE, 0)], [0.5, veil(WHITE, 0.55 * q.swell)], [1, veil(WHITE, 0)])); p.pop(); }
      }
      p.fill(Outline.box(12, 22, 98, 20, 4), veil(WHITE, 0.06));
    }
  },
  homes: {
    at: [[24, 0], [66, -10], [108, 0]],
    still(p, C, S) {
      const W = S.paint(C.wall), R = S.paint(C.roof); shadow(p, S, 84, 105, 78, 0.09); both(p, Outline.box(5, 16, 5, 90), standing(S.paint(S.wood), 5, 10), S.edge, 1); p.line([[-0.5, 26], [16, 26]], S.wood, 3.5); for (const x of [1, 14]) p.dot(x, 23, 2, S.hi, S.edge, 0.8); p.line([[0, 54], [7, 54]], S.dark.mid, 3.4);
      for (const [x, y] of this.at) { p.stroke(new Outline().m(14, 24).c(14 + (x - 4) * 0.4, 38 + y, x - 4, 44 + y, x + 10, 42 + y), veil(S.edge, 0.7), 1); p.push(x, y); both(p, Outline.box(4, 50, 36, 55 - y, 0), along(4, 0, 40, 0, [0, W.hi], [0.5, W.mid], [1, mix(W.mid, W.lo, 0.6)]), W.edge, 1); p.fill(Outline.box(4, 50, 36, 6), veil(BLACK, 0.18)); both(p, Outline.of([[-1, 52], [22, 28], [45, 52]]), along(0, 28, 30, 56, [0, R.hi], [0.4, R.mid], [1, R.lo]), R.edge, 1.1); both(p, Outline.box(25, 76, 11, 29 - y), standing(S.paint(S.wood), 25, 36), W.edge, 0.9); p.pop(); }
    },
    live(p, C, S, o) { this.at.forEach(([x, y], k) => pane(p, C, S, x + 9, y + 62, 12, 12, clamp(o.q.glow * 3 - k, 0, 1), o.st.key === "lost")); if (o.st.key === "bad") p.stroke(Outline.box(20, 14, 134, 92, 6), C.bad, 2.4); }
  },
  shops: {
    still(p, C, S) {
      const W = S.paint(C.wall); shadow(p, S, 72, 105, 70, 0.09); p.line([[0, 54], [12, 54]], S.dark.mid, 3.4); both(p, Outline.box(10, 26, 124, 79), along(10, 0, 134, 0, [0, W.hi], [0.5, W.mid], [1, mix(W.mid, W.lo, 0.6)]), W.edge, 1.1); both(p, Outline.box(24, 6, 96, 17, 3), along(0, 6, 0, 23, [0, S.dark.hi], [1, S.dark.mid]), S.edge, 1); for (let i = 0; i < 6; i++) p.fill(Outline.box(34 + i * 13, 13, 9 - (i % 3), 3, 1), veil(WHITE, 0.75));
      p.fill(Outline.box(10, 50, 124, 6), veil(BLACK, 0.16)); for (let k = 0; k < 7; k++) { const x = 6 + k * 18.86, c = S.paint(k % 2 ? C.wall : C.roof); both(p, new Outline().m(x + 3, 27).l(x + 18, 27).l(x + 18.86, 44).arc(x + 9.43, 44, 9.43, 7, 0, Math.PI).z(), along(0, 26, 0, 52, [0, c.hi], [0.5, c.mid], [1, c.lo]), c.edge, 0.9); }
      both(p, Outline.box(102, 60, 22, 45), standing(S.paint(S.wood), 102, 124), W.edge, 1); p.dot(106, 84, 1.6, S.hi);
    },
    live(p, C, S, o) { pane(p, C, S, 20, 61, 72, 30, o.q.glow, o.st.key === "lost"); for (let i = 0; i < 5; i++) p.fill(Outline.box(26 + i * 13, 82 - (i * 7) % 9, 8, 9 + (i * 7) % 9, 1), veil(S.wood, 0.55)); if (o.st.key === "bad") p.stroke(Outline.box(6, 2, 132, 104, 6), C.bad, 2.4); }
  },
  taps: {
    can: new Outline().m(36, 80).l(40, 74).l(58, 74).l(64, 80).l(64, 106).l(36, 106).z(),
    still(p, C, S) {
      const W = S.paint(C.wall), R = S.paint(C.roof); shadow(p, S, 50, 107, 30); shadow(p, S, 112, 107, 38, 0.1); pipeEnd(p, S, 3, 47, 36, 13); flange(p, S, 4, 47, 22); both(p, new Outline().m(36, 38).l(50, 38).c(58, 38, 60, 44, 60, 50).l(60, 60).l(48, 60).l(48, 54).l(36, 54).z(), lying(S, 38, 60), S.edge, 1.1); both(p, Outline.box(41, 28, 5, 11), standing(S, 41, 46), S.edge, 1); both(p, Outline.box(32, 23, 24, 6, 3), lying(S.paint(C.roof), 23, 29), S.edge, 1);
      both(p, Outline.box(88, 52, 50, 54), along(88, 0, 138, 0, [0, W.hi], [0.5, W.mid], [1, mix(W.mid, W.lo, 0.6)]), W.edge, 1); p.fill(Outline.box(88, 52, 50, 6), veil(BLACK, 0.18)); both(p, Outline.of([[81, 54], [113, 24], [145, 54]]), along(84, 26, 128, 60, [0, R.hi], [0.4, R.mid], [1, R.lo]), R.edge, 1.1); both(p, Outline.box(117, 74, 14, 32), standing(S.paint(S.wood), 117, 131), W.edge, 1); both(p, Outline.box(95, 68, 14, 14), along(95, 68, 109, 82, [0, S.top], [1, C.water]), W.edge, 1); p.line([[102, 68], [102, 82]], W.edge, 1); p.line([[95, 75], [109, 75]], W.edge, 1);
    },
    live(p, C, S, o) {
      const f = o.falls, c = S.paint(C.power); if (f) { const len = 20 * soft(f.fall); p.stroke(new Outline().m(54, 60).l(54, 60 + len), veil(S.top, f.tone), 5); p.stroke(new Outline().m(54, 60).l(54, 60 + len), veil(WHITE, 0.75 * f.tone), 1.6, [5, 6], f.phase * 3); }
      // A jerrycan, the way most people carry water home.
      both(p, this.can, along(36, 74, 66, 108, [0, c.hi], [0.45, c.mid], [1, c.lo]), c.edge, 1.2); p.stroke(new Outline().m(41, 85).l(59, 101).m(59, 85).l(41, 101), veil(c.edge, 0.35), 2); both(p, Outline.box(48, 72, 12, 4, 1), c.lo, c.edge, 0.9); if (f && f.fall === 1 && o.q.swell > 0) for (let i = 0; i < 4; i++) { const r = (o.q.wave * 1.7 + i * 0.25) % 1; p.dot(54 + (i % 2 ? 1 : -1) * (2 + r * 7), 72 - 7 * Math.sin(r * Math.PI), 1.3, veil(S.top, (1 - r) * o.q.swell)); }
    }
  },
  drain: {
    still(p, C, S) { both(p, new Outline().m(28, 58).c(34, 46, 84, 46, 88, 56).c(80, 62, 40, 62, 28, 58).z(), along(0, 48, 0, 62, [0, C.water], [1, S.deep]), mix(C.water, BLACK, 0.4), 1); both(p, new Outline().m(3, 9).l(46, 9).c(60, 9, 66, 16, 66, 28).l(48, 28).l(46, 27).l(3, 27).z(), lying(S, 9, 28), S.edge, 1.2); flange(p, S, 4, 18); both(p, Outline.box(45, 26, 24, 5, 2), lying(S.dark, 26, 31), S.edge, 1); },
    live(p, C, S, o) {
      const f = o.falls; if (!f) return; const len = 22 * soft(f.fall), jet = new Outline().m(50, 31).l(64, 31).l(62, 31 + len).l(52, 31 + len).z(); p.fill(jet, along(50, 0, 64, 0, [0, veil(C.water, f.tone)], [0.4, veil(S.top, f.tone)], [1, veil(C.water, f.tone)])); for (const x of [54, 59]) p.stroke(new Outline().m(x, 32).l(x, 31 + len), veil(WHITE, 0.6 * f.tone), 1.5, [6, 7], f.phase * 3 + x);
      if (f.fall === 1 && o.q.swell > 0) { for (let i = 0; i < 2; i++) { const r = (o.q.wave * 0.9 + i / 2) % 1; p.stroke(Outline.oval(57, 54, 6 + r * 20, 1.5 + r * 3.5), veil(WHITE, (1 - r) * 0.6 * o.q.swell), 1.3); } for (let i = 0; i < 4; i++) { const r = (o.q.wave * 1.5 + i * 0.25) % 1; p.dot(57 + (i % 2 ? 1 : -1) * (5 + r * 9), 52 - 8 * Math.sin(r * Math.PI), 1.4, veil(S.top, (1 - r) * o.q.swell)); } }
    }
  },
  beacon: {
    dome: new Outline().m(12, 66).l(12, 38).c(12, 6, 52, 6, 52, 38).l(52, 66).z(),
    still(p, C, S) { shadow(p, S, 32, 85, 32); both(p, Outline.box(5, 72, 54, 13, 3), lying(S.dark, 72, 85), S.edge, 1.2); both(p, Outline.box(9, 64, 46, 9, 2), lying(S, 64, 73), S.edge, 1.1); },
    live(p, C, S, o) {
      const g = o.q.glow, lost = o.st.key === "lost", c = mix(C.stop, C.bad, g), turn = o.q.spin; if (g > 0) {
        const near = 0.5 + 0.5 * Math.cos(turn); p.dot(32, 40, 58, around(32, 40, 58, [0, veil(C.bad, (0.34 + 0.16 * near) * g)], [1, veil(C.bad, 0)]));
        for (const s of [1, -1]) { const reach = Math.max(0, s * Math.sin(turn)) * g; if (reach > 0.02) p.fill(Outline.of([[32, 34], [32 + s * 78, 14], [32 + s * 78, 66], [32, 46]]), along(32, 0, 32 + s * 78, 0, [0, veil(C.bad, 0.5 * reach)], [1, veil(C.bad, 0)])); }
      }
      p.fill(this.dome, lost ? C.face : around(26, 26, 52, [0, mix(c, WHITE, 0.45)], [0.45, veil(c, 0.94)], [1, mix(c, BLACK, 0.4)])); if (g > 0) { const x = 32 + 13 * Math.sin(turn), w = 5 + 4 * Math.abs(Math.cos(turn)); p.clip(this.dome); p.fill(Outline.oval(x, 42, w + 7, 17), around(x, 42, 18, [0, veil(WHITE, 0.95 * g)], [0.5, veil(mix(C.warn, WHITE, 0.5), 0.6 * g)], [1, veil(C.warn, 0)])); p.pop(); } else if (!lost) p.fill(Outline.box(28, 34, 8, 28, 3), veil(BLACK, 0.18));
      for (const y of [50, 57]) p.line([[13, y], [51, y]], veil(WHITE, 0.16), 1.4); p.stroke(this.dome, rim(C, S, o), o.st.key === "bad" || lost ? 2.4 : 1.3); p.stroke(new Outline().m(18, 54).l(18, 38).c(18, 26, 23, 19, 29, 16), veil(WHITE, 0.55), 2.6); if (lost) unknown(p, C, 32, 42, 24);
    }
  },
  meter: {
    still(p, C, S) { shadow(p, S, 52, 89, 40); pipeEnd(p, S, 3, 46, 98, 18); flange(p, S, 4, 46); flange(p, S, 100, 46); p.dot(52, 45, 41, around(38, 26, 76, [0, S.hi], [0.45, S.mid], [1, S.lo]), S.edge, 1.4); bolts(p, S, 52, 45, 37, 8, 1.6, 0.39); p.dot(52, 45, 32, C.face, S.edge, 1.2); },
    live(p, C, S, o) { const c = working(C, o); p.fill(Outline.box(27, 28, 50, 17, 3), S.well); p.text(52, 41, o.digits ?? "", 13, 600, o.digits === "--" ? mix(C.bad, WHITE, 0.4) : WHITE, "middle"); p.push(52, 60, o.q.spin); for (let k = 0; k < 6; k++) { p.push(0, 0, k * TAU / 6); p.poly([[0, -10], [3, -4], [-3, -4]], c); p.pop(); } p.pop(); p.dot(52, 60, 3.4, S.mid, S.edge, 0.9); if (o.st.key === "bad" || o.st.key === "lost") p.stroke(Outline.oval(52, 45, 32), C.bad, 2.4); }
  },
  box: {
    blade: new Outline().m(0, -2).c(3, -8, 8, -11, 11, -8).c(12, -5, 8, -1, 2, 2).z(),
    still(p, C, S) { shadow(p, S, 64, 91, 62); both(p, Outline.box(4, 4, 120, 84, 7), along(8, 4, 120, 88, [0, S.hi], [0.45, S.mid], [1, S.lo]), S.edge, 1.4); p.stroke(Outline.box(8, 8, 112, 76, 5), veil(WHITE, S.gleam * 0.7), 1.2); both(p, Outline.box(14, 14, 66, 64, 4), along(14, 14, 80, 78, [0, mix(S.mid, S.hi, 0.6)], [1, S.mid]), veil(S.edge, 0.6), 1); both(p, Outline.box(70, 38, 5, 18, 2), standing(S.dark, 70, 75), S.edge, 0.9); },
    live(p, C, S, o) { const c = working(C, o), lost = o.st.key === "lost"; p.dot(101, 58, 15, S.well, rim(C, S, o), lost || o.st.key === "bad" ? 2.4 : 1.2); if (lost) { p.dot(101, 58, 13.5, C.face); unknown(p, C, 101, 58, 17); } else { p.push(101, 58, o.q.spin); for (let k = 0; k < 5; k++) { p.push(0, 0, k * TAU / 5); p.fill(this.blade, mix(c, WHITE, 0.45)); p.pop(); } p.pop(); p.dot(101, 58, 3, S.mid, S.edge, 0.8); p.stroke(Outline.oval(101, 58, 9), veil(S.edge, 0.5), 1); } for (let i = 0; i < 3; i++) lamp(p, C, S, 90 + i * 11, 24, 3, i ? "off" : o.st.key === "none" ? "off" : says(o)); }
  }
};
// A window with a light behind it.
function pane(p, C, S, x, y, w, h, lit, lost) {
  if (lit > 0) p.fill(Outline.oval(x + w / 2, y + h / 2, w * 0.9 + 4, h * 0.9 + 4), around(x + w / 2, y + h / 2, w * 0.9 + 4, [0, veil(S.glow, 0.4 * lit)], [1, veil(S.glow, 0)]));
  both(p, Outline.box(x, y, w, h, 1), lost ? C.face : along(x, y, x + w, y + h, [0, mix(mix(S.well, WHITE, 0.25), S.lamp, lit)], [1, mix(S.well, S.glow, lit)]), lost ? C.bad : S.edge, lost ? 1.8 : 1.1); if (w < 20) { p.line([[x + w / 2, y], [x + w / 2, y + h]], S.edge, 1); p.line([[x, y + h / 2], [x + w, y + h / 2]], S.edge, 1); } if (lost) unknown(p, C, x + w / 2, y + h / 2, h * 0.8);
}
if (typeof module !== "undefined") module.exports = { LOOKS, skin, BLACK, WHITE, TAU };
