// Tools for drawing: colours that mix, outlines, light and shade, and a painter for the browser's canvas. Mirrors src/Harmonia.Canvas/Paint.cs.
const hex = v => Math.floor(clamp(v, 0, 255) + 0.5).toString(16).padStart(2, "0"), part3 = (c, k) => parseInt(c.slice(1 + 2 * k, 3 + 2 * k), 16);
// A colour between two others. t = 0 is the first, 1 the second.
const mix = (a, b, t) => "#" + [0, 1, 2].map(k => hex(part3(a, k) + (part3(b, k) - part3(a, k)) * t)).join("");
// The same colour, see-through.
const veil = (c, a) => c.slice(0, 7) + hex(a * 255);

// A shape made of lines and curves. d holds: 0 x y = move, 1 x y = line, 2 and three points = curve, 3 = close.
class Outline {
  constructor() { this.d = []; }
  m(x, y) { this.d.push(0, x, y); return this; }
  l(x, y) { this.d.push(1, x, y); return this; }
  c(a, b, c, d, x, y) { this.d.push(2, a, b, c, d, x, y); return this; }
  z() { this.d.push(3); return this; }
  // Part of an oval, from one angle to another. It goes on from the last point, or starts there.
  arc(x, y, rx, ry, from, to) {
    const n = Math.max(1, Math.ceil(Math.abs(to - from) / 1.571)), s = (to - from) / n, k = 4 / 3 * Math.tan(s / 4); let a = from; const px = x + rx * Math.cos(a), py = y + ry * Math.sin(a); if (this.d.length) this.l(px, py); else this.m(px, py);
    for (let i = 0; i < n; i++) { const b = a + s; this.c(x + rx * (Math.cos(a) - k * Math.sin(a)), y + ry * (Math.sin(a) + k * Math.cos(a)), x + rx * (Math.cos(b) + k * Math.sin(b)), y + ry * (Math.sin(b) - k * Math.cos(b)), x + rx * Math.cos(b), y + ry * Math.sin(b)); a = b; }
    return this;
  }
  static of(pts, open) { const o = new Outline(); pts.forEach(([x, y], i) => (i ? o.l(x, y) : o.m(x, y))); return open ? o : o.z(); }
  static box(x, y, w, h, r = 0) {
    if (r <= 0) return Outline.of([[x, y], [x + w, y], [x + w, y + h], [x, y + h]]); const k = r * 0.4477;
    return new Outline().m(x + r, y).l(x + w - r, y).c(x + w - k, y, x + w, y + k, x + w, y + r).l(x + w, y + h - r).c(x + w, y + h - k, x + w - k, y + h, x + w - r, y + h).l(x + r, y + h).c(x + k, y + h, x, y + h - k, x, y + h - r).l(x, y + r).c(x, y + k, x + k, y, x + r, y).z();
  }
  static oval(x, y, rx, ry = rx) { return new Outline().arc(x, y, rx, ry, 0, Math.PI * 2).z(); }
}
// Light and shade: colours along a line, or from a middle outwards when r is more than 0. Stops are [place from 0 to 1, colour].
class Shade { constructor(x1, y1, x2, y2, r, stops) { this.x1 = x1; this.y1 = y1; this.x2 = x2; this.y2 = y2; this.r = r; this.stops = stops; } }
const along = (x1, y1, x2, y2, ...stops) => new Shade(x1, y1, x2, y2, 0, stops), around = (x, y, r, ...stops) => new Shade(x, y, x, y, r, stops);

