// The rules engine. Same steps, in the same order, as src/Harmonia.Canvas/Engine.cs.
// A signal is a number, 1 or 0 for on and off, or null when there is no good reading.
const clamp = (v, a, b) => Math.min(Math.max(v, a), b);

class Noise {
  constructor(seed) { this.s = seed; }
  next() { this.s = (this.s * 16807) % 2147483647; return this.s / 2147483647 - 0.5; }
}

// Simulated plants stand in for Rapid SCADA. Channels in the 100s are readings, in the 200s and 300s commands.
class LeachPlant {
  constructor() {
    this.ph = 10.62; this.ox = 5.5; this.cn = 192; this.sph = 10.62; this.sox = 5.5;
    this.lag = new Array(15).fill(0); this.cmd = {}; this.fault = ""; this.n = new Noise(7); this.val = {}; this.read0(0);
  }
  static faults = [["", "Nothing wrong"], ["probe", "pH probe fails"], ["empty", "Lime tank runs empty"], ["blower", "Blower stops working"], ["acid", "Acid gets into the tank"]];
  setFault(f) { this.fault = f; if (f === "acid") this.ph -= 1.2; }
  write(ch, v) { this.cmd[ch] = v; }
  step(dt, t) {
    const lime = this.cmd[201] === 1 && this.fault !== "empty", air = this.cmd[202] === 1 && this.fault !== "blower";
    this.lag.push(lime ? 0.03 * Math.max(0, 1 - (this.ph - 10) / 2.5) : 0);
    this.ph = clamp(this.ph + (this.lag.shift() - (0.0001 + (air ? 0.0004 : 0))) * dt, 6, 12.4);
    this.ox = Math.max(0, this.ox + ((air ? 0.4 : 0.04) / 60 * (7.2 - this.ox) - 0.35 / 60 * this.ox / (1 + this.ox)) * dt);
    this.cn = 190 + 7 * Math.sin(t / 5400);
    this.sph += (this.ph - this.sph) / 12 * dt; this.sox += (this.ox - this.sox) / 25 * dt;
    this.read0(t);
  }
  read0(t) {
    const n = this.n, v = this.val, on = c => bit(this.cmd[c] === 1);
    v[211] = on(201); v[212] = this.fault === "blower" ? 0 : on(202); v[213] = on(203); v[214] = 1; // what the machines report back
    v[101] = this.fault === "probe" ? null : this.sph + 0.012 * n.next();
    v[102] = this.sox + 0.03 * n.next();
    v[103] = this.cn + 1.5 * n.next();
    v[105] = 81 + 1.4 * Math.sin(t / 1800); v[106] = 41 + 2 * Math.sin(t / 2600);
  }
  knows(ch) { return ch in this.val; }
  read(ch) { return ch in this.val ? this.val[ch] : null; }
  hand(ch) { return ch === 101 ? this.ph : ch === 102 ? this.ox : ch === 103 ? this.cn : this.read(ch); }
}

