// Opens the page in jsdom and works it like a person: drag, wire, undo, faults, screens.
const fs = require("fs"), path = require("path"), { JSDOM } = require(process.env.JSDOM || "jsdom");
const html = fs.readFileSync(path.join(__dirname, "../web/index.html"), "utf8").replace(/<link[^>]*>/g, "");
let now = 0, frames = [], bad = 0; const errors = [];
const vc = new (require(process.env.JSDOM || "jsdom").VirtualConsole)(); vc.on("jsdomError", e => errors.push(e.message)); vc.on("error", e => errors.push(String(e)));
const dom = new JSDOM(html, { runScripts: "dangerously", virtualConsole: vc, url: "https://example.test/", beforeParse(w) {
  w.matchMedia = () => ({ matches: false }); w.requestAnimationFrame = f => frames.push(f); w.ResizeObserver = class { observe() {} };
  Object.defineProperty(w.SVGElement.prototype, "clientWidth", { get: () => 1400 }); Object.defineProperty(w.SVGElement.prototype, "clientHeight", { get: () => 800 });
  w.SVGElement.prototype.setPointerCapture = () => {}; w.HTMLDialogElement.prototype.showModal = function () { this.open = true; }; w.HTMLDialogElement.prototype.close = function () { this.open = false; this.dispatchEvent(new w.Event("close")); };
} });
const w = dom.window, d = w.document, $ = id => d.getElementById(id), run = (n, ms = 130) => { for (let i = 0; i < n; i++) { now += ms; const f = frames; frames = []; f.forEach(g => g(now)); } };
const ok = (name, c) => { console.log((c ? "ok   " : "FAIL ") + name); if (!c) bad++; };
const first = { water: "water-power", leach: "leach-tank" }, doc = () => { const last = w.localStorage.getItem("harmonia:last"); return JSON.parse(w.localStorage.getItem("harmonia:" + last)) ?? JSON.parse(fs.readFileSync(path.join(__dirname, "../shared/" + first[last] + ".json"), "utf8")); }; // it's stored once something changed
const view = () => { const m = /translate\(([-\d.e]+) ([-\d.e]+)\) scale\(([\d.]+)\)/.exec($("c").innerHTML); return { x: +m[1], y: +m[2], z: +m[3] }; };
const at = (type, x, y, extra = {}) => { const v = view(); $("c").dispatchEvent(Object.assign(new w.MouseEvent(type, { bubbles: true, clientX: x * v.z + v.x, clientY: y * v.z + v.y, ...extra }), { pointerId: 1 })); };
const drag = (a, b) => { at("pointerdown", ...a); at("pointermove", (a[0] + b[0]) / 2, (a[1] + b[1]) / 2); at("pointermove", ...b); at("pointerup", ...b); run(1); };
const texts = () => [...$("c").querySelectorAll("text")].map(t => t.textContent);

