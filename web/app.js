const $ = id => document.getElementById(id), svg = $("c"), NS = "http://www.w3.org/2000/svg";
const C = new Proxy({}, { get: (_, k) => "var(--" + String(k) + ")" });
const store = { get(k) { try { return localStorage.getItem(k); } catch { return null; } }, set(k, v) { try { localStorage.setItem(k, v); } catch { /* private window */ } }, del(k) { try { localStorage.removeItem(k); } catch { /* private window */ } } };
let mode = "plant", plant, looks = {}, itemNo = 1;
let doc, engine, scene, view = { x: 0, y: 0, z: 1 }, playing = true, past = [], drag = null, dirty = true, owed = 0, lastTime = 0, sayTimer = 0, screenId = null, shownSide = "";

// Reads a diagram from text and keeps only what this page knows, so a bad file can't break it.
function read(text) {
  const d = JSON.parse(text); if (!d || d.format !== "harmonia-canvas/1" || !Array.isArray(d.nodes)) throw new Error("This isn't a Harmonia diagram.");
  const text2 = (v, n = 60) => String(v ?? "").slice(0, n), types = (Array.isArray(d.types) ? d.types : []).slice(0, 40).filter(t => t && /^own-[\w-]+$/.test(t.id)).map(t => ({ id: t.id, name: text2(t.name) || "Equipment", shape: SHAPES.includes(t.shape) ? t.shape : "box", reads: (t.reads || []).slice(0, 5).map(r => ({ label: text2(r.label, 30) || "reading", type: r.type === "bit" ? "bit" : "num", unit: text2(r.unit, 12), digits: clamp(num(r.digits ?? 1), 0, 4) })), cmds: (t.cmds || []).slice(0, 3).map(c => text2(c, 30)) }));
  const known = { ...CATALOG.kinds }; for (const t of types) known[t.id] = ownKind(t);
  const parts = []; for (const p of (Array.isArray(d.parts) ? d.parts : []).slice(0, 200)) { const m = readPart(p, known); if (m && !parts.some(q => q.id === m.id)) { parts.push(m); known[m.id] = partKind(m); } }
  const ids = {}, nodes = d.nodes.filter(n => known[n.kind] && /^[\w-]+$/.test(n.id) && !ids[n.id] && (ids[n.id] = n)).map(n => {
    const set = {}; for (const [k, , v] of known[n.kind].set) set[k] = n.set?.[k] ?? v; return { id: n.id, kind: n.kind, x: +n.x || 0, y: +n.y || 0, title: String(n.title ?? known[n.kind].name), set };
  });
  const plantName = text2(d.plant, 40), out = { format: d.format, name: text2(d.name) || "Diagram", plant: plantName, step: plantName === "water" ? 20 : clamp(num(d.step) || 1, 0.1, 60), speed: +d.speed || 20, start: +d.start || 0, warm: Math.min(+d.warm || 0, 400000), nodes, wires: [], types, parts, ...(d.points && typeof d.points === "object" ? { points: d.points } : {}), view: readView(d.view ?? TEMPLATES.find(t => t.plant === plantName)?.view, nodes, types) };
  const e = new Engine(out, CATALOG);
  for (const w of Array.isArray(d.wires) ? d.wires : []) { const a = String(w[0]), b = String(w[1]); if (!bad(e, out, a, b)) { out.wires.push([a, b]); e.compile(); } }
  return out;
}
// Reads one made part. It may hold parts made before it, never itself, and nothing that this page doesn't know.
function readPart(p, known) {
  if (!p || !/^part-[\w-]+$/.test(p.id)) return null; const cut = (v, n = 60) => String(v ?? "").slice(0, n), ends = s => { const i = String(s).lastIndexOf("."); return [String(s).slice(0, i), +String(s).slice(i + 1)]; }, list = v => (Array.isArray(v) ? v : []), ids = {};
  const nodes = list(p.nodes).filter(n => n && known[n.kind] && known[n.kind].group !== "Screens" && /^[\w-]+$/.test(n.id) && !ids[n.id] && (ids[n.id] = 1)).map(n => { const set = {}; for (const [k, , v] of known[n.kind].set) set[k] = n.set?.[k] ?? v; return { id: n.id, kind: n.kind, x: +n.x || 0, y: +n.y || 0, title: cut(n.title ?? known[n.kind].name), set }; });
  const kind = id => known[nodes.find(n => n.id === id)?.kind], out = s => { const [i, q] = ends(s); return kind(i)?.out[q]?.[1]; }, into = s => { const [i, q] = ends(s); return kind(i)?.in[q]?.[1]; }, wires = [], up = (from, to) => from === to || wires.some(w => ends(w[1])[0] === from && up(ends(w[0])[0], to));
  for (const w of list(p.wires)) { const a = String(w?.[0]), b = String(w?.[1]), o = out(a), i = into(b); if (o && i && (i === "any" || i === o) && !up(ends(a)[0], ends(b)[0]) && !wires.some(q => q[1] === b)) wires.push([a, b]); }
  const type = t => (t === "num" || t === "bit" ? t : "any"), has2 = t => { const i = String(t).lastIndexOf("."), k = kind(String(t).slice(0, i)); return k && k.set.some(q => q[0] === String(t).slice(i + 1)); };
  return { id: p.id, name: cut(p.name) || "My part", about: cut(p.about, 200), in: list(p.in).map(i => [cut(i?.[0]), type(i?.[1]), list(i?.[2]).map(String).filter(into)]), out: list(p.out).filter(o => out(o?.[2])).map(o => [cut(o[0]), type(o[1]), String(o[2])]), set: list(p.set).filter(q => /^s\d+$/.test(q?.[0])).map(q => [q[0], cut(q[1], 90), q[2] ?? "", list(q[3]).map(String).filter(has2), ...(q[4] === "in" || q[4] === "out" ? [q[4]] : [])]), nodes, wires };
}
// Keeps equipment whose kind this page can draw, and pipes that join two of them.
function readView(v, nodes, types) {
  const has2 = id => nodes.some(n => n.id === id), items = [], str = (x, n = 60) => (x === undefined ? undefined : String(x).slice(0, n));
  for (const i of v?.items ?? []) {
    if (!i || !/^[\w-]+$/.test(i.id) || items.some(q => q.id === i.id) || !(SIZE[i.type] || i.type === "own") || i.type === "own" && !has2(i.node)) continue;
    const o = { id: i.id, type: i.type, x: +i.x || 0, y: +i.y || 0, label: str(i.label ?? "") }; for (const k of ["value", "cmd", "band", "node", "at", "bubbles", "acts", "rate"]) if (typeof i[k] === "string" && /^[\w./-]+$/.test(i[k])) o[k] = i[k];
    for (const k of ["run", "min", "max", "lo", "hi", "full", "stir", "slurry"]) if (i[k] !== undefined && i[k] !== "") o[k] = num(i[k]); if (Array.isArray(i.alarms)) o.alarms = i.alarms.map(String); if (num(v.look) < 2) regrow(o, o.type === "own" ? types.find(t => t.id === nodes.find(n => n.id === o.node).kind)?.shape : o.type); items.push(o);
  }
  const ok = e => typeof e === "string" && /^[\w-]+\.[lrtb]$/.test(e) && items.some(i => i.id === e.split(".")[0]);
  return { look: 2, ...(num(v?.hours) > 0 ? { hours: num(v.hours) } : {}), items, pipes: (v?.pipes ?? []).filter(p => p && ok(p.a) && ok(p.b)).map(p => ({ a: p.a, b: p.b, kind: KINDS[p.kind] ? p.kind : "water", flow: (p.flow ?? []).map(String), ...(typeof p.rate === "string" && /^[\w./-]+$/.test(p.rate) ? { rate: p.rate } : {}), ...(num(p.full) > 0 ? { full: num(p.full) } : {}) })) };
}
const KINDS = { water: "Water", power: "Power", air: "Air", lime: "Lime or powder", slurry: "Slurry" };
// Why two ports can't be joined, or an empty string when they can.
function bad(e, d, a, b) {
  const [i, p] = a.split("."), [j, q] = b.split("."), m = d.nodes.find(n => n.id === i), n = d.nodes.find(x => x.id === j), o = m && e.cat[m.kind].out[+p], k = n && e.cat[n.kind].in[+q];
  if (!o || !k) return "Those two don't join."; if (k[1] !== "any" && k[1] !== o[1]) return k[1] === "bit" ? "That input takes on or off, not a number." : "That input takes a number, not on or off.";
  return e.loops(i, j) ? "That would make a loop." : "";
}
const snap = () => JSON.stringify([doc.nodes, doc.wires, doc.view, doc.types, doc.parts]);
const save = () => store.set("harmonia:" + doc.plant, JSON.stringify(doc));
const keep = () => { past.push(snap()); if (past.length > 60) past.shift(); $("undo").disabled = false; };
const changed = () => { engine.compile(); lookOver(); save(); dirty = true; shownSide = ""; };
// What can't be safe on a real plant, and what a person should know.
let found = []; function lookOver() { found = inspect(doc, CATALOG.kinds); }
function say(t) { $("say").textContent = t; $("say").hidden = false; clearTimeout(sayTimer); sayTimer = setTimeout(() => { $("say").hidden = true; }, 3500); }

