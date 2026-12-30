// The panel beside the plant view: alarms, details of one machine, or the tools for arranging the screen.
const btn = (text, act, dim) => { const b = el("button", text); b.type = "button"; b.disabled = !!dim; b.onclick = () => { act(); shownSide = ""; dirty = true; }; return b; };
const machines = () => doc.view.items.filter(i => MACHINES.includes(plant.shape(i)) && (i.cmd || i.run));
function plantDown(ev) {
  const [x, y] = spot(ev), h = ev.button === 1 ? null : plant.hit(x, y); plant.pipe = null;
  if (!h) { plant.sel = null; drag = { what: "pan", x: ev.clientX - view.x, y: ev.clientY - view.y }; }
  else if (h.what === "button") { const n = engine.all[h.it.node]; if (!plant.button(h.it).dim) push(n); drag = null; }
  else if (h.what === "pipe") { plant.sel = null; plant.pipe = h.p; drag = null; }
  else if (h.what === "side") { drag = { what: "pipe", from: h.it.id + "." + h.s }; plant.pull = { a: plant.side(h.it, h.s), b: [x, y] }; }
  else { plant.sel = h.it.id; drag = plant.arrange ? { what: "equip", it: h.it, x: x - h.it.x, y: y - h.it.y, moved: false } : null; }
}
function plantSide() {
  const it = plant.sel && plant.item(plant.sel), live = it ? describe(it) : "", key = ["plant", plant.arrange, plant.sel, plant.arrange ? doc.view.items.length + "/" + doc.view.pipes.indexOf(plant.pipe) + "/" + doc.types.length : live + engine.alarms.map(a => a.key + a.active + a.seen + (a.aside > engine.t)).join()].join("|");
  if (key === shownSide) { if (it && !plant.arrange) freshen(it); return; }
  const kept = document.activeElement?.id; shownSide = key; const s = $("side"); s.replaceChildren();
  if (plant.arrange) arrangeSide(s, it); else if (it) face(s, it); else alarmSide(s);
  if (kept && kept !== document.activeElement?.id && $(kept) && s.contains($(kept))) $(kept).focus();
}
function picker(s, label = "Pick equipment") { const f = el("label", label, "f"), q = el("select"); q.id = "pickeq"; q.add(new Option("None", "")); for (const i of doc.view.items) q.add(new Option(i.label || i.type, i.id)); q.value = plant.sel ?? ""; q.onchange = () => { plant.sel = q.value || null; plant.pipe = null; dirty = true; }; f.append(q); s.append(f); }

function alarmCard(a) {
  const aside = a.aside > engine.t, d = el("div", "", "al l" + a.level + (a.active ? "" : " over")), r = el("div", "", "row"); d.append(el("b", a.text), el("span", clock(a.t) + (a.active ? "" : ", over now") + (a.seen ? ", accepted" : "") + (aside ? ", set aside until " + clock(a.aside) : "")));
  if (!a.seen) r.append(btn("Accept", () => engine.accept(a.key))); if (!aside && a.active) r.append(btn("Set aside 1 h", () => engine.setAside(a.key, 1))); if (aside) r.append(btn("Bring back", () => { a.aside = 0; })); if (r.children.length) d.append(r); return d;
}
function alarmSide(s) {
  const now = engine.live(), away = engine.alarms.filter(a => a.aside > engine.t); s.append(el("h2", now.length ? "Alarms, most urgent first" : "No alarms")); if (!now.length) s.append(el("p", "Try a fault from the list at the top to see one."));
  for (const a of now) s.append(alarmCard(a)); if (away.length) { s.append(el("h3", "Set aside")); for (const a of away) s.append(alarmCard(a)); } s.append(el("p", "Click any equipment to see what it's doing and why.")); picker(s);
}

