// Looks a diagram over before it runs. Same steps as src/Harmonia.Canvas/Safety.cs.
// "refuse": it must not switch real machines like this. "warn": it can run, but a person should know.
function inspect(doc, basic) {
  const cat = kindsOf(basic, doc), f = flatten(doc, cat), found = [], add = (level, node, text) => { if (!found.some(x => x.text === text)) found.push({ level, node, text }); };
  const title = id => f.all[id].title, commands = f.order.filter(n => n.kind === "command"), items = doc.view?.items ?? [];
  // Channels: one rule for each machine, and no machine that reads its own order as proof.
  const reads = {}, writes = {}; const use = (map, ch, who, id) => { ch = num(ch); if (ch > 0) (map[ch] ??= []).push([who, id]); };
  for (const n of f.order) { const own = cat[n.kind].own; if (n.kind === "reading") use(reads, n.set.channel, n.title, n.id); if (n.kind === "command") use(writes, n.set.channel, n.title, n.id); if (own) { own.reads.forEach((r, j) => use(reads, n.set["c" + j], n.title, n.id)); own.cmds.forEach((c, j) => use(writes, n.set["w" + j], n.title + ", " + c, n.id)); } }
  for (const i of items) if (i.run) use(reads, i.run, i.label, i.id);
  for (const ch in writes) { const w = writes[ch]; if (w.length > 1) add("refuse", w[1][1], w[0][0] + " and " + w[1][0] + " switch the same machine, on channel " + ch + ". Give one of them another channel, or join the two rules into one command."); if (reads[ch]) add("refuse", w[0][1], w[0][0] + " switches channel " + ch + ", and " + reads[ch][0][0] + " reads the same one. An order can't prove that a machine obeyed. Use the channel of its own running signal."); }
  // Settings that can't work.
  for (const n of f.order) {
    const g = n.set, bad = t => add("refuse", n.id, n.title + ": " + t);
    if (n.kind === "range" && num(g.lo) > num(g.hi)) bad("the lowest allowed is above the highest, so nothing is ever in range.");
    if (n.kind === "switch" && num(g.on) === num(g.off)) bad("it turns on and off at the same level, so the machine would keep switching. Leave a gap between the two.");
    if (n.kind === "dose" && num(g.below) > num(g.until)) bad("it starts dosing above the level where it stops.");
    if (n.kind === "dose" && num(g.until) > num(g.max)) bad("it aims higher than the level it must never dose above.");
    if (n.kind === "entry" && num(g.every) <= 0) bad("say how many hours may pass between two tests.");
    if (n.kind === "reading" && filled(g.least) && filled(g.most) && num(g.least) >= num(g.most)) bad("the lowest you'd believe isn't below the highest, so it could never read.");
  }
  // A dead sensor or a late hand test must never move a machine to its unsafe side. Every such loss is tried against many mixes of everything else.
  const rnd = new Noise(5), flip = () => rnd.next() < 0; const causes = f.order.filter(n => n.kind === "reading" || n.kind === "entry" || cat[n.kind].own?.reads.length);
  const below = id => { const hit = { [id]: 1 }; for (const n of f.order) if (f.feeds[n.id].some(s => s && hit[s[0]])) hit[n.id] = 1; return hit; };
  // An alarm that rings because of the list that it stands in would never end.
  const lists = f.order.filter(n => n.kind === "alarms"), levelOf = n => clamp(Math.round(num(n.set.level)) || 2, 1, 3);
  for (const l of lists) { const fed = below(l.id), self = f.order.find(n => n.kind === "alarm" && fed[n.id] && levelOf(n) <= levelOf(l)); if (self) add("refuse", self.id, self.title + " hangs on " + l.title + ", and it stands in that list itself, so it would never end. Wire " + l.title + " to a beacon or a horn instead."); }
  const settle = (lost, pick, again) => {
    const o = {}, sent = {}; for (const n of f.order) {
      const id = n.id, i = f.feeds[id].map(s => (s ? o[s[0]]?.[s[1]] ?? null : null)), wired = i.filter((_, j) => f.feeds[id][j]), v = i[0], r = (k = 0) => (again && k === 0 && again[id] !== undefined ? again[id] : pick[id][k]), own = cat[n.kind].own;
      if (own) { o[id] = own.reads.map((q, j) => (id === lost ? null : q.type === "bit" ? pick[id][j % 2] : 2)); continue; }
      switch (n.kind) {
        case "reading": o[id] = [id === lost ? null : 2]; break; case "number": o[id] = [2]; break; case "toggle": o[id] = [pick[id][0]]; break;
        case "entry": { const fresh = id === lost ? 0 : again && lost === undefined && again.for === id ? 1 : pick[id][0]; o[id] = [2, fresh, 1 - fresh]; break; }
        case "alarms": o[id] = lost !== undefined && f.all[lost].kind !== "entry" && levelOf(n) >= 2 ? [1, 1] : [pick[id][0], pick[id][1]]; break;
        case "range": o[id] = has(v) ? [r(), 1 - r()] : [null, null]; break;
        case "switch": o[id] = [has(v) ? (num(n.set.lost) === 2 ? pick[id][0] : r()) : num(n.set.lost) === 1 ? 1 : num(n.set.lost) === 2 ? pick[id][0] : null]; break;
        case "dose": o[id] = [has(v) && (!f.feeds[id][1] || i[1] === 1) ? r() : 0, pick[id][1]]; break;
        case "hold": o[id] = [bit(v === 1)]; break; case "all": o[id] = [allOf(wired)]; break; case "any": case "alarm": o[id] = [anyOf(wired)]; break; case "not": o[id] = [has(v) ? 1 - v : null]; break;
        case "maths": o[id] = [has(v) && has(i[1]) ? 2 : null]; break; case "start": o[id] = [v === 1 ? pick[id][0] : 0]; break;
        case "command": o[id] = []; sent[id] = f.feeds[id][0] ? (has(v) ? bit(v === 1) : bit(num(n.set.doubt) === 1)) : null; break; default: o[id] = [];
      }
    }
    return sent;
  };
  for (const c of causes) {
    const hit = below(c.id); if (c.kind !== "entry") for (const l of lists) if (levelOf(l) >= 2) Object.assign(hit, below(l.id)); // a dead sensor raises an alarm by itself
    const mine = commands.filter(n => hit[n.id]); if (!mine.length) continue; const told = {};
    for (let k = 0; k < 96; k++) {
      const pick = {}; for (const n of f.order) pick[n.id] = [bit(flip()), bit(flip())]; const dead = settle(c.id, pick);
      for (let a = 0; a < 6; a++) {
        const again = { for: c.id }; for (const n of f.order) { const b = bit(flip()); if (c.kind !== "entry" && hit[n.id]) again[n.id] = b; } const alive = settle(undefined, pick, again);
        for (const n of mine) { const safe = bit(num(n.set.doubt) === 1); if (!told[n.id] && dead[n.id] === 1 - safe && alive[n.id] === safe) { told[n.id] = 1; add("refuse", n.id, (c.kind === "entry" ? "If the test " + c.title + " is late, " : "If " + c.title + " stops reading, ") + n.title + " could be switched " + (safe ? "off" : "on") + ", and " + (safe ? "on" : "off") + " is its safe side. Unknown must never move a machine to its unsafe side."); } }
      }
    }
  }
  // Things a person should know.
  for (const n of commands) { if (!f.feeds[n.id][0]) add("warn", n.id, n.title + " has nothing wired to it, so nothing switches it."); else if (!items.some(i => i.cmd === n.id && i.run)) add("warn", n.id, "Nothing tells us whether " + n.title + " really runs. Give it a running signal on the plant screen."); }
  // An urgent alarm that only lights up a screen helps nobody who stands at the plant.
  const rings = id => { const hit = below(id); return commands.some(c => hit[c.id]); }, heard = lists.some(l => rings(l.id)), mute = heard ? [] : items.filter(i => i.run && commands.some(c => c.id === i.cmd));
  if (mute.length) add("warn", mute[0].cmd, "If " + mute[0].label + (mute.length === 1 ? "" : mute.length === 2 ? " or " + mute[1].label : " or one of " + (mute.length - 1) + " other machines") + " doesn't obey, only the screens say so. Wire an Alarm list to a beacon or a horn, so that people at the plant know too.");
  for (const n of f.order) if (n.kind === "alarm" && levelOf(n) === 1 && f.feeds[n.id].some(Boolean) && !heard && !rings(n.id)) add("warn", n.id, n.title + " is most urgent, and only the screens say so. Wire it to a beacon or a horn, so that people at the plant know too.");
  const feeds = {}; for (const n of f.order) if (n.kind === "reading") { const hit = below(n.id); feeds[n.id] = commands.some(c => hit[c.id]); if (feeds[n.id] && !(filled(n.set.least) && filled(n.set.most))) add("warn", n.id, n.title + " has no lowest and highest that you'd believe, so a broken wire could pass as a reading."); }
  for (const n of f.order) {
    if (n.kind === "alarm" && !f.feeds[n.id].some(Boolean)) add("warn", n.id, n.title + " has nothing wired to it, so it never rings.");
    if (["range", "switch", "dose", "hold", "not", "start"].includes(n.kind) && !f.feeds[n.id][0]) add("warn", n.id, n.title + " has nothing wired to it.");
    if (n.kind === "maths" && "+-".includes(n.set.op)) { const u = f.feeds[n.id].map(s => { if (!s) return ""; const m = f.all[s[0]], own = cat[m.kind].own?.reads[s[1]]; return own ? own.unit || "" : m.set.unit || ""; }); if (u[0] && u[1] && u[0] !== u[1]) add("warn", n.id, n.title + (n.set.op === "+" ? " adds " : " subtracts ") + u[1] + (n.set.op === "+" ? " to " : " from ") + u[0] + ", which are different units."); }
  }
  return found.sort((a, b) => (a.level === b.level ? 0 : a.level === "refuse" ? -1 : 1));
}