class WaterPlant {
  constructor() {
    this.kwh = 34; this.m3 = 17; this.ntu = 0.6; this.cl = 0.36; this.cmd = {}; this.fault = "";
    this.n = new Noise(11); this.val = {}; this.kw = 0; this.use = 0; this.step(0, 0);
  }
  static faults = [["", "Nothing wrong"], ["mud", "River turns muddy"], ["cloud", "Heavy cloud"], ["sensor", "Cloudiness sensor fails"], ["pump", "River pump won't start"], ["valve", "Fill valve sticks shut"], ["chlorine", "Chlorine runs out"]];
  setFault(f) { this.fault = f; }
  write(ch, v) { this.cmd[ch] = v; }
  step(dt, t) {
    const h = t / 3600 % 24, c = this.cmd, n = this.n;
    const sky = this.fault === "cloud" ? 0.1 : 0.82 + 0.1 * Math.sin(t / 7000);
    this.kw = h > 6.5 && h < 18.7 ? 40 * 0.78 * sky * Math.pow(Math.sin(Math.PI * (h - 6.5) / 12.2), 1.3) : 0;
    const homes = c[301] === 1 ? 0.8 + 4.4 * Math.exp(-Math.pow((h - 20) / 1.9, 2)) + 1.3 * Math.exp(-Math.pow((h - 6.8) / 1.2, 2)) : 0;
    const shops = c[302] === 1 && h > 8 && h < 20 ? 2 : 0;
    const pump = c[303] === 1 && this.fault !== "pump", open = c[304] === 1 && this.fault !== "valve", fill = pump && open;
    this.use = homes + shops;
    const net = this.kw * 0.95 - (this.use + (pump ? 2.6 : 0) + 0.25) / 0.93, before = this.kwh; this.kwh = clamp(before + net * dt / 3600, 0, 60);
    const demand = 0.25 + 1.5 * Math.exp(-Math.pow((h - 7.5) / 1.8, 2)) + 1.8 * Math.exp(-Math.pow((h - 18) / 2, 2));
    this.m3 = clamp(this.m3 + ((fill ? 4 : 0) - demand) * dt / 3600, 0, 25); const drawn = this.m3 > 0 ? demand : 0;
    this.ntu += ((this.fault === "mud" ? 6 : 0.6 + 0.12 * Math.sin(t / 9000)) - this.ntu) * Math.min(1, dt / 900);
    this.cl += ((this.fault === "chlorine" ? 0.02 : 0.36 + 0.05 * Math.sin(t / 8000)) - this.cl) * Math.min(1, dt / 900);
    const v = this.val;
    v[111] = Math.max(0, this.kw * (1 + 0.05 * n.next())); v[112] = this.kwh / 60 * 100; v[113] = Math.max(0, this.use * (1 + 0.06 * n.next()));
    v[114] = this.m3 / 25 * 100; v[115] = this.fault === "sensor" ? null : Math.max(0, this.ntu + 0.5 * n.next()); v[116] = this.cl; v[117] = net > 0 && before >= 60 || net < 0 && before <= 0 ? 0 : net; v[118] = drawn;
    v[401] = bit(c[301] === 1); v[402] = bit(c[302] === 1); v[403] = bit(pump); v[404] = bit(open); // what the machines report back
  }
  knows(ch) { return ch in this.val; }
  read(ch) { return ch in this.val ? this.val[ch] : null; }
  hand(ch) { return ch === 115 ? this.ntu : this.read(ch); }
}

// A plant for diagrams that have no simulation of their own. It knows no channel, so readings show their pretend value and machines do as they're told.
class PretendPlant {
  constructor() { this.fault = ""; }
  static faults = [["", "Nothing wrong"], ["silent", "Every reading goes dead"], ["deaf", "Machines don't obey"]];
  setFault(f) { this.fault = f; } write() {} step() {} knows() { return false; } read() { return null; } hand() { return null; }
}

// Equipment that a person defined in this diagram becomes a kind of part of its own. Its readings come out, its switches go in.
const SHAPES = ["pump", "valve", "blower", "vessel", "tank", "meter", "box"];
function ownKind(d) {
  const set = []; d.reads.forEach((r, j) => set.push(["c" + j, "Channel for " + r.label, 0], ["p" + j, "Pretend value for " + r.label, 0])); d.cmds.forEach((c, j) => set.push(["w" + j, "Command channel for " + c, 0]));
  return { own: d, group: "Equipment", name: d.name, about: "Your own equipment", w: 206, h: Math.max(84, HEAD0 + 14 + Math.max(d.reads.length, d.cmds.length) * 22 + 6), in: d.cmds.map(c => [c, "bit"]), out: d.reads.map(r => [r.label, r.type]), set };
}
const HEAD0 = 26;

// Wide enough for the longest row of a made part, within reason, and how the words on one row share it.
function partWidth(p) { let row = 0; for (let k = 0; k < Math.max(p.in.length, p.out.length); k++) row = Math.max(row, String(p.in[k]?.[0] ?? "").length + String(p.out[k]?.[0] ?? "").length); return Math.min(400, Math.max(216, Math.ceil(row * 6.5) + 46)); }
function partRoom(k, row) { const all = k.w - 30, a = String(k.in[row]?.[0] ?? "").length, b = String(k.out[row]?.[0] ?? "").length; return !a || !b ? [all, all] : [all * a / (a + b) - 4, all * b / (a + b) - 4]; }
// A part that a person made by wiring other parts together. From outside it looks like any other part.
function partKind(p) { return { part: p, group: "My parts", name: p.name, about: p.about || "Made of other parts", w: partWidth(p), h: Math.max(84, HEAD0 + 14 + Math.max(p.in.length, p.out.length) * 22 + 6), in: p.in.map(i => [i[0], i[1]]), out: p.out.map(o => [o[0], o[1]]), set: p.set.map(q => [q[0], q[1], q[2], q[4]]) }; }
function kindsOf(basic, doc) { const cat = { ...basic }; for (const d of doc.types ?? []) cat[d.id] = ownKind(d); for (const p of doc.parts ?? []) cat[p.id] = partKind(p); return cat; }

