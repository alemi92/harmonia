"""Puts the page together from its parts. Run it after changing anything in web/ or shared/."""
import json, pathlib, re
here = pathlib.Path(__file__).parent; shared = here.parent / "shared"
read = lambda p: p.read_text(encoding="utf8")
strip = lambda s: re.sub(r'\nif \(typeof module.*', '', s)
small = lambda p: json.dumps(json.loads(read(p)), separators=(",", ":"), ensure_ascii=False).replace("</", "<\\/")
page = read(here / "page.html")
for key, text in {"/*ENGINE*/": strip(read(here / "engine.js")), "/*SCENE*/": strip(read(here / "scene.js")), "/*DRAW*/": strip(read(here / "draw.js")), "/*MOTION*/": strip(read(here / "motion.js")), "/*LOOKS*/": strip(read(here / "looks.js")), "/*PLANT*/": strip(read(here / "plant.js")), "/*SAFETY*/": strip(read(here / "safety.js")), "/*CATALOG*/": small(shared / "catalog.json"),
                  "/*TEMPLATES*/": ",\n".join(small(shared / f) for f in ("water-power.json", "leach-tank.json")), "/*APP*/": read(here / "app.js").replace("/*PLANTSIDE*/", read(here / "panel.js"))}.items():
    page = page.replace(key, text)
(here / "index.html").write_text(page, encoding="utf8"); print(len(page), "characters")