// Makes one part out of several that are wired together. Answers the new part's name on the canvas, or says why it can't.
function makePart(doc, basic, ids, name) {
  const cat = kindsOf(basic, doc), inside = new Set(ids), nodes = doc.nodes.filter(n => inside.has(n.id)), e = s => { const i = s.lastIndexOf("."); return [s.slice(0, i), +s.slice(i + 1)]; };
  if (nodes.length < 2) return { why: "Pick two parts or more to make one of them." }; const screen = nodes.find(n => cat[n.kind].group === "Screens"); if (screen) return { why: screen.title + " is a screen, and screens stay outside. Leave it out and wire it to the new part." };
  // Something outside that sits between two parts inside would leave a loop behind.
  const next = {}; for (const [a, b] of doc.wires) (next[e(a)[0]] ??= []).push(e(b)[0]); const back = {}, reaches = id => { if (inside.has(id)) return true; if (id in back) return back[id]; back[id] = false; return (back[id] = (next[id] ?? []).some(reaches)); };
  for (const n of nodes) for (const m of next[n.id] ?? []) if (!inside.has(m) && reaches(m)) return { why: "Pick " + doc.nodes.find(q => q.id === m).title + " as well. It sits between the parts you picked." };
  let k = 1; while ((doc.parts ?? []).some(p => p.id === "part-" + k)) k++; const x0 = Math.min(...nodes.map(n => n.x)), y0 = Math.min(...nodes.map(n => n.y));
  const p = { id: "part-" + k, name: name || "My part", about: "Made of " + nodes.length + " parts", in: [], out: [], set: [], nodes: nodes.map(n => ({ id: n.id, kind: n.kind, x: n.x - x0, y: n.y - y0, title: n.title, set: { ...n.set } })), wires: doc.wires.filter(([a, b]) => inside.has(e(a)[0]) && inside.has(e(b)[0])).map(w => [...w]) };
  const label = ([id, q]) => { const m = doc.nodes.find(n => n.id === id), o = cat[m.kind].out; return m.title + (o.length > 1 ? " (" + o[q][0] + ")" : ""); }, id = (() => { let i = 1; while (doc.nodes.some(n => n.id === p.id + "-" + i)) i++; return p.id + "-" + i; })(), wires = [];
  for (const [a, b] of doc.wires) {
    const ain = inside.has(e(a)[0]), bin = inside.has(e(b)[0]); if (ain && bin) continue;
    if (!ain && !bin) wires.push([a, b]);
    else if (bin) { const [j, q] = e(b), type = cat[doc.nodes.find(n => n.id === j).kind].in[q][1]; let at = p.in.findIndex(i => i.from === a && i[1] === type); if (at < 0) { at = p.in.length; const port = [label(e(a)), type, []]; port.from = a; p.in.push(port); wires.push([a, id + "." + at]); } p.in[at][2].push(b); }
    else { const [i, q] = e(a); let at = p.out.findIndex(o => o[2] === a); if (at < 0) { at = p.out.length; p.out.push([label([i, q]), cat[doc.nodes.find(n => n.id === i).kind].out[q][1], a]); } wires.push([id + "." + at, b]); }
  }
  // Inputs and outputs that nothing uses yet stay reachable from outside.
  const many = ["all", "any", "alarm"]; for (const n of nodes) { cat[n.kind].in.forEach(([l, t], q) => { if (!many.includes(n.kind) && !doc.wires.some(w => w[1] === n.id + "." + q)) p.in.push([n.title + ", " + l, t, [n.id + "." + q]]); }); cat[n.kind].out.forEach(([, t], q) => { if (!doc.wires.some(w => w[0] === n.id + "." + q) && !p.out.some(o => o[2] === n.id + "." + q)) p.out.push([label([n.id, q]), t, n.id + "." + q]); }); }
  for (const n of nodes) for (const [key, text, dflt, tag] of cat[n.kind].set) p.set.push(["s" + (p.set.length + 1), n.title + ": " + text.charAt(0).toLowerCase() + text.slice(1), n.set[key] ?? dflt, [n.id + "." + key], ...(tag ? [tag] : [])]);
  p.in = p.in.map(i => [i[0], i[1], i[2]]); const set = {}; for (const [key, , v] of p.set) set[key] = v;
  const cx = nodes.reduce((t, n) => t + n.x, 0) / nodes.length, cy = nodes.reduce((t, n) => t + n.y, 0) / nodes.length;
  (doc.parts ??= []).push(p); doc.nodes = doc.nodes.filter(n => !inside.has(n.id)); doc.nodes.push({ id, kind: p.id, x: Math.round(cx / 4) * 4, y: Math.round(cy / 4) * 4, title: p.name, set }); doc.wires = wires;
  // The plant screen keeps showing the same things, now inside the new part.
  const move = r => { if (!r) return r; const i = r.lastIndexOf("."), [a, b] = i > 0 && r.length - i === 2 ? [r.slice(0, i), r.slice(i)] : [r, ""]; return inside.has(a.split("/")[0]) ? id + "/" + a + b : r; };
  for (const i of doc.view?.items ?? []) { for (const q of ["value", "node", "cmd", "band", "acts", "rate"]) if (i[q]) i[q] = move(i[q]); if (i.alarms) i.alarms = i.alarms.map(move); } for (const q of doc.view?.pipes ?? []) if (q.rate) q.rate = move(q.rate);
  return { id, part: p };
}
if (typeof module !== "undefined") module.exports = { inspect, makePart };