const PLANTS = { leach: LeachPlant, water: WaterPlant }, plantOf = id => PLANTS[id] ?? PretendPlant;
const has = v => v !== null && v !== undefined;
const num = v => { const x = parseFloat(v); return isNaN(x) ? 0 : x; };
const bit = v => (v ? 1 : 0);
const filled = v => v !== undefined && v !== null && String(v).trim() !== "";

// Opens up every made part, so that only basic parts are left. What was inside "pump1" is called "pump1/name".
// wired: what a person sees at each input. feeds: the basic output that really drives it.
function flatten(doc, cat) {
  const all = {}, basic = [], wires = [];
  const open = (nodes, links, at) => {
    for (const n of nodes) {
      const id = at + n.id, part = cat[n.kind].part, m = at ? { ...n, id, set: { ...n.set } } : n; all[id] = m; if (!part) { basic.push(m); continue; }
      const inner = part.nodes.map(q => ({ ...q, set: { ...q.set } })); for (const [key, , , to] of part.set) for (const t of to) { const [i, k] = t.split("."), q = inner.find(x => x.id === i); if (q) q.set[k] = m.set[key]; }
      open(inner, part.wires, id + "/");
    }
    for (const [a, b] of links) wires.push([at + a, at + b]);
  };
  open(doc.nodes, doc.wires, "");
  const cut = e => { const i = e.lastIndexOf("."); return [e.slice(0, i), +e.slice(i + 1)]; };
  const real = ([id, p]) => { for (let q; (q = all[id] && cat[all[id].kind].part?.out[p]);) { const [i, k] = cut(q[2]); id = id + "/" + i; p = k; } return [id, p]; };
  const wired = {}, feeds = {}; for (const id in all) { wired[id] = cat[all[id].kind].in.map(() => null); feeds[id] = cat[all[id].kind].in.map(() => null); }
  const reach = (id, p, from) => { if (!wired[id] || !(p in wired[id])) return; wired[id][p] = from; feeds[id][p] = real(from); for (const t of cat[all[id].kind].part?.in[p][2] ?? []) { const [i, k] = cut(t); reach(id + "/" + i, k, from); } };
  for (const [a, b] of wires) { const [j, q] = cut(b); reach(j, q, cut(a)); }
  // Every part comes after the ones that feed it.
  const seen = {}, order = [], visit = id => { if (seen[id]) return; seen[id] = 1; for (const s of feeds[id]) if (s && all[s[0]]) visit(s[0]); order.push(all[id]); }; for (const n of basic) visit(n.id);
  return { all, order, wired, feeds, real };
}

// Signals are "yes" (1), "no" (0) or unknown (null). Unknown never turns into yes: it travels along the wires until it reaches a machine, which then goes to its safe side.
const allOf = v => (v.some(x => x === 0) ? 0 : v.some(x => !has(x)) ? null : bit(v.length > 0));
const anyOf = v => (v.some(x => x === 1) ? 1 : v.some(x => !has(x)) ? null : 0);