function open(d) {
  doc = d; engine = new Engine(doc, CATALOG); for (let i = 0; i < doc.warm / doc.step; i++) engine.step(doc.step); engine.log = []; engine.alarms = engine.alarms.filter(a => a.active);
  scene = new Scene(engine); plant = new PlantView(engine); plant.plotter = scene; plant.motion = new Motion(plant); backed = ""; plant.arrange = $("arrange").getAttribute("aria-pressed") === "true"; looks = {}; past = []; $("undo").disabled = true; owed = 0; shownSide = "";
  lookOver(); $("fault").innerHTML = ""; for (const [v, t] of plantOf(doc.plant).faults) $("fault").add(new Option(t, v)); $("speed").value = String(doc.speed);
  for (const b of $("plants").children) b.setAttribute("aria-pressed", String(b.dataset.p === doc.plant)); store.set("harmonia:last", doc.plant); frame(); dirty = true;
}
const template = p => read(JSON.stringify(TEMPLATES.find(t => t.plant === p) ?? TEMPLATES[0]));
function load(p) { let d = null; try { const t = store.get("harmonia:" + p); if (t) d = read(t); } catch { d = null; } open(d || template(p)); }
// Shows all of it. On a phone that would be too small to read, so there it starts close by, at the machine that a person starts, or else at a tank. Fit shows all of it there too.
function frame(all = false) {
  const [a, b, c, d] = (mode === "plant" ? plant : scene).bounds(), w = svg.clientWidth || 900, h = svg.clientHeight || 600, full = Math.min(w / (c - a + 60), (h - 70) / (d - b + 40)), near = mode === "plant" && full < 0.55 && all !== true && (doc.view.items.find(i => i.acts) ?? doc.view.items.find(i => plant.shape(i) === "tank"));
  view.z = clamp(full, all === true ? 0.2 : 0.55, 1.2); view.x = near ? w * 0.45 - (near.x + 60) * view.z : full < view.z ? 16 - a * view.z : (w - (c - a) * view.z) / 2 - a * view.z; view.y = near ? h * 0.55 - (near.y + 54) * view.z : 54 - b * view.z; dirty = true;
}

