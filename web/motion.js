// What moves on the plant view, and how fast. Mirrors src/Harmonia.Canvas/Motion.cs.
// Movement is a claim about the plant, so it needs proof. A machine moves only while it reports that it runs, not because it was asked to.
// Water, power and air move only where the diagram names something that proves it, and that proof is known now. Without it, everything stands still.
const UP = 1500, DOWN = 700, TRAVEL = 1000, LAMP = 350, LIGHTS = 900, SETTLE = 300, RING = 1100, BEAT = 700, STALE = 4000, LONGEST = 50;
const WAVES = ["river", "tank", "vessel", "hopper", "inverter", "battery", "taps", "drain"]; // where water, or power, is seen to move
const STORES = ["tank", "battery", "river", "hopper", "end"]; // what holds enough to start from by itself
const SPIN = { pump: 0.0040, blower: 0.0052, beacon: 0.0050, tank: 0.0042, meter: 0.0030, box: 0.0052, solar: 0.0004 }; // radians in a millisecond, at full speed
const toward = (a, b, step) => (a < b ? Math.min(b, a + step) : Math.max(b, a - step)), soft = u => u * u * (3 - 2 * u);
class Motion {
  constructor(view) { this.view = view; this.less = false; this.items = {}; this.pipes = new Map(); this.at = null; this.clock = null; this.clockAt = 0; this.hush = 0; this.fresh = false; this.busy = false; }
  pose(it) { return this.items[it.id] ?? Motion.rest(); }
  flow(p) { return this.pipes.get(p) ?? { fill: 0, tone: 0, pace: 0, phase: 0, wait: 0, fall: 0, share: 0, dir: 1, key: "still" }; }
  // pace: how fast it goes, from 0 to 1. spin: how far it has turned. glow: lit or not. open: a valve's place. level: what a level or a needle shows. swell: how much the water in it moves. ring and beat: a new alarm, and a new reading, from 0 to 1.
  static rest() { return { pace: 0, spin: 0, glow: 0, open: 0, level: null, swell: 0, wave: 0, ring: 1, beat: 1, seen: null, alarm: "", moved: true }; }