class Engine {
  constructor(doc, catalog) {
    this.cat = this.base = catalog.kinds; this.doc = doc; this.t = doc.start; this.plant = new (plantOf(doc.plant))(); this.patience = 15;
    this.st = {}; this.out = {}; this.inp = {}; this.log = []; this.alarms = []; this.watch = {}; this.simulated = true; this.compile();
  }
  // Which outputs feed each input, and an order in which every part comes after the parts that feed it.
  compile() {
    this.cat = kindsOf(this.base, this.doc); const f = flatten(this.doc, this.cat); this.all = f.all; this.src = f.wired; this.feeds = f.feeds; this.order = f.order; this.real = f.real;
    for (const id in this.all) { const k = this.cat[this.all[id].kind]; this.st[id] ??= {}; if (this.out[id]?.length !== k.out.length) this.out[id] = k.out.map(() => null); }
    for (const id in this.st) if (!this.all[id]) { delete this.st[id]; delete this.out[id]; delete this.inp[id]; this.alarms = this.alarms.filter(a => a.from !== id && !a.key.startsWith(id + ".")); }
  }
  // Would a wire from a to b make a loop?
  loops(a, b) { const seen = {}, up = id => { if (id === b) return true; if (seen[id]) return false; seen[id] = 1; return (this.src[id] || []).some(s => s && up(s[0])); }; return up(a); }
  value([id, p]) { return this.out[id]?.[p] ?? null; }
  step(dt) {
    this.t += dt; this.plant.step(dt, this.t);
    for (const n of this.order) { const src = this.feeds[n.id], ins = src.map(s => (s ? this.value(s) : null)); this.inp[n.id] = ins; this.out[n.id] = this.eval(n, ins, src, this.st[n.id], dt); }
    for (const id in this.all) { const part = this.cat[this.all[id].kind].part; if (part) { this.inp[id] = this.feeds[id].map(s => (s ? this.value(s) : null)); this.out[id] = part.out.map((_, p) => this.value(this.real([id, p]))); } }
    this.check(dt);
  }
  // Is each machine doing what it was asked, and is each reading alive? One that isn't, for longer than it needs, is an alarm.
  check(dt) {
    const own = this.doc.view?.items ?? []; for (const id in this.watch) if (!own.some(i => i.id === id)) { delete this.watch[id]; this.alarms = this.alarms.filter(a => a.key !== "eq." + id); }
    for (const it of own) {
      const w = (this.watch[it.id] ??= { bad: "", trend: {} }), [vn, vp] = (it.value || ".").split("."); if (it.value) this.record(w.trend, [this.out[vn]?.[+vp] ?? null], [null], this.doc.view.hours ?? 24);
      const c = it.cmd && this.st[it.cmd], asked = c ? c.sent : undefined, ran = !it.run ? null : this.pretends(it.run) ? (this.plant.fault === "deaf" ? 0 : asked ?? null) : this.plant.read(num(it.run));
      w.ran = ran; w.asked = asked; const off = it.run && asked !== undefined && has(ran) && (ran === 1) !== (asked === 1);
      if (!off) { w.since = undefined; if (w.bad) { w.bad = ""; this.clear("eq." + it.id, it.label); } continue; }
      w.since ??= this.t; if (this.t - w.since < Math.max(this.patience, 2 * dt + 1)) continue;
      const verb = it.type === "valve" ? (asked ? "failed to open" : "failed to close") : asked ? "failed to start" : "failed to stop";
      if (w.bad !== verb) { w.bad = verb; this.raise("eq." + it.id, it.label + " " + verb, 1, it.id); }
    }
    for (const n of this.order) {
      if (n.kind !== "reading" && !this.cat[n.kind].own) continue; const s = this.st[n.id], o = this.out[n.id], dead = o.some(v => !has(v)), key = "rd." + n.id;
      if (!dead) { s.lostAt = undefined; if (s.lost) { s.lost = 0; this.clear(key, n.title + " reads again"); } continue; }
      s.lostAt ??= this.t; if (!s.lost && this.t - s.lostAt >= Math.max(60, this.patience)) { s.lost = 1; this.raise(key, n.title + ": " + (s.say || "no signal"), 2, n.id); }
    }
  }
  // The alarm list: each one is active or over, accepted or not, and can be set aside for a while.
  raise(key, text, level, from) { this.say("Alarm: " + text, 1); this.alarms = this.alarms.filter(a => a.key !== key); this.alarms.unshift({ key, text, level, from, t: this.t, active: true, seen: false, aside: 0 }); }
  clear(key, text) { this.say("Cleared: " + text, 0); const a = this.alarms.find(x => x.key === key); if (a) { a.active = false; if (a.seen) this.alarms = this.alarms.filter(x => x !== a); } }
  accept(key) { const a = this.alarms.find(x => x.key === key); if (!a) return; a.seen = true; this.say("Accepted: " + a.text, 0); if (!a.active) this.alarms = this.alarms.filter(x => x !== a); }
  setAside(key, hours) { const a = this.alarms.find(x => x.key === key); if (a) { a.aside = this.t + hours * 3600; this.say("Set aside for " + hours + " h: " + a.text, 0); } }
  live() { return this.alarms.filter(a => a.aside <= this.t).sort((a, b) => a.level - b.level || b.t - a.t); }
  // What a person does: start or stop, try a dose again, take a hand test, hold a machine off.
  order1(id, on) { if (on && this.all[id].kind === "start" && this.inp[id]?.[0] !== 1) return; this.st[id].order = on ? 1 : -1; }
  press(id) { this.order1(id, !this.st[id].run); }
  hold(id, on) { const s = this.st[id]; if (!!s.held === !!on) return; s.held = on ? 1 : 0; this.say((on ? "Held off by hand: " : "Let go of ") + this.all[id].title, 0); }
  say(text, bad) { this.log.unshift({ t: this.t, text, bad }); if (this.log.length > 60) this.log.pop(); }
  // Keeps 240 points for a plot. A short pulse between two points still shows, because "on" is remembered until the next one.
  record(s, ins, src, hours) {
    const every = Math.max(num(hours), 0.05) * 3600 / 240;
    if (s.every !== every || s.width !== ins.length) { s.every = every; s.width = ins.length; s.h = []; s.last = -1e18; s.seen = ins.map(() => 0); }
    ins.forEach((v, j) => { if (v === 1) s.seen[j] = 1; });
    if (this.t - s.last >= every) {
      s.last = this.t; s.h.push([this.t, ...ins.map((v, j) => (src[j] && this.type(src[j]) === "bit" && has(v) ? s.seen[j] : v))]); s.seen = ins.map(() => 0); if (s.h.length > 241) s.h.shift();
    }
  }
  type([id, p]) { return this.cat[this.all[id].kind].out[p][1]; }
  // Unit and decimals of an output.
  unit(id, p) { [id, p] = this.real([id, p]); const m = this.all[id], d = this.cat[m.kind].own?.reads[p]; return d ? { unit: d.unit || "", digits: d.digits ?? 1 } : { unit: m.set.unit || "", digits: num(m.set.digits ?? 1) }; }
  // In a practice run, a channel that the simulation doesn't know shows its pretend value.
  pretends(ch) { return this.simulated && !this.plant.knows(num(ch)); }
  take(ch, pretend) { return !this.pretends(ch) ? this.plant.read(num(ch)) : this.plant.fault === "silent" ? null : num(pretend); }
  eval(n, i, src, s, dt) {
    const g = n.set, t = this.t, v = i[0], own = this.cat[n.kind].own, order = s.order ?? 0; s.order = 0;
    if (own) {
      own.cmds.forEach((c, j) => { if (src[j]) this.plant.write(num(g["w" + j]), i[j] === 1 ? 1 : 0); });
      return own.reads.map((r, j) => { const x = this.take(g["c" + j], g["p" + j]); return r.type === "bit" && has(x) ? bit(x !== 0) : x; });
    }
    switch (n.kind) {
      // A dead, impossible or frozen reading is no reading.
      case "reading": {
        const x = this.take(g.channel, g.pretend); if (!has(x)) { s.say = "no signal"; s.prev = undefined; return [null]; }
        if (x !== s.prev || s.movedAt === undefined) { s.prev = x; s.movedAt = t; }
        if (filled(g.least) && x < num(g.least) || filled(g.most) && x > num(g.most)) { s.say = "reads " + x.toFixed(clamp(num(g.digits), 0, 4)) + ", which can't be right"; return [null]; }
        if (num(g.stuck) > 0 && !this.pretends(g.channel) && t - s.movedAt > num(g.stuck) * 60) { s.say = "hasn't moved for " + g.stuck + " minutes"; return [null]; }
        s.say = ""; return [x];
      }
      case "number": return [s.manual ?? num(g.value)];
      case "toggle": return [bit(s.manual ?? num(g.on))];
      case "alarms": { const known = this.standing(n); return [bit(known.length > 0), bit(known.some(a => !a.seen && a.aside <= t))]; }
      case "entry": {
        const gap = num(g.every) * 3600, h = t / 3600 % 24, shift = h >= num(g.from) && h < num(g.to);
        if (order > 0 || (num(g.auto) === 1 && shift && (s.at === undefined || t - s.at >= gap))) { const r = this.plant.hand(num(g.channel)); if (has(r)) { s.val = r; s.at = t; } }
        const fresh = s.at !== undefined && t - s.at <= gap + 600;
        s.due = s.at === undefined ? 0 : gap - (t - s.at);
        return [s.val ?? null, bit(fresh), bit(!fresh)];
      }
      case "range": { if (!has(v)) return [null, null]; const ok = v >= num(g.lo) && v <= num(g.hi); return [bit(ok), bit(!ok)]; }
      case "switch": {
        const on = num(g.on), off = num(g.off), lost = num(g.lost);
        if (!has(v)) { if (lost === 1) s.on = 1; else if (lost !== 2) { s.on = 0; return [null]; } }
        else if (on <= off) { if (v < on) s.on = 1; else if (v > off) s.on = 0; } else if (v > on) s.on = 1; else if (v < off) s.on = 0;
        return [s.on ?? 0];
      }
      case "dose": {
        s.ph ??= 0; s.n ??= 0; s.since ??= t; s.fault ??= 0;
        if (order > 0) { s.fault = 0; s.n = 0; s.ph = 0; }
        const may = !src[1] || i[1] === 1;
        if (!has(v) || !may || s.fault || v > num(g.max)) { if (!s.fault) s.n = 0; s.ph = 0; s.say = s.fault ? "Gave up. Check the pump" : !has(v) ? "No reading, so no dosing" : may ? "Too high, so no dosing" : "Not allowed now"; return [0, s.fault]; }
        if (s.ph === 0) { if (v < num(g.below)) { s.ph = 1; s.since = t; s.n = 1; } }
        else if (s.ph === 1) { if (t - s.since >= num(g.pulse)) { s.ph = 2; s.since = t; } }
        else if (t - s.since >= num(g.wait)) {
          if (v >= num(g.until)) { s.ph = 0; s.n = 0; }
          else if (s.n >= num(g.tries)) { s.fault = 1; s.ph = 0; }
          else { s.ph = 1; s.since = t; s.n++; }
        }
        s.say = s.fault ? "Gave up. Check the pump" : s.ph === 1 ? "Dosing now, dose " + s.n : s.ph === 2 ? "Waiting, " + Math.max(0, Math.round(num(g.wait) - (t - s.since))) + " s left" : "Holding, no dose needed";
        return [bit(s.ph === 1), s.fault];
      }
      case "hold": {
        const w = v === 1 ? 1 : 0; s.o ??= 0; s.since ??= -1e18;
        if (w !== s.o && t - s.since >= num(g.min) * 60) { s.o = w; s.since = t; }
        s.left = Math.max(0, num(g.min) * 60 - (t - s.since)); return [s.o];
      }
      case "all": return [allOf(i.filter((_, j) => src[j]))];
      case "any": return [anyOf(i.filter((_, j) => src[j]))];
      case "not": return [has(v) ? bit(v !== 1) : null];
      case "maths": {
        if (!has(v) || !has(i[1])) return [null];
        const b = i[1]; return [g.op === "+" ? v + b : g.op === "*" ? v * b : g.op === "/" ? (b === 0 ? null : v / b) : v - b];
      }
      case "start": {
        const ok = v === 1, day = Math.floor((t / 3600 - num(g.at)) / 24); s.run ??= 0; s.day ??= day;
        if (!ok && s.run) { s.run = 0; this.say(n.title + ": stopped, and waits for a person", 0); }
        if (day > s.day) { s.day = day; s.want = bit(num(g.auto) === 1); }
        if (s.want && (t / 3600 - num(g.at)) % 24 > 8) s.want = 0;
        if (order) { s.want = 0; s.run = bit(order > 0 && ok); } else if (s.want && ok) { s.run = 1; s.want = 0; }
        return [s.run];
      }
      case "plot": case "screen": this.record(s, i, src, g.hours); return [];
      // With nothing certain to go on, the machine goes to its safe side.
      case "command": if (src[0]) { const w = s.held ? 0 : has(v) ? bit(v === 1) : bit(num(g.doubt) === 1); if (s.sent !== w) { s.sent = w; s.n = (s.n ?? -1) + 1; } this.plant.write(num(g.channel), w); } return [];
      case "alarm": {
        s.since ??= {}; s.up ??= {}; let ring = 0, unsure = false; s.why = [];
        src.forEach((w, j) => {
          const key = n.id + "." + j, name = this.src[n.id][j]; if (!w) { s.since[j] = null; if (s.up[j]) { s.up[j] = 0; this.alarms = this.alarms.filter(a => a.key !== key); } return; }
          if (i[j] === 0) { s.since[j] = null; if (s.up[j]) { s.up[j] = 0; this.clear(key, this.name(name)); } return; }
          s.since[j] ??= t; if (t - s.since[j] < num(g.after) * 60) return;
          if (!has(i[j])) { unsure = true; return; } // unknown starts no alarm here, because the dead reading behind it has its own. It ends none either.
          if (!s.up[j]) { s.up[j] = 1; this.raise(key, this.name(name), clamp(Math.round(num(g.level)) || 2, 1, 3), this.real(name)[0]); } ring = 1; s.why.push(this.name(name));
        });
        return [ring ? 1 : unsure ? null : 0];
      }
    }
    return [];
  }
  // The alarms that an alarm list counts. They were raised in the turn before, by rules, machines or sensors.
  standing(n) { const level = clamp(Math.round(num(n.set.level)) || 2, 1, 3); return this.alarms.filter(a => a.active && a.level <= level); }
  // Why is this output on or off? Follows the wires back to the readings that decide it.
  why(id, port, depth = 0) {
    [id, port] = this.real([id, port]); const n = this.all[id]; if (!n || depth > 12) return [];
    const g = n.set, s = this.st[id], i = this.inp[id] || [], src = this.feeds[id], v = i[0], on = this.out[id]?.[port] === 1, up = src[0], { unit, digits: dg } = up ? this.unit(up[0], up[1]) : { unit: "", digits: 1 };
    const val = has(v) ? (v.toFixed(clamp(dg, 0, 4)) + " " + unit).trim() : "no reading", line = (ok, text) => [{ ok, text: n.title + ": " + text }];
    switch (n.kind) {
      case "all": { const w = src.map((q, j) => [q, i[j] === 1]).filter(q => q[0]); return (on ? w : w.filter(q => !q[1])).flatMap(q => this.why(q[0][0], q[0][1], depth + 1)); }
      case "any": { const w = src.map((q, j) => [q, i[j] === 1]).filter(q => q[0]); return (on ? w.filter(q => q[1]) : w).flatMap(q => this.why(q[0][0], q[0][1], depth + 1)); }
      case "start": return on ? line(true, "running") : i[0] === 1 ? line(false, "waits for a person to press Start") : line(false, "can't start yet").concat(up ? this.why(up[0], up[1], depth + 1) : []);
      case "range": return line(has(v) && (port === 0) === on, val + ", allowed " + g.lo + " to " + g.hi);
      case "switch": return line(on, val + (num(g.on) <= num(g.off) ? ", on below " + g.on + ", off above " + g.off : ", on above " + g.on + ", off below " + g.off));
      case "entry": return port === 0 ? line(true, "entered by the operator") : line(port === 1 ? on : !on, this.out[id][1] === 1 ? "test in date" : "test is late");
      case "hold": return line(on, on ? "on" : "off").concat(up && !on ? this.why(up[0], up[1], depth + 1) : []);
      case "dose": return line(port === 0 ? !s.fault : on, s.say || "");
      case "alarms": return on ? this.standing(n).filter(a => port === 0 || !a.seen && a.aside <= this.t).map(a => ({ ok: false, text: a.text })) : line(true, "quiet");
      case "alarm": return on ? (s.why || []).map(t => ({ ok: false, text: t })) : has(this.out[id]?.[0]) ? line(true, "quiet") : line(false, "can't tell");
      default: return line(on, on ? "on" : "off");
    }
  }
  name([id, p]) { const m = this.all[id], o = this.cat[m.kind].out; return m.title + (o.length > 1 ? " (" + o[p][0] + ")" : ""); }
}
if (typeof module !== "undefined") module.exports = { Engine, Noise, allOf, anyOf, PLANTS, plantOf, SHAPES, ownKind, partKind, partRoom, kindsOf, flatten, clamp, has, num, bit, filled };