for (const t of TEMPLATES) { const b = document.createElement("button"); b.type = "button"; b.textContent = t.name; b.dataset.p = t.plant; b.onclick = () => load(t.plant); $("plants").append(b); }

// The plant is painted on a canvas. What never moves is kept as a picture and copied, so that a moving pump costs little more than the pump.
const sheet = $("p"), ink = sheet.getContext("2d"), backing = document.createElement("canvas"), css = document.querySelector("style").textContent, night = matchMedia("(prefers-color-scheme: dark)"); let paints = {}, backed = "", tookMs = 0, fps = 60;
function colours() { const root = document.documentElement.dataset, dark = root.theme ? root.theme === "dark" : night.matches, calm = root.look === "calm"; return (paints[dark + "" + calm] ??= coloursOf(css, dark, calm)); }
function plantPaint(now) {
  const w = svg.clientWidth, h = svg.clientHeight, dpr = Math.min(window.devicePixelRatio || 1, 2), P = colours(), family = '"IBM Plex Sans", system-ui, sans-serif', start = performance.now(), V = plant.view; if (!w || !h) return;
  for (const c of [sheet, backing]) if (c.width !== Math.round(w * dpr) || c.height !== Math.round(h * dpr)) { c.width = Math.round(w * dpr); c.height = Math.round(h * dpr); backed = ""; }
  const at = g => g.setTransform(dpr * view.z, 0, 0, dpr * view.z, dpr * view.x, dpr * view.y), key = [view.x, view.y, view.z, P.dark, P.calm, plant.sel, plant.arrange, plant.pull?.b, V.pipes.indexOf(plant.pipe), ...V.items.map(i => [i.x, i.y, plant.shape(i), i.at, i.stir, i.bubbles].join()), ...V.pipes.map(q => q.a + q.b + q.kind)].join("|");
  if (key !== backed) { backed = key; const g = backing.getContext("2d"); g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, backing.width, backing.height); at(g); plant.back(new CanvasPainter(g, family), P); }
  ink.setTransform(1, 0, 0, 1, 0, 0); ink.clearRect(0, 0, sheet.width, sheet.height); ink.drawImage(backing, 0, 0); at(ink); const p = new CanvasPainter(ink, family), m = plant.motion;
  for (const q of V.pipes) plant.pipeLive(p, P, q, m); for (const it of V.items) plant.live(p, P, it, m); for (const it of V.items) plant.words(p, P, it); for (const it of V.items) plant.marks(p, P, it, m, now);
  // On a slow device it makes fewer pictures, so that there is always time left for readings, alarms and fingers.
  tookMs += (performance.now() - start - tookMs) * 0.1; fps = tookMs > 14 ? 15 : tookMs > 7 ? 30 : 60;
}
function paint() {
  const w = svg.clientWidth, h = svg.clientHeight, z = view.z, g = 24 * z, rows = mode !== "plant"; sheet.hidden = rows; const p = new SvgPainter(); if (rows) scene.draw(p, C); else plantPaint(lastTime);
  $("stage").style.background = !rows && plant.arrange ? `radial-gradient(circle at 2px 2px, var(--dots) 1.3px, transparent 1.7px) ${view.x}px ${view.y}px / ${g}px ${g}px` : "";
  svg.innerHTML = `<defs><pattern id="dots" width="${g}" height="${g}" patternUnits="userSpaceOnUse" x="${view.x % g}" y="${view.y % g}"><circle cx="2" cy="2" r="1.3" fill="var(--dots)"/></pattern></defs>${rows ? `<rect width="${w}" height="${h}" fill="url(#dots)"/>` : ""}<g transform="translate(${view.x} ${view.y}) scale(${z})">${p}</g>`;
  const day = Math.floor(engine.t / 86400) + 1; $("when").textContent = "Day " + day + ", " + clock(engine.t) + ". Made-up readings. No plant is connected.";
  const latest = engine.log.slice(0, 3); $("log").hidden = !latest.length || mode === "plant" && !plant.sel && !plant.arrange; $("log").replaceChildren(list(latest)); side(); if (screenId) full();
}
function list(rows) { const u = document.createElement("ul"); for (const r of rows) { const l = document.createElement("li"); l.textContent = clock(r.t) + "  " + r.text; if (r.bad) l.className = "bad"; u.append(l); } return u; }
const el = (tag, text, cls) => { const e = document.createElement(tag); if (text) e.textContent = text; if (cls) e.className = cls; return e; };

