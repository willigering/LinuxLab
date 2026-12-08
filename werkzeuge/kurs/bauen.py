import json, sys, os
sys.path.insert(0, os.path.dirname(__file__))
import stufe1
module = [stufe1]
for n in range(2, 7):
    try:
        module.append(__import__(f"stufe{n}"))
    except ModuleNotFoundError:
        pass
kurs = {"stufen": [], "lektionen": [], "freie": [], "projekte": [], "begriffe": []}
nr = 0
for si, m in enumerate(module, 1):
    s = m.STUFE
    kurs["stufen"].append({"nr": si, "titel": s["titel"], "beschreibung": s["beschreibung"]})
    for l in s["lektionen"]:
        nr += 1
        lid = f"L{nr:02d}"
        for i, u in enumerate(l["uebungen"], 1):
            u["id"] = f"{lid}-{i}"
        kurs["lektionen"].append({"nr": nr, "id": lid, "stufe": si, **l})
try:
    import extras
    for i, u in enumerate(extras.FREIE, 1):
        u["id"] = f"F{i:02d}"
    kurs["freie"] = extras.FREIE
    kurs["projekte"] = extras.PROJEKTE
    kurs["begriffe"] = extras.BEGRIFFE
except ModuleNotFoundError:
    pass
ziel = os.path.join(os.path.dirname(__file__), "..", "..", "src", "LinuxLab.Engine", "Inhalte", "Kurs.json")
text = json.dumps(kurs, ensure_ascii=False, indent=1)
assert "willi" not in text.lower(), "Name im Kurs!"
open(ziel, "w", encoding="utf-8").write(text)
print(f"{len(kurs['lektionen'])} Lektionen, {sum(len(l['uebungen']) for l in kurs['lektionen'])} Übungen, {len(kurs['freie'])} freie, {len(kurs['projekte'])} Projekte, {len(kurs['begriffe'])} Begriffe")