  // One picture further. now is a count of milliseconds. Starts, stops and levels follow the clock, however few pictures there are. Only what turns or flows by is held back, so that it never seems to run backwards.
  // running is false while a simulation is paused.
  tick(now, running = true) {
    const first = this.at === null, gone = first ? 0 : Math.max(0, now - this.at), dt = Math.min(gone, LONGEST), V = this.view, less = this.less; this.at = now;
    // The plant's own clock has to go on. When it stops, nobody knows whether what is on the screen is still so.
    if (V.e.t !== this.clock) { this.clock = V.e.t; this.clockAt = now; } this.fresh = running && now - this.clockAt < STALE; const fresh = this.fresh, jump = first || less; let busy = false;
    const loud = V.e.live().some(a => a.active && !a.seen && a.level === 1); this.hush = jump ? (loud ? 1 : 0) : toward(this.hush, loud ? 1 : 0, gone / 500);
    for (const p of V.view.pipes) { const q = this.pipes.get(p) ?? { fill: 0, tone: 0, pace: 0, phase: 0, wait: 0, fall: 0 }; q.was = [q.fill, q.tone, q.pace, q.phase, q.fall, q.key, q.dir].join(); const s = V.runs(p); q.key = s.key; q.share = s.share; q.dir = s.share < 0 ? -1 : 1; this.pipes.set(p, q); }
    for (const p of V.view.pipes) {
      const q = this.pipes.get(p), flows = q.key === "flow" && fresh, wants = flows && !less ? Math.sign(q.share) * (0.3 + 0.7 * Math.abs(q.share)) : 0;
      if (q.key === "lost") { q.fill = q.tone = q.pace = 0; }
      else if (q.key === "full") { q.fill = q.tone = 1; q.pace = 0; }
      else if (jump) { q.fill = q.tone = q.key === "flow" ? 1 : 0; q.pace = first ? wants : 0; }
      else if (q.key === "flow") {
        // Water reaches a pipe after it has run through the one before. A pipe that waits for itself, round a loop, goes after a while anyway.
        const from = p.a.split(".")[0], store = STORES.includes(V.shape(V.item(from))), wait = q.fill === 0 && q.dir > 0 && !store && q.wait < 3000 && V.view.pipes.some(o => o !== p && o.b.split(".")[0] === from && this.pipes.get(o).key === "flow" && this.pipes.get(o).fill < 1);
        q.wait = wait ? q.wait + gone : 0; if (!wait) { q.tone = 1; q.fill = toward(q.fill, 1, gone / clamp(V.long(p) * 3.6, 350, 1300)); } q.pace = flows && q.fill === 1 ? toward(q.pace, wants, gone / 600) : 0;
      } else { q.wait = 0; q.tone = toward(q.tone, 0, gone / 500); if (q.tone === 0) q.fill = 0; q.pace = fresh ? toward(q.pace, 0, gone / 500) : 0; }
      q.fall = q.fill < 1 || q.key === "full" ? 0 : jump ? 1 : toward(q.fall, 1, gone / 350); q.phase += q.pace * dt * 0.045; // it falls out at the end once the pipe is full
      q.moved = q.was !== [q.fill, q.tone, q.pace, q.phase, q.fall, q.key, q.dir].join(); busy ||= q.moved;
    }
    for (const id in this.items) if (!V.item(id)) delete this.items[id];
    for (const p of this.pipes.keys()) if (!V.view.pipes.includes(p)) this.pipes.delete(p);
    for (const it of V.view.items) {
      const q = (this.items[it.id] ??= Motion.rest()), was = [q.pace, q.spin, q.glow, q.open, q.level, q.swell, q.wave, q.ring, q.beat].join(), t = V.shape(it), st = V.state(it), v = V.level(it), a = V.alarm(it), lost = st.key === "lost";
      const goes = fresh && !less && V.proof(it), full = goes ? V.speed(it) : 0; q.pace = !fresh || lost || less ? 0 : first ? full : toward(q.pace, full, gone / (full > q.pace ? UP : DOWN)); q.spin += soft(q.pace) * dt * (SPIN[t] ?? 0);
      const lit = st.on && st.key !== "none" ? 1 : 0; q.glow = lost || jump ? (lost ? 0 : lit) : toward(q.glow, lit, gone / (t === "homes" || t === "shops" ? LIGHTS : LAMP));
      q.open = jump || lost || !it.run ? lit : toward(q.open, lit, gone / TRAVEL);
      const to = has(v) ? v : null; q.level = to === null || q.level === null || jump ? to : Math.abs(to - q.level) < 0.02 * Math.max(1, Math.abs(to)) / 10 ? to : q.level + (to - q.level) * (1 - Math.exp(-gone / SETTLE));
      // Water moves in a tank, a filter or a river while something runs in or out, and at a tap or a drain while something runs to it.
      let stir = 0; if (WAVES.includes(t)) for (const p of V.view.pipes) if (p.a.split(".")[0] === it.id || p.b.split(".")[0] === it.id) stir = Math.max(stir, Math.abs(this.pipes.get(p).pace)); q.swell = !fresh || less ? 0 : first ? Math.min(1, stir * 3) : toward(q.swell, Math.min(1, stir * 3), gone / 600); q.wave += stir > 0 ? (0.4 + 0.6 * stir) * dt * 0.001 : 0;
      const key = a && !a.seen ? a.key + a.t : ""; if (key !== q.alarm) { q.alarm = key; q.ring = key && !jump ? 0 : 1; } q.ring = less ? 1 : Math.min(1, q.ring + gone / RING);
      if (it.type === "gauge") { if (q.beat < 1) q.beat = Math.min(1, q.beat + gone / BEAT); if (fresh && !less && !first && to !== null && to !== q.seen && q.beat === 1) q.beat = 0; if (to === null || less || !fresh) q.beat = 1; q.seen = to; }
      q.moved = was !== [q.pace, q.spin, q.glow, q.open, q.level, q.swell, q.wave, q.ring, q.beat].join() || first; busy ||= q.moved;
    }
    return (this.busy = busy);
  }
}
if (typeof module !== "undefined") module.exports = { Motion, toward, soft };