// The panel shows the parts you can add, or the settings of the picked part.
function side() {
  if (mode === "plant") { plantSide(); return; }
  const n = scene.sel && scene.node(scene.sel), key = doc.plant + (n ? n.id : "") + doc.nodes.length + "/" + [...scene.group].join(); if (key === shownSide) return; shownSide = key; const s = $("side"); s.replaceChildren();
  const pickF = el("label", "Pick a part", "f"), pick = el("select"); pick.id = "pick"; pick.add(new Option("None", "")); for (const m of doc.nodes) pick.add(new Option(m.title, m.id)); pick.value = n ? n.id : ""; pick.onchange = () => { scene.sel = pick.value || null; scene.wire = null; dirty = true; }; pickF.append(pick);
  if (scene.group.size) { groupSide(s); return; }
  if (!n) {
    for (const [level, title] of [["refuse", "Fix before it can run a real plant"], ["warn", "Worth knowing"]]) { const some = found.filter(f => f.level === level); if (some.length) s.append(el("h3", title)); for (const f of some) { const b = el("button", f.text, "find " + level); b.type = "button"; b.onclick = () => { const top = String(f.node).split("/")[0]; if (scene.node(top)) { scene.sel = top; centre(scene.node(top)); } dirty = true; }; s.append(b); } }
    s.append(el("h2", "Add a part"), el("p", "Click one to put it on the canvas. Drag from a dot on its right side to a dot on another part's left side to wire them. Hold Shift and click several parts to make one part of them."));
    for (const grp of [...CATALOG.groups, "My parts", "Equipment"].filter(g => g !== "My parts" || doc.parts?.length)) { s.append(el("h3", grp === "Equipment" ? "Your own equipment" : grp)); if (grp === "Equipment") { const b = el("button", "Define new equipment", "part"); b.type = "button"; b.style.setProperty("--g", "var(--Equipment)"); b.onclick = defineOwn; s.append(b); } for (const [k, d] of Object.entries(engine.cat)) if (d.group === grp) { const b = el("button", d.name, "part"); b.type = "button"; b.style.setProperty("--g", "var(--" + grp + ")"); b.append(el("small", d.about)); b.onclick = () => add(k); s.append(b); } }
    s.append(pickF); return;
  }
  const k = scene.kind(n); s.append(el("h2", k.name), el("p", k.about + "."), pickF);
  const field = (label, value, id, on) => { const f = el("label", label, "f"), i = el("input"); i.id = id; i.value = value; i.oninput = () => { on(i.value); save(); dirty = true; }; i.onfocus = keep; f.append(i); s.append(f); };
  field("Name", n.title, "f-title", v => { n.title = v; });
  for (const [key2, label, dflt] of k.set) field(label, n.set[key2], "f-" + key2, v => { n.set[key2] = typeof dflt === "number" && v.trim() !== "" && !isNaN(+v) ? +v : v; engine.compile(); lookOver(); });
  const r = el("div", "", "row"), del = el("button", "Remove"), more = el("button", "Add another part"); del.type = more.type = "button"; del.onclick = remove; more.onclick = () => { scene.sel = null; dirty = true; }; r.append(more, del); s.append(r);
}
// Several parts picked together can become one.
function groupSide(s) {
  s.append(el("h2", scene.group.size + " parts picked"), el("p", "Make one part of them, and use it again as often as you like. Its inputs, outputs and settings come from the parts inside.")); const f = el("label", "Name of the new part", "f"), i = el("input"); i.id = "g-name"; i.maxLength = 60; f.append(i); s.append(f);
  s.append(btn("Make one part of these", () => { const before = snap(), r = makePart(doc, CATALOG.kinds, [...scene.group], $("g-name").value.trim()); if (r.why) { say(r.why); return; } past.push(before); $("undo").disabled = false; scene.group.clear(); scene.sel = r.id; changed(); say("Made. It's under My parts now, ready to use again."); }), btn("Leave them as they are", () => { scene.group.clear(); }));
}
// The next free channel for a sensor or a machine. Nobody has to think of one.
const newChannel = () => { const used = [100]; for (const n of doc.nodes) for (const [k, , , tag] of engine.cat[n.kind].set) if (tag) used.push(num(n.set[k])); for (const i of doc.view.items) used.push(num(i.run)); return Math.max(...used.filter(c => c < 1000)) + 1; };
// The nearest empty place to the middle of a view, so that a new part doesn't land on top of another.
function room(which, w, h, taken) {
  const v = mode === which ? view : looks[which] ?? { x: 0, y: 0, z: 1 }, mx = Math.round(((svg.clientWidth / 2 - v.x) / v.z - w / 2) / 4) * 4, my = Math.round(((svg.clientHeight / 2 - v.y) / v.z - h / 2) / 4) * 4;
  const free = (x, y) => taken.every(([a, b, c, d]) => x + w + 20 < a || a + c + 20 < x || y + h + 20 < b || b + d + 20 < y);
  for (let r = 0; r < 60; r++) for (let q = 0; q < Math.max(1, r * 8); q++) { const u = q / Math.max(1, r * 8) * Math.PI * 2, x = mx + Math.round(Math.cos(u) * r * 9) * 4, y = my + Math.round(Math.sin(u) * r * 7) * 4; if (free(x, y)) return [x, y]; }
  return [mx, my];
}
function add(kind) {
  keep(); const k = engine.cat[kind], set = {}; let ch = newChannel(); for (const [a, , v, tag] of k.set) set[a] = tag ? ch++ : v; let i = 1; while (doc.nodes.some(n => n.id === kind + i)) i++;
  const [x, y] = room("rules", k.w, k.h, doc.nodes.map(n => [n.x, n.y, scene.kind(n).w, scene.tall(n)]));
  doc.nodes.push({ id: kind + i, kind, x, y, title: k.name, set }); scene.sel = kind + i; if (k.own) addItem("own", { node: kind + i, label: k.name }, false); changed(); return kind + i;
}
function remove() {
  if (scene.wire) { keep(); doc.wires = doc.wires.filter(w => w !== scene.wire); scene.wire = null; changed(); return; }
  if (!scene.sel) return; keep(); const id = scene.sel; doc.nodes = doc.nodes.filter(n => n.id !== id); doc.wires = doc.wires.filter(w => w[0].split(".")[0] !== id && w[1].split(".")[0] !== id); scene.sel = null; dropItems(i => i.type === "own" && i.node === id); changed();
}
function dropItems(test) { const gone = doc.view.items.filter(test).map(i => i.id); doc.view.items = doc.view.items.filter(i => !gone.includes(i.id)); doc.view.pipes = doc.view.pipes.filter(p => !gone.includes(p.a.split(".")[0]) && !gone.includes(p.b.split(".")[0])); for (const p of doc.view.pipes) p.flow = p.flow.filter(f => !gone.includes(f.replace("!", ""))); }
function undo() { const p = past.pop(); if (!p) return; [doc.nodes, doc.wires, doc.view, doc.types, doc.parts] = JSON.parse(p); scene.group.clear(); scene.sel = scene.wire = plant.sel = plant.pipe = null; $("undo").disabled = !past.length; changed(); }
function push(n) {
  if (n.kind === "entry") { keep(); if (num(n.set.auto)) n.set.auto = 0; else { n.set.auto = 1; engine.press(n.id); } shownSide = ""; save(); }
  else if (n.kind === "toggle") { keep(); n.set.on = num(n.set.on) ? 0 : 1; shownSide = ""; save(); }
  else if (n.kind === "screen") { screenId = n.id; full(true); $("full").showModal(); }
  else engine.press(n.id);
  dirty = true;
}