// The plant view comes first.
const button = t => [...$("side").querySelectorAll("button")].find(b => b.textContent === t), click = (x, y) => { at("pointerdown", x, y); at("pointerup", x, y); run(1); }, item = id => doc().view.items.find(i => i.id === id), fault = f => { $("fault").value = f; $("fault").dispatchEvent(new w.Event("change")); };
run(3); ok("the plant view opens without errors", errors.length === 0 && texts().includes("River pump") && texts().includes("Clean tank")); if (errors.length) console.log(errors.slice(0, 4));
ok("the pump runs and the valve is open", texts().includes("Running") && texts().includes("Open"));
fault("pump"); run(30); ok("a pump that won't start says so and raises an urgent alarm", texts().includes("Failed to start") && $("side").querySelector(".al.l1")?.textContent.includes("River pump failed to start"));
button("Accept").click(); run(2); ok("an accepted alarm stays listed until it's over", $("side").querySelector(".al.l1").textContent.includes("accepted") && !$("side").querySelector(".al.l1 button")?.textContent.includes("Accept"));
fault(""); run(30); ok("and goes when the pump runs again", !$("side").querySelector(".al.l1"));
fault("mud"); run(60); click(284, 516); ok("pump details say what's holding it off", $("side").querySelector("h2").textContent === "River pump" && /What's holding it off/.test($("side").textContent) && /Cloudiness|Sensor looks clear/.test($("side").textContent));
{ const b = button("Start the plant"); ok("start is closed while the water is muddy", b && b.disabled); run(8); ok("the panel's buttons survive the ticking numbers", b.isConnected || button("Start the plant")?.isConnected); }
button("Back to alarms").click(); run(1); { const n = $("side").querySelectorAll(".al").length; button("Set aside 1 h").click(); run(1); ok("an alarm can be set aside for an hour", /Set aside/.test($("side").querySelector("h3")?.textContent) && $("side").querySelectorAll(".al").length === n); }
fault(""); run(200); click(712, 510); button("Hold it off").click(); run(20); ok("a person can hold the valve off", texts().includes("Held off by hand") && $("side").textContent.includes("holding it off by hand")); button("Let the rules run it").click(); run(20);
button("Show its rules").click(); run(1); ok("jumps from equipment to its rules", texts().includes("Water may fill the tank") && $("f-title")?.value === "Tank fill valve"); $("modes").children[0].click(); run(1);
$("arrange").click(); run(1); const p0 = item("pump").x; drag([284, 516], [284, 576]); ok("arranging moves equipment", Math.abs(item("pump").x - p0) <= 2 && Math.abs(item("pump").y - 542) <= 2); $("undo").click(); run(1); ok("and undo puts it back", item("pump").y === 482);
[...$("side").querySelectorAll(".part")].find(b => b.textContent === "Valve").click(); run(1); const nv = doc().view.items.at(-1); ok("adds a valve", nv.type === "valve" && $("e-label").value === "Valve"); $("e-label").value = "Bypass"; $("e-label").dispatchEvent(new w.Event("input")); ok("and renames it", doc().view.items.at(-1).label === "Bypass");
{ const n = doc().view.pipes.length, r = item("river"); drag([r.x + 75, r.y + 88], [nv.x, nv.y + 56 * 0.62]); ok("joins two with a pipe", doc().view.pipes.length === n + 1 && doc().view.pipes.at(-1).a === "river.b"); }
$("arrange").click(); run(1); $("arrange").click(); run(1); [...$("side").querySelectorAll(".part")].find(b => b.textContent.startsWith("Define")).click(); $("ook").click(); ok("own equipment needs a name", /name/.test($("oerr").textContent));
$("on").value = "Borehole <b>"; $("os").value = "pump"; $("or0").value = "Flow"; $("ou0").value = "L/s"; $("or1").value = "Running"; $("ot1").value = "bit"; $("oc0").value = "Run"; $("ook").click(); run(2);
{ const t = doc().types[0], n = doc().nodes.at(-1); ok("own equipment lands on both screens", t.name === "Borehole <b>" && n.kind === "own-1" && doc().view.items.at(-1).node === n.id && !$("side").querySelector("b[onerror]")); $("arrange").click(); $("modes").children[1].click(); run(2); ok("and has its readings and switch in Rules", texts().some(q => q.startsWith("Flow: 0.0 L/s")) && texts().includes("Run")); ok("its channels can be set", !!$("f-c0") && !!$("f-w0")); $("f-p0").focus(); $("f-p0").value = "4.2"; $("f-p0").dispatchEvent(new w.Event("input")); run(3); ok("a pretend value flows through", texts().some(q => q.startsWith("Flow: 4.2"))); }
{ const text = JSON.stringify(doc()); $("paste").click(); $("ptext").value = text; $("pok").click(); run(2); ok("own equipment survives a copy and paste", doc().types.length === 1 && doc().nodes.some(n => n.kind === "own-1") && doc().view.items.some(i => i.type === "own")); }
$("reset").click(); run(2);
ok("says plainly that it's a simulation", /This is a simulation/.test($("sim").textContent) && /nothing here is connected to a real/.test($("sim").textContent));
// Then the rules view.
$("modes").children[1].click(); $("zf").click(); run(3); ok("opens without errors", errors.length === 0); if (errors.length) console.log(errors);
ok("draws the water plant", texts().includes("Water may fill the tank") && texts().includes("Operator screen"));
ok("starts mid-morning with the pump running", $("when").textContent.startsWith("Day 2, 10:2") && texts().includes("Running"));
const before = $("when").textContent; run(20); ok("time moves", $("when").textContent !== before);
$("play").click(); const still = $("when").textContent; run(5); ok("pause holds time", $("when").textContent === still); $("play").click();
$("fault").value = "mud"; $("fault").dispatchEvent(new w.Event("change")); run(60); ok("muddy water raises the alarm and stops the pump", $("log").textContent.includes("Alarm: Sensor looks clear") && texts().includes("Can't start yet"));
drag([100, 13], [180, 53]); ok("dragging moves a part", doc().nodes.find(n => n.id === "sun").x === 80 && doc().nodes.find(n => n.id === "sun").y === 40);
$("undo").click(); run(1); ok("undo puts it back", doc().nodes.find(n => n.id === "sun").x === 0);
const n0 = doc().nodes.length; [...d.querySelectorAll(".part")].length || (at("pointerdown", -300, -200), at("pointerup", -300, -200), run(1));
[...d.querySelectorAll(".part")].find(b => b.textContent.startsWith("Lamp")).click(); run(1); const lamp = doc().nodes.at(-1); ok("adds a lamp and shows its settings", doc().nodes.length === n0 + 1 && lamp.kind === "lamp" && $("f-title").value === "Lamp");
const wires = doc().wires.length; drag([176, 43], [lamp.x, lamp.y + 43]); ok("refuses a number into an on and off input", doc().wires.length === wires && /on or off, not a number/.test($("say").textContent));
const run2 = doc().nodes.find(n => n.id === "need"); drag([run2.x + 186, run2.y + 43], [lamp.x, lamp.y + 43]); ok("wires a rule to the lamp", doc().wires.some(q => q[0] === "need.0" && q[1] === lamp.id + ".0"));
drag([lamp.x, lamp.y + 43], [lamp.x - 60, lamp.y + 220]); ok("pulling a wire off removes it", !doc().wires.some(q => q[1] === lamp.id + ".0"));
[...d.querySelectorAll("#side button")].find(b => b.textContent === "Remove").click(); run(1); ok("removes a part", !doc().nodes.some(n => n.id === lamp.id));
const scr = doc().nodes.find(n => n.id === "scr"); at("pointerdown", scr.x + 330, scr.y + 12); at("pointerup", scr.x + 330, scr.y + 12); run(2); ok("operator screen opens full size", $("full").open && $("tiles").children.length === 8 && $("acts").children.length === 3);
$("fx").click(); run(1); ok("and closes", !$("full").open);
[...$("plants").children][1].click(); run(5); ok("switches to the leach tank", texts().includes("Lime dosing") && errors.length === 0); $("modes").children[0].click(); run(2); ok("which has a plant view too", texts().includes("Leach tank 1") && texts().includes("Air blower")); $("modes").children[1].click(); run(1);
$("fault").value = "probe"; $("fault").dispatchEvent(new w.Event("change")); run(40); ok("a failed pH probe stops lime and air", texts().includes("No reading, so no dosing") && /pH: no signal/.test($("log").textContent + $("side").textContent));
$("paste").click(); $("ptext").value = "{oops"; $("pok").click(); ok("a broken paste says so", $("perr").textContent.length > 5);
$("ptext").value = JSON.stringify({ format: "harmonia-canvas/1", plant: "leach", step: 1, nodes: [{ id: "a", kind: "not", x: '"><script>', title: "<img src=x onerror=alert(1)>" }, { id: "b", kind: "not" }], wires: [["a.0", "b.0"], ["b.0", "a.0"]] }); $("pok").click(); run(2);
ok("a hostile paste stays text, and loops are dropped", !$("c").querySelector("img,script") && doc().wires.length === 1 && doc().nodes[0].x === 0);
// Safety and made parts, as in the desktop program.
$("reset").click(); [...$("plants").children][0].click(); $("reset").click(); run(2); $("modes").children[1].click(); run(1); const node = id => doc().nodes.find(n => n.id === id), head = id => { const n = node(id); return [n.x + 60, n.y + 12]; }, empty = () => { click(-300, -200); };
empty(); ok("the first diagram has nothing that must change", !/Fix before it can run/.test($("side").textContent)); { const f = doc(); f.wires = f.wires.filter(q => q[1] !== "cpump.0"); f.wires.push(["tntu.2", "cpump.0"]); $("paste").click(); $("ptext").value = JSON.stringify(f); $("pok").click(); run(2); empty(); ok("a wire that lets a late test start the pump must be fixed, and it says why", /Fix before it can run/.test($("side").textContent) && /If the test Cloudiness by hand is late, River pump could be switched on/.test($("side").textContent)); }
$("reset").click(); run(2); const many = doc().nodes.length; for (const id of ["rsen", "rntu", "rcl"]) { const [x, y] = head(id); at("pointerdown", x, y, { shiftKey: true }); at("pointerup", x, y); } run(1); ok("Shift and click picks several parts", /3 parts picked/.test($("side").textContent)); $("g-name").value = "Is the water good"; button("Make one part of these").click(); run(2);
ok("and makes one part of them, which still works", doc().nodes.length === many - 2 && doc().parts.some(p => p.name === "Is the water good") && errors.length === 0 && texts().includes("Is the water good")); { const text = JSON.stringify(doc()); $("paste").click(); $("ptext").value = text; $("pok").click(); run(2); ok("it survives a copy and paste", doc().parts.some(p => p.name === "Is the water good") && doc().wires.length === JSON.parse(text).wires.length); }
{ const f = doc(), p = f.parts.at(-1); p.nodes.push({ id: "self", kind: p.id, x: 0, y: 0, title: "Me", set: {} }); $("paste").click(); $("ptext").value = JSON.stringify(f); $("pok").click(); run(2); ok("a part that holds itself is opened without itself", errors.length === 0 && !doc().parts.at(-1).nodes.some(n => n.id === "self")); }
empty(); [...d.querySelectorAll(".part")].find(b => b.textContent.startsWith("Command")).click(); run(1); ok("a new machine gets a channel of its own", +doc().nodes.at(-1).set.channel > 305 && doc().nodes.filter(n => n.set.channel === doc().nodes.at(-1).set.channel).length === 1);
{ const f = { format: "harmonia-canvas/1", name: "Cold store", plant: "cold", step: 1, nodes: [{ id: "t", kind: "reading", title: "Room", set: { channel: 5, pretend: 4 } }, { id: "r", kind: "range", set: { lo: 2, hi: 6 } }], wires: [["t.0", "r.0"]], view: { items: [], pipes: [] } }; $("paste").click(); $("ptext").value = JSON.stringify(f); $("pok").click(); run(5); ok("opens a plant of another kind", doc().name === "Cold store" && doc().wires.length === 1 && errors.length === 0); }
[...$("plants").children][1].click(); run(2); $("reset").click(); run(2); ok("start over brings the first diagram back", texts().includes("Lime dosing")); ok("no errors at the end", errors.length === 0); if (errors.length) console.log(errors.slice(0, 5));
process.exit(bad ? 1 : 0);