// What decides the shape of the details panel. Numbers aren't in it: they are put in place without redrawing the buttons.
function describe(it) { const st = plant.state(it), w = engine.watch[it.id] ?? {}; return JSON.stringify([st, w.asked, w.ran, reasons(it).map(r => [r.ok, r.text.split(":")[0]]), it.acts && engine.st[it.acts]?.run, it.acts && engine.inp[it.acts]?.[0], plant.alarm(it)?.key, it.value && has(plant.val(it.value))]); }
const shown = it => { const v = plant.val(it.value), u = plant.unit(it.value); return has(v) ? fmt(v, u.digits) + " " + u.unit : "No data"; };
const ownText = (own, j) => { const r = own.d.reads[j], z = engine.out[own.n.id]?.[j]; return r.label + ": " + (!has(z) ? "no data" : r.type === "bit" ? (z ? "on" : "off") : (fmt(z, r.digits) + " " + r.unit).trim()); };
function freshen(it) { trendIn(it); if (it.value && $("nowv")) $("nowv").textContent = shown(it); const own = plant.own(it); if (own) own.d.reads.forEach((_, j) => { if ($("own" + j)) $("own" + j).textContent = ownText(own, j); }); reasons(it).forEach((r, j) => { if ($("why" + j) && $("why" + j).textContent !== r.text) $("why" + j).textContent = r.text; }); }
function reasons(it) {
  let from = it.cmd && engine.src[it.cmd]?.[0]; const list = []; if (it.cmd && engine.st[it.cmd]?.held) return [{ ok: false, text: "Someone is holding it off by hand" }]; if (!from && it.band) from = [it.band, 0]; if (!from && it.type === "start") from = [it.node, 0]; if (!from) return list;
  for (const r of engine.why(from[0], from[1])) if (!list.some(q => q.text === r.text)) list.push(r); return list;
}
function face(s, it) {
  const st = plant.state(it), w = engine.watch[it.id] ?? {}, own = plant.own(it), a = plant.alarm(it), v = it.value ? plant.val(it.value) : undefined;
  s.append(el("h2", it.label)); if (v !== undefined) { const b = el("p", shown(it), "big" + (has(v) ? "" : " bad2")); b.id = "nowv"; s.append(b); } else if (st.text) s.append(el("p", st.text, "big" + (st.key === "bad" || st.key === "lost" ? " bad2" : "")));
  if (own) own.d.reads.forEach((_, j) => { const q = el("p", ownText(own, j)); q.id = "own" + j; s.append(q); });
  if (it.cmd) s.append(el("p", "The rules ask for " + (w.asked ? "on" : "off") + (it.run ? ". It reports " + (has(w.ran) ? (w.ran ? "on" : "off") : "nothing") + "." : ".")));
  if (it.cmd && engine.st[it.cmd]?.held) s.append(el("p", "This isn't a safety lock. Cut the power at the machine before anyone works on it."));
  if (it.value) { const g = document.createElementNS(NS, "svg"); g.id = "trend"; g.setAttribute("class", "tr"); g.setAttribute("viewBox", "0 0 260 60"); g.setAttribute("preserveAspectRatio", "none"); g.setAttribute("aria-hidden", "true"); s.append(g, el("p", "Last " + (doc.plant === "leach" ? "hour and a half" : "24 hours"))); trendIn(it); }
  if (a) { const live = engine.alarms.find(q => q.key === a.key); s.append(alarmCard(live)); }
  const why = reasons(it); if (why.length) { const on = it.cmd ? w.asked === 1 : why.every(r => r.ok); s.append(el("h3", it.cmd ? (on ? "Why the rules want it on" : "What's holding it off") : on ? "Within its limits" : "What's wrong")); const u = el("ul", "", "why"); why.forEach((r, j) => { const l = el("li", r.text, r.ok ? "" : "no"); l.id = "why" + j; u.append(l); }); s.append(u); }
  const r = el("div", "", "row"), n = it.cmd && engine.all[it.cmd], go = it.acts ?? (it.type === "start" ? it.node : null);
  if (go && engine.all[go]) { const run = engine.st[go].run; r.append(btn(run ? "Stop the plant" : "Start the plant", () => engine.press(go), !run && engine.inp[go]?.[0] !== 1)); }
  if (n) r.append(btn(engine.st[n.id].held ? "Let the rules run it" : "Hold it off", () => engine.hold(n.id, !engine.st[n.id].held)));
  const rule = it.cmd ?? it.node ?? it.value?.split(".")[0]; const top = rule?.split("/")[0]; if (top && scene.node(top)) r.append(btn("Show its rules", () => { scene.sel = top; show("rules"); centre(scene.node(top)); }));
  r.append(btn("Back to alarms", () => { plant.sel = null; })); s.append(r); picker(s, "Other equipment");
}
function centre(n) { const k = scene.kind(n); view.z = Math.max(view.z, 0.8); view.x = svg.clientWidth / 2 - (n.x + k.w / 2) * view.z; view.y = svg.clientHeight / 2 - (n.y + k.h / 2) * view.z; }
function trendIn(it) { const g = $("trend"), s = engine.watch[it.id]?.trend; if (!g || !s) return; const p = new SvgPainter(); scene.spark(p, "var(--l1)", s.h ?? [], 0, 4, 6, 252, 48); g.innerHTML = p.toString(); }

