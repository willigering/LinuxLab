"""Hilfsfunktionen für die LinuxLab-Kursdaten. Aufgaben nennen nur das Ziel, nie den Befehl."""

def _liste(x):
    if x is None:
        return []
    if isinstance(x, str):
        return [x]
    return list(x)

def _listen(x):
    return [_liste(e) for e in (x or [])]

def U(titel, text, ziele, loesung, *, pruef=(), ausgabe="", setup=(), var=(), alt=(), falsch=(), hinweis="", cwd=None, benutzer=None, thema=""):
    s = list(setup)
    if cwd:
        s.append("@cwd " + cwd)
    if benutzer:
        s.append("@benutzer " + benutzer)
    return {
        "titel": titel, "text": text, "ziele": list(ziele),
        "setup": s, "varianten": _listen(var),
        "loesung": _liste(loesung), "alternativen": _listen(alt), "falsch": _listen(falsch),
        "pruefungen": [{"probe": p, "fehler": f} for p, f in pruef],
        "ausgabe": ausgabe, "hinweis": hinweis, "thema": thema,
    }

def H(t): return {"h": t}
def P(t): return {"p": t}
def C(t): return {"code": t}
def T(t): return {"tipp": t}
def LI(*t): return {"liste": list(t)}

def Q(frage, antworten, richtig, erkl):
    return {"frage": frage, "antworten": antworten, "richtig": richtig, "erklaerung": erkl}

def L(titel, kurz, theorie, quiz, uebungen):
    assert len(uebungen) == 8, f"{titel}: {len(uebungen)} Übungen"
    return {"titel": titel, "kurz": kurz, "theorie": theorie, "quiz": quiz, "uebungen": uebungen}

HOME = "/home/user"