/*PLANTSIDE*/
// Pointer work: drag parts, pull wires, slide numbers, or move the canvas.
const spot = ev => { const r = svg.getBoundingClientRect(); return [(ev.clientX - r.left - view.x) / view.z, (ev.clientY - r.top - view.y) / view.z]; }, fingers = new Map();
svg.addEventListener("pointerdown", ev => {
  if (ev.button > 1) return; svg.focus({ preventScroll: true }); svg.setPointerCapture(ev.pointerId); fingers.set(ev.pointerId, [ev.clientX, ev.clientY]);
  if (fingers.size === 2) { const [a, b] = [...fingers.values()]; drag = { what: "pinch", d: Math.hypot(a[0] - b[0], a[1] - b[1]), z: view.z }; scene.pull = null; return; }
  if (mode === "plant") { plantDown(ev); dirty = true; return; }
  const [x, y] = spot(ev), h = ev.button === 1 ? null : scene.hit(x, y); scene.wire = null;
  if (ev.shiftKey && h?.what === "node") { if (scene.sel) { scene.group.add(scene.sel); scene.sel = null; } if (!scene.group.delete(h.n.id)) scene.group.add(h.n.id); drag = null; dirty = true; return; } if (scene.group.size) scene.group.clear();
  if (!h) { scene.sel = null; drag = { what: "pan", x: ev.clientX - view.x, y: ev.clientY - view.y }; }
  else if (h.what === "wire") { scene.sel = null; scene.wire = h.w; drag = null; }
  else if (h.what === "button") { push(h.n); drag = null; }
  else if (h.what === "slide") { keep(); scene.sel = h.n.id; drag = { what: "slide", n: h.n }; slide(x); }
  else if (h.what === "out") { drag = { what: "pull", end: h.n.id + "." + h.i }; scene.pull = { from: "out", a: outPort(h.n, h.i, scene.kind(h.n)), b: [x, y] }; }
  else if (h.what === "in") {
    const end = h.n.id + "." + h.i, w = doc.wires.find(q => q[1] === end);
    if (w) { keep(); doc.wires = doc.wires.filter(q => q !== w); changed(); const [i, p] = w[0].split("."), m = scene.node(i); drag = { what: "pull", end: w[0], kept: true }; scene.pull = { from: "out", a: outPort(m, +p, scene.kind(m)), b: [x, y] }; }
    else { drag = { what: "pull", end, back: true }; scene.pull = { from: "in", a: inPort(h.n, h.i), b: [x, y] }; }
  } else { scene.sel = h.n.id; drag = { what: "node", n: h.n, x: x - h.n.x, y: y - h.n.y, moved: false }; const i = doc.nodes.indexOf(h.n); doc.nodes.push(...doc.nodes.splice(i, 1)); }
  dirty = true;
});
function slide(x) { const n = drag.n, t = scene.track(n), a = num(n.set.min), b = num(n.set.max), d = clamp(num(n.set.digits), 0, 4); n.set.value = +(a + clamp((x - t.x) / t.w, 0, 1) * (b - a)).toFixed(d); shownSide = ""; }
svg.addEventListener("pointermove", ev => {
  if (fingers.has(ev.pointerId)) fingers.set(ev.pointerId, [ev.clientX, ev.clientY]);
  const [x, y] = spot(ev);
  if (!drag && mode === "plant") { const h = plant.hit(x, y); svg.style.cursor = !h ? "grab" : plant.arrange && h.what === "item" ? "move" : h.what === "side" ? "crosshair" : "pointer"; return; }
  if (!drag) { const h = scene.hit(x, y); svg.style.cursor = !h ? "grab" : h.what === "node" ? "move" : h.what === "in" || h.what === "out" ? "crosshair" : "pointer"; return; }
  if (drag.what === "pan") { view.x = ev.clientX - drag.x; view.y = ev.clientY - drag.y; }
  else if (drag.what === "pinch" && fingers.size === 2) { const [a, b] = [...fingers.values()]; zoom(drag.z * Math.hypot(a[0] - b[0], a[1] - b[1]) / drag.d / view.z, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2); }
  else if (drag.what === "node") { if (!drag.moved) { keep(); drag.moved = true; } drag.n.x = Math.round((x - drag.x) / 4) * 4; drag.n.y = Math.round((y - drag.y) / 4) * 4; }
  else if (drag.what === "equip") { if (!drag.moved) { keep(); drag.moved = true; } drag.it.x = Math.round((x - drag.x) / 4) * 4; drag.it.y = Math.round((y - drag.y) / 4) * 4; }
  else if (drag.what === "pipe") plant.pull.b = [x, y];
  else if (drag.what === "slide") slide(x); else if (drag.what === "pull") scene.pull.b = [x, y];
  dirty = true;
});
function up(ev) {
  fingers.delete(ev.pointerId); if (!drag) return; const d = drag; drag = null;
  if (d.what === "pull") {
    scene.pull = null; const [x, y] = spot(ev), h = scene.hit(x, y);
    if (h && h.what === (d.back ? "out" : "in")) { const a = d.back ? h.n.id + "." + h.i : d.end, b = d.back ? d.end : h.n.id + "." + h.i, why = bad(engine, doc, a, b); if (why) say(why); else { if (!d.kept) keep(); doc.wires = doc.wires.filter(w => w[1] !== b); doc.wires.push([a, b]); changed(); } }
  }
  if (d.what === "pipe") { plant.pull = null; const [x, y] = spot(ev), h = plant.hit(x, y); if (h?.what === "side" && h.it.id !== d.from.split(".")[0]) { keep(); const m = [d.from.split(".")[0], h.it.id].filter(i => MACHINES.includes(plant.item(i).type)); plant.pipe = { a: d.from, b: h.it.id + "." + h.s, kind: "water", flow: m }; doc.view.pipes.push(plant.pipe); plant.sel = null; shownSide = ""; save(); } else say("Drop it on another blue dot to join the two."); }
  if (d.what === "node" && d.moved || d.what === "slide" || d.what === "equip" && d.moved) save(); dirty = true;
}
svg.addEventListener("pointerup", up); svg.addEventListener("pointercancel", up);
function zoom(f, cx, cy) { const r = svg.getBoundingClientRect(), px = cx - r.left, py = cy - r.top, z = clamp(view.z * f, 0.2, 2.5), q = z / view.z; view.x = px - (px - view.x) * q; view.y = py - (py - view.y) * q; view.z = z; dirty = true; }
svg.addEventListener("wheel", ev => { ev.preventDefault(); if (ev.ctrlKey || !ev.deltaX && Math.abs(ev.deltaY) >= 40 || ev.metaKey) zoom(Math.exp(-ev.deltaY * 0.0016), ev.clientX, ev.clientY); else { view.x -= ev.deltaX; view.y -= ev.deltaY; dirty = true; } }, { passive: false });
const mid = f => { const r = svg.getBoundingClientRect(); zoom(f, r.left + r.width / 2, r.top + r.height / 2); }; $("zi").onclick = () => mid(1.25); $("zo").onclick = () => mid(0.8); $("zf").onclick = () => frame(true);
svg.addEventListener("keydown", ev => {
  if (mode === "plant") { const it = plant.sel && plant.item(plant.sel), k = { ArrowLeft: [-8, 0], ArrowRight: [8, 0], ArrowUp: [0, -8], ArrowDown: [0, 8] }[ev.key]; if (k && it && plant.arrange) { keep(); it.x += k[0]; it.y += k[1]; save(); } else if (k) { view.x -= k[0] * 5; view.y -= k[1] * 5; } else if ((ev.key === "Delete" || ev.key === "Backspace") && plant.arrange) removeItem(); else if (ev.key === "Escape") plant.sel = plant.pipe = null; else return; ev.preventDefault(); dirty = true; return; }
  const n = scene.sel && scene.node(scene.sel), k = { ArrowLeft: [-8, 0], ArrowRight: [8, 0], ArrowUp: [0, -8], ArrowDown: [0, 8] }[ev.key];
  if (k && n) { keep(); n.x += k[0]; n.y += k[1]; save(); } else if (k) { view.x -= k[0] * 5; view.y -= k[1] * 5; } else if (ev.key === "Delete" || ev.key === "Backspace") remove(); else if (ev.key === "Escape") { scene.sel = scene.wire = null; scene.group.clear(); } else if ((ev.key === "Enter" || ev.key === " ") && n && scene.button(n)) push(n); else return;
  ev.preventDefault(); dirty = true;
});
document.addEventListener("keydown", ev => { if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === "z" && !/INPUT|TEXTAREA/.test(ev.target.tagName)) { ev.preventDefault(); undo(); } });