const PALETTE = [["Machines", [["pump", "Pump"], ["blower", "Fan or motor"], ["valve", "Valve"], ["beacon", "Beacon"]]], ["Tanks and vessels", [["tank", "Tank"], ["vessel", "Treatment vessel"], ["hopper", "Hopper"]]], ["Power", [["solar", "Solar panels"], ["inverter", "Inverter"], ["battery", "Battery"], ["homes", "Homes line"], ["shops", "Shops line"]]], ["Water and ends", [["river", "River"], ["taps", "Taps"], ["drain", "Drain"], ["end", "Arrow to elsewhere"]]], ["Readings", [["gauge", "Gauge"], ["trend", "Plot"]]]];
function addItem(type, more = {}, pick = true) {
  let i = 1; while (doc.view.items.some(q => q.id === "e" + i)) i++; const [w, h] = SIZE[type === "own" ? engine.cat[doc.nodes.find(n => n.id === more.node).kind].own.shape : type] ?? SIZE.box, [x, y] = room("plant", w, h + 40, doc.view.items.map(q => { const [c, d] = plant.size(q); return [q.x, q.y, c, d + 40]; }));
  const it = { id: "e" + i, type, x, y, label: PALETTE.flatMap(g => g[1]).find(q => q[0] === type)?.[1] ?? type, ...more }; if (type === "gauge") Object.assign(it, { min: 0, max: 100 }); doc.view.items.push(it); if (pick) { plant.sel = it.id; plant.pipe = null; } shownSide = ""; save(); dirty = true; return it;
}
function removeItem() { if (plant.pipe) { keep(); doc.view.pipes = doc.view.pipes.filter(p => p !== plant.pipe); plant.pipe = null; } else if (plant.sel) { keep(); const id = plant.sel, it = plant.item(id); dropItems(i => i.id === id); if (it.type === "own") { doc.nodes = doc.nodes.filter(n => n.id !== it.node); doc.wires = doc.wires.filter(q => q[0].split(".")[0] !== it.node && q[1].split(".")[0] !== it.node); engine.compile(); } plant.sel = null; } save(); shownSide = ""; dirty = true; }
function arrangeSide(s, it) {
  const outs = t => doc.nodes.flatMap(n => engine.cat[n.kind].out.map((o, j) => [n.id + "." + j, n.title + (engine.cat[n.kind].out.length > 1 ? ", " + o[0] : ""), o[1]])).filter(o => o[2] === t);
  const pace = (x, label = "Its speed follows this reading", top = "That reading at full speed") => { pickOne(label, "e-rate", outs("num"), x.rate, v => { x.rate = v; }); if (x.rate) type(top, "e-full", x.full, v => { x.full = num(v) > 0 ? num(v) : undefined; }); };
  const pickOne = (label, id, list, now, set) => { const f = el("label", label, "f"), q = el("select"); q.id = id; q.add(new Option("Nothing", "")); for (const [v, t] of list) q.add(new Option(t, v)); q.value = now ?? ""; q.onchange = () => { keep(); set(q.value || undefined); save(); shownSide = ""; dirty = true; }; f.append(q); s.append(f); };
  const type = (label, id, now, set) => { const f = el("label", label, "f"), q = el("input"); q.id = id; q.value = now ?? ""; q.onfocus = keep; q.oninput = () => { set(q.value); save(); dirty = true; }; f.append(q); s.append(f); };
  if (plant.pipe) {
    const p = plant.pipe; s.append(el("h2", "Pipe or cable")); pickOne("Carries", "pk", Object.entries(KINDS), p.kind, v => { p.kind = v ?? "water"; }); s.append(el("p", "It shows flow while all of these say they're on:"));
    for (const m of [...machines(), ...doc.view.items.filter(i => plant.own(i)?.d.reads.some(r => r.type === "bit"))]) { const l = el("label", "", "ck"), c = el("input"); c.type = "checkbox"; c.id = "fl-" + m.id; c.checked = p.flow.includes(m.id); c.onchange = () => { keep(); p.flow = p.flow.filter(f => f !== m.id && f !== "!" + m.id); if (c.checked) p.flow.push(m.id); save(); dirty = true; }; l.append(c, m.label + (p.flow.includes("!" + m.id) ? " (flows while it's off)" : "")); s.append(l); }
    pace(p); if (!p.flow.length && !p.rate) s.append(el("p", "Nothing here says whether anything runs through it, so it's drawn full and never moves."));
    const r = el("div", "", "row"); r.append(btn("Remove", removeItem), btn("Done", () => { plant.pipe = null; })); s.append(r); return;
  }
  if (it) {
    const T = plant.shape(it), of = k => doc.nodes.filter(n => n.kind === k).map(n => [n.id, n.title]);
    s.append(el("h2", "Set up this symbol")); type("Name", "e-label", it.label, v => { it.label = v; });
    if (it.type === "own") s.append(el("p", "Its readings and channels are on its box in Rules."));
    else if (MACHINES.includes(T)) { pickOne("Switched by this command", "e-cmd", of("command"), it.cmd, v => { it.cmd = v; }); type("Channel that says it's running", "e-run", it.run, v => { it.run = v.trim() ? num(v) : undefined; }); if (T === "pump" || T === "blower") pace(it); }
    else if (["solar", "inverter", "battery", "tank", "gauge"].includes(T)) { pickOne("Shows this reading", "e-value", outs("num"), it.value, v => { it.value = v; it.node = v?.split(".")[0]; }); if (T === "gauge") { type("Bottom of the scale", "e-min", it.min, v => { it.min = num(v); }); type("Top of the scale", "e-max", it.max, v => { it.max = num(v); }); pickOne("Normal range from this rule", "e-band", of("range"), it.band, v => { it.band = v; }); }
      if (T === "solar" || T === "inverter") type("That reading at full power", "e-full", it.full, v => { it.full = num(v) > 0 ? num(v) : undefined; }); if (T === "battery") pace(it, "Power into it, below 0 when it supplies", "That reading at full power");
      if (T === "tank") { type("Channel that says its stirrer runs", "e-run", it.run, v => { it.run = v.trim() ? num(v) : undefined; it.stir = it.run === undefined ? undefined : 1; }); pickOne("Air comes in from", "e-bub", doc.view.items.filter(i => plant.shape(i) === "blower").map(i => [i.id, i.label]), it.bubbles, v => { it.bubbles = v; }); } }
    else if (T === "trend") pickOne("Shows this plot from Rules", "e-node", of("plot"), it.node, v => { it.node = v; });
    const r = el("div", "", "row"); r.append(btn("Remove", removeItem), btn("Add more", () => { plant.sel = null; })); s.append(r); return;
  }
  s.append(el("h2", "Arrange the plant"), el("p", "Drag equipment to move it, and its pipes follow. Drag from one blue dot to another to join two with a pipe. Click a pipe to change it."));
  s.append(el("h3", "Your own equipment")); const put = (label, act, small) => { const b = el("button", label, "part"); b.type = "button"; b.style.setProperty("--g", "var(--Equipment)"); if (small) b.append(el("small", small)); b.onclick = () => { act(); shownSide = ""; dirty = true; }; s.append(b); };
  put("Define new equipment", defineOwn); for (const t of doc.types) put(t.name, () => { add(t.id); plant.sel = doc.view.items.at(-1).id; }, t.reads.map(r => r.label).concat(t.cmds).join(", ")); for (const [g, list] of PALETTE) { s.append(el("h3", g)); for (const [k, label] of list) put(label, () => { keep(); addItem(k); }); } picker(s);
}