// Paints on a canvas. It knows everything that SvgPainter does, and light, turning, cutting out and fading as well.
class CanvasPainter {
  constructor(ctx, family = "sans-serif") { this.g = ctx; this.family = family; }
  static path(o) { if (o.p) return o.p; const p = new Path2D(), d = o.d; for (let i = 0; i < d.length;) { const k = d[i]; if (k === 0) { p.moveTo(d[i + 1], d[i + 2]); i += 3; } else if (k === 1) { p.lineTo(d[i + 1], d[i + 2]); i += 3; } else if (k === 2) { p.bezierCurveTo(d[i + 1], d[i + 2], d[i + 3], d[i + 4], d[i + 5], d[i + 6]); i += 7; } else { p.closePath(); i++; } } return (o.p = p); }
  ink(f) { if (typeof f === "string") return f; const q = f.r > 0 ? this.g.createRadialGradient(f.x1, f.y1, 0, f.x1, f.y1, f.r) : this.g.createLinearGradient(f.x1, f.y1, f.x2, f.y2); for (const [at, c] of f.stops) q.addColorStop(at, c); return q; }
  fill(o, paint) { this.g.fillStyle = this.ink(paint); this.g.fill(CanvasPainter.path(o)); }
  // dash: lengths of line and gap. off: how far the pattern has moved along.
  stroke(o, paint, w, dash = null, off = 0, round = true) { const g = this.g; g.strokeStyle = this.ink(paint); g.lineWidth = w; g.lineJoin = "round"; g.lineCap = round ? "round" : "butt"; if (dash) { g.setLineDash(dash); g.lineDashOffset = -off; } g.stroke(CanvasPainter.path(o)); if (dash) g.setLineDash([]); }
  push(x, y, turn = 0, sx = 1, sy = sx) { const g = this.g; g.save(); g.translate(x, y); if (turn) g.rotate(turn); if (sx !== 1 || sy !== 1) g.scale(sx, sy); }
  clip(o) { this.g.save(); this.g.clip(CanvasPainter.path(o)); }
  fade(a) { this.g.save(); this.g.globalAlpha *= a; }
  pop() { this.g.restore(); }
  rect(x, y, w, h, r, fill, stroke = "none", sw = 1) { const o = Outline.box(x, y, Math.max(0, w), Math.max(0, h), Math.min(r, w / 2, h / 2)); if (fill !== "none") this.fill(o, fill); if (stroke !== "none") this.stroke(o, stroke, sw); }
  head(x, y, w, h, r, fill) { this.fill(new Outline().m(x, y + h).l(x, y + r).arc(x + r, y + r, r, r, Math.PI, Math.PI * 1.5).l(x + w - r, y).arc(x + w - r, y + r, r, r, Math.PI * 1.5, Math.PI * 2).l(x + w, y + h).z(), fill); }
  text(x, y, s, size, weight, fill, anchor = "start") { const g = this.g; g.font = weight + " " + size + "px " + this.family; g.textAlign = anchor === "middle" ? "center" : anchor; g.fillStyle = fill; g.fillText(s, x, y); }
  dot(x, y, r, fill, stroke = "none", sw = 1.4) { const g = this.g; g.beginPath(); g.arc(x, y, r, 0, 7); g.fillStyle = this.ink(fill); g.fill(); if (stroke !== "none") { g.strokeStyle = stroke; g.lineWidth = sw; g.stroke(); } }
  poly(pts, fill, stroke = "none", sw = 1) { const o = Outline.of(pts); this.fill(o, fill); if (stroke !== "none") this.stroke(o, stroke, sw); }
  line(pts, stroke, w, style = 0) { this.stroke(Outline.of(pts, true), stroke, w, style === 1 ? [10, 12] : style === 2 ? [3, 5] : null, 0, !style); }
  curve(c, stroke, w, style) { this.stroke(new Outline().m(c[0], c[1]).c(...c.slice(2)), stroke, w, style === 2 ? [6, 5] : style === 1 ? [10, 7] : null, 0, false); }
}
// Writes every drawing call down as text, with numbers in hundredths. Two pictures are the same when their texts are. Mirrors Tape in src/Harmonia.Canvas/Paint.cs.
class Tape {
  constructor() { this.o = []; this.calls = 0; }
  n(v) { this.o.push(String(Math.floor(v * 100 + 0.5)), " "); } c(v) { this.o.push(v.length === 7 ? v + "ff" : v, " "); } s(v) { this.o.push(v, " "); }
  paint(f) { if (typeof f === "string") { this.c(f); return; } this.o.push("("); for (const v of [f.x1, f.y1, f.x2, f.y2, f.r]) this.n(v); for (const [at, c] of f.stops) { this.n(at); this.c(c); } this.o.push(")"); }
  way(o) { for (const v of o.d) this.n(v); } call(c) { this.calls++; this.o.push("\n", c, " "); } edge(stroke, sw) { if (stroke !== "none") { this.c(stroke); this.n(sw); } } pts(l) { for (const [x, y] of l) { this.n(x); this.n(y); } }
  fill(o, paint) { this.call("F"); this.paint(paint); this.way(o); }
  stroke(o, paint, w, dash = null, off = 0, round = true) { this.call("S"); this.paint(paint); this.n(w); if (dash) { this.o.push("d"); for (const d of dash) this.n(d); this.n(off); } this.s(round ? "r" : "b"); this.way(o); }
  push(x, y, turn = 0, sx = 1, sy = sx) { this.call("P"); this.n(x); this.n(y); this.n(turn * 100); this.n(sx); this.n(sy); }
  clip(o) { this.call("C"); this.way(o); } fade(a) { this.call("A"); this.n(a); } pop() { this.call("."); }
  dot(x, y, r, fill, stroke = "none", sw = 1.4) { this.call("O"); this.n(x); this.n(y); this.n(r); this.paint(fill); this.edge(stroke, sw); }
  rect(x, y, w, h, r, fill, stroke = "none", sw = 1) { this.call("R"); for (const v of [x, y, w, h, r]) this.n(v); if (fill === "none") this.s("none"); else this.paint(fill); this.edge(stroke, sw); }
  head(x, y, w, h, r, fill) { this.call("H"); for (const v of [x, y, w, h, r]) this.n(v); this.c(fill); }
  text(x, y, s, size, weight, fill, anchor = "start") { this.call("T"); this.n(x); this.n(y); this.n(size); this.s(weight >= 600 ? "b" : "n"); this.c(fill); this.n(anchor === "start" ? -1 : anchor === "middle" ? 0 : 1); this.s(s); }
  line(pts, stroke, w, style = 0) { this.call("L"); this.c(stroke); this.n(w); this.n(+style); this.pts(pts); }
  poly(pts, fill, stroke = "none", sw = 1) { this.call("G"); this.c(fill); this.edge(stroke, sw); this.pts(pts); }
  curve(c, stroke, w, style) { this.call("U"); this.c(stroke); this.n(w); this.n(+(style ?? 0)); for (const v of c) this.n(v); }
  toString() { return this.o.join(""); }
  hash() { let h = 2166136261; for (const s of this.o) for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619); return (h >>> 0).toString(16).padStart(8, "0"); }
}
// The colours of the page's style sheet as plain #rrggbb, because a canvas can't mix "var(--steel)".
function coloursOf(css, dark, calm) {
  const C = { dark, calm }, take = text => { for (const [, k, a, b] of text.matchAll(/--([\w-]+):(?:light-dark\((#\w+),(#\w+)\)|(#\w+))/g)) { const v = (dark ? b : a) ?? css.match(new RegExp("--" + k + ":(#\\w+)"))[1]; C[k] = v.length === 4 ? "#" + [...v.slice(1)].map(q => q + q).join("") : v; } };
  take(css.match(/:root\{[^}]*\}/)[0]); if (calm) take(css.match(/:root\[data-look=calm\]\{[^}]*\}/)[0]); return C;
}
if (typeof module !== "undefined") module.exports = { mix, veil, Outline, Shade, along, around, CanvasPainter, Tape, coloursOf };