$("undo").onclick = undo; $("play").onclick = () => { playing = !playing; $("play").textContent = playing ? "Pause" : "Run"; };
$("speed").onchange = ev => { doc.speed = +ev.target.value; save(); }; $("fault").onchange = ev => { engine.plant.setFault(ev.target.value); dirty = true; };
$("reset").onclick = () => { store.set("harmonia:before", JSON.stringify(doc)); store.del("harmonia:" + doc.plant); const old = snap(); open(template(doc.plant)); past = [old]; $("undo").disabled = false; say("Back to the first diagram. Undo brings yours back."); };
$("copy").onclick = () => { const t = JSON.stringify(doc, null, 1); navigator.clipboard.writeText(t).then(() => say("Copied. Save it as a .json file for the desktop app.")).catch(() => { $("ptext").value = t; $("perr").textContent = "Your browser blocked the copy. Select the text above and copy it."; $("pd").showModal(); $("ptext").select(); }); };
$("paste").onclick = () => { $("ptext").value = ""; $("perr").textContent = ""; $("pd").showModal(); }; $("pno").onclick = () => $("pd").close();
$("pok").onclick = () => { try { open(read($("ptext").value)); save(); $("pd").close(); } catch (e) { $("perr").textContent = e instanceof SyntaxError ? "That text isn't a complete diagram." : e.message; } };