// The form for a new kind of equipment.
$("oreads").innerHTML = [0, 1, 2, 3, 4].map(i => `<div class="grid4"><input id="or${i}" aria-label="Reading ${i + 1}" placeholder="${["Flow", "Pressure", "Running", "", ""][i]}" maxlength="30"><select id="ot${i}" aria-label="Kind of reading ${i + 1}"><option value="num">Number</option><option value="bit">On or off</option></select><input id="ou${i}" aria-label="Unit of reading ${i + 1}" placeholder="unit" maxlength="12"></div>`).join("");
$("ocmds").innerHTML = [0, 1, 2].map(i => `<input id="oc${i}" aria-label="Switch ${i + 1}" placeholder="${["Run", "", ""][i]}" maxlength="30">`).join("");
function defineOwn() { for (const q of $("own").querySelectorAll("input")) q.value = ""; for (const q of $("oreads").querySelectorAll("select")) q.value = "num"; $("os").value = "box"; $("oerr").textContent = ""; $("own").showModal(); }
$("ono").onclick = () => $("own").close();
$("ook").onclick = () => {
  const name = $("on").value.trim(), reads = [0, 1, 2, 3, 4].map(i => ({ label: $("or" + i).value.trim(), type: $("ot" + i).value, unit: $("ou" + i).value.trim(), digits: 1 })).filter(r => r.label), cmds = [0, 1, 2].map(i => $("oc" + i).value.trim()).filter(Boolean);
  if (!name) { $("oerr").textContent = "Give it a name."; return; } if (!reads.length && !cmds.length) { $("oerr").textContent = "Give it at least one reading or switch."; return; }
  const before = snap(), depth = past.length; let i = 1; while (doc.types.some(t => t.id === "own-" + i)) i++; doc.types.push({ id: "own-" + i, name, shape: $("os").value, reads, cmds }); engine.compile(); add("own-" + i); past.length = depth; past.push(before); $("undo").disabled = false; plant.sel = doc.view.items.at(-1).id; $("own").close();
  if (mode === "rules") scene.sel = doc.nodes.at(-1).id; say(name + " is on both screens. Set its channel numbers on its box in Rules."); shownSide = ""; dirty = true;
};