// The operator screen, full size.
function full(fresh) {
  const n = scene.node(screenId); if (!n) { screenId = null; $("full").close(); return; } const s = engine.st[n.id], ins = engine.inp[n.id] || [];
  $("ft").textContent = n.title; $("fw").textContent = doc.name + ", " + clock(engine.t);
  const T = $("tiles"); T.replaceChildren();
  for (let i = 0; i < 8; i++) {
    const q = scene.source(n, i); if (!q) continue; const v = ins[i], src = scene.node(engine.src[n.id][i][0]), alarm = src.kind === "alarm" && v === 1, t = el("div", "", "tile" + (!has(v) || alarm ? " bad" : q.type === "bit" && v ? " on" : "")), b = el("b"); t.append(el("span", q.title));
    if (!has(v)) b.textContent = "No data"; else if (q.type === "bit") b.textContent = alarm ? "Ringing" : src.kind === "alarm" ? "Quiet" : v ? "On" : "Off"; else { b.textContent = fmt(v, q.digits) + " "; b.append(el("small", q.unit)); }
    t.append(b); if (q.type === "num") { const g = document.createElementNS(NS, "svg"), p = new SvgPainter(); g.setAttribute("viewBox", "0 0 240 52"); g.setAttribute("preserveAspectRatio", "none"); scene.spark(p, "var(--l1)", s.h || [], i, 0, 3, 240, 46); g.innerHTML = p.toString(); t.append(g); } T.append(t);
  }
  const A = $("acts"), list2 = doc.nodes.filter(m => m.kind === "start" || m.kind === "entry"), sig = list2.map(m => m.id + scene.button(m).label + (engine.inp[m.id]?.[0] ?? "")).join();
  if (fresh || A.dataset.sig !== sig) { A.dataset.sig = sig; A.replaceChildren(); for (const m of list2) { const b = el("button", m.title + ": " + scene.button(m).label.toLowerCase()); b.type = "button"; b.disabled = m.kind === "start" && !engine.st[m.id].run && engine.inp[m.id]?.[0] !== 1; b.onclick = () => push(m); A.append(b); } }
  $("flog").replaceChildren(engine.log.length ? list(engine.log.slice(0, 8)) : el("p", "Nothing yet."));
}
$("fx").onclick = () => $("full").close(); $("full").addEventListener("close", () => { screenId = null; });

let moveAt = 0;
function tick(now) {
  const gone = Math.min((now - lastTime) / 1000, 0.5);
  if (gone >= 0.12 || dirty) {
    if (gone >= 0.12) { lastTime = now; if (playing) { owed += gone * doc.speed / doc.step; let k = Math.min(Math.floor(owed), 1500); owed -= Math.floor(owed); while (k-- > 0) engine.step(doc.step); dirty = true; } }
    if (dirty) { dirty = false; if (mode === "plant" && plant.motion.at === null) plant.motion.tick(now, playing); paint(); }
  }
  // Between two readings only the plant's moving parts are painted. When nothing moves, nothing is painted.
  if (mode === "plant" && now - moveAt >= 1000 / fps - 3) { moveAt = now; plant.motion.less = slower(); const rings = !plant.motion.less && engine.live().some(a => a.active && !a.seen); if (plant.motion.tick(now, playing) || rings) plantPaint(now); }
  if (playing) svg.style.setProperty("--d", String(-(now / 40) % 17)); // the live wires run
  requestAnimationFrame(tick);
}
const still = matchMedia("(prefers-reduced-motion: reduce)"), slower = () => ($("moves").value === "auto" ? still.matches : $("moves").value === "less");
$("moves").value = store.get("harmonia:moves") ?? "auto"; $("moves").onchange = ev => { store.set("harmonia:moves", ev.target.value); dirty = true; }; night.addEventListener?.("change", () => { dirty = true; }); document.fonts?.ready.then(() => { dirty = true; });
const sized = new ResizeObserver(() => { dirty = true; }); sized.observe(svg);
for (const b of $("modes").children) b.onclick = () => show(b.dataset.m);
function show(m) { if (mode !== m) { looks[mode] = view; mode = m; view = looks[m] ?? { x: 0, y: 0, z: 1 }; if (!looks[m]) frame(); } for (const b of $("modes").children) b.setAttribute("aria-pressed", String(b.dataset.m === m)); $("arrange").hidden = $("look").parentElement.hidden = $("moves").parentElement.hidden = m !== "plant"; svg.setAttribute("aria-label", m === "plant" ? "Plant screen. Pick equipment in the list beside it to see its details with the keyboard." : "Rules diagram. Pick a part in the list beside it to change it with the keyboard."); store.set("harmonia:mode", m); shownSide = ""; dirty = true; }
$("arrange").onclick = () => { plant.arrange = !plant.arrange; $("arrange").setAttribute("aria-pressed", String(plant.arrange)); $("arrange").textContent = plant.arrange ? "Done arranging" : "Arrange"; plant.sel = plant.pipe = null; shownSide = ""; dirty = true; };
const paintLook = v => { document.documentElement.dataset.look = v; $("look").value = v; store.set("harmonia:look", v); dirty = true; }; $("look").onchange = ev => paintLook(ev.target.value); paintLook(store.get("harmonia:look") === "calm" ? "calm" : "colour");
// #leach or #water at the end of the address opens that plant.
const named = () => TEMPLATES.find(t => "#" + t.plant === location.hash)?.plant; window.addEventListener("hashchange", () => { if (named()) load(named()); });
load(named() || TEMPLATES.find(t => t.plant === store.get("harmonia:last"))?.plant || "water"); show(store.get("harmonia:mode") === "rules" ? "rules" : "plant"); requestAnimationFrame(tick);
