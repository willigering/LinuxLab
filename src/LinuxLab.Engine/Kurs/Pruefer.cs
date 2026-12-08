using System.Text.RegularExpressions;
using LinuxLab.Engine.Simulation;

namespace LinuxLab.Engine.Kurs;

public sealed class Pruefergebnis
{
    public bool Bestanden { get; init; }
    public List<string> Meldungen { get; init; } = new();
    public bool NurFuerDieseDaten { get; init; }
    /// <summary>Prüfpunkte (Ausgabe + Zustandsprüfungen) und wie viele davon in der Grundwelt erfüllt sind.</summary>
    public int Gesamt { get; init; }
    public int Erfuellt { get; init; }
}

/// <summary>
/// Prüft eine Übung: Der Verlauf des Lernenden wird auf einer frischen Maschine wiederholt –
/// in der Grundwelt und in jeder Variante. Verglichen wird mit der Musterlösung:
/// Ausgabe (falls verlangt) und Zustand (Prüfbefehle als root).
/// </summary>
public static class Pruefer
{
    /// <summary>Erzeugt die Startwelt einer Übung (Setup als root) und liefert Maschine und Start-Shell.</summary>
    public static (Maschine m, Shell sh) Startwelt(Uebung u, IReadOnlyList<string>? variante = null, bool interaktiv = true)
    {
        var m = Welt.Erstellen();
        var root = new Shell(m, m.Benutzer("root")!, "/root");
        string cwd = "/home/user";
        string benutzer = Welt.Benutzername;
        string? vorher = null;
        foreach (var zeile in u.Setup.Concat(variante ?? Array.Empty<string>()))
        {
            if (zeile.StartsWith("@cwd ")) { cwd = zeile[5..].Trim(); continue; }
            if (zeile.StartsWith("@benutzer ")) { benutzer = zeile[10..].Trim(); continue; }
            if (zeile.StartsWith("@oldpwd ")) { vorher = zeile[8..].Trim(); continue; }
            if (zeile.StartsWith("@pid ")) { m.NaechstePid = int.Parse(zeile[5..].Trim()); continue; }
            if (zeile.StartsWith("@job "))
            {
                // @job BEFEHL… : Hintergrund-Job des Kursbenutzers im Terminal
                var p = m.ProzessStarten(benutzer, zeile[5..].Trim(), 0.0, 0.1, "pts/0");
                p.Job = m.Prozesse.Where(x => x.Job > 0).Select(x => x.Job).DefaultIfEmpty(0).Max() + 1;
                continue;
            }
            if (zeile.StartsWith("@prozess "))
            {
                // @prozess BENUTZER CPU HAENGT BEFEHL…
                var t = zeile[9..].Trim().Split(' ', 4);
                m.ProzessStarten(t[0], t[3], double.Parse(t[1], System.Globalization.CultureInfo.InvariantCulture), 0.5, "?", "", t[2] == "1");
                continue;
            }
            var leer = new Puffer();
            try { root.Ausfuehren(zeile, leer, leer); } catch (Exception) { }
        }
        var wer = m.Benutzer(benutzer)!;
        if (!interaktiv) { m.Interaktiv = false; foreach (var f in m.Fernrechner.Values) f.Interaktiv = false; }
        var sh = new Shell(m, wer, cwd);
        if (vorher is not null) { sh.AlterCwd = vorher; sh.Vars["OLDPWD"] = vorher; }
        return (m, sh);
    }

    public static Terminal NeuesTerminal(Uebung u)
    {
        var (m, sh) = Startwelt(u);
        return new Terminal(m, sh);
    }

    static Terminal Abspielen(Uebung u, IReadOnlyList<string>? variante, IEnumerable<string> eintraege)
    {
        var (m, sh) = Startwelt(u, variante, interaktiv: false);
        var t = new Terminal(m, sh);
        foreach (var e in eintraege)
        {
            if (e.StartsWith(Terminal.EditKennung, StringComparison.Ordinal) || e.StartsWith(Terminal.CronKennung, StringComparison.Ordinal)) t.EditorEintragAnwendenOeffentlich(e);
            else t.EingebenOhneFortsetzung(e);
        }
        return t;
    }

    /// <summary>Für Zustandsprüfungen: Zeilenstruktur bleibt erhalten, nur Leerraum am Zeilenende zählt nicht.</summary>
    public static string ProbeNormal(string s) => string.Join("\n", s.Replace("\r", "").Split('\n').Select(z => z.TrimEnd())).Trim('\n');

    /// <summary>Leerraum innerhalb einer Zeile zählt nicht, die Zeilenstruktur (auch Leerzeilen) schon.</summary>
    public static string Normalisieren(string s) =>
        string.Join("\n", s.Replace("\r", "").Split('\n').Select(z => Regex.Replace(z, @"[ \t]+", " ").Trim())).Trim('\n');

    static bool AusgabePasst(string modus, string referenz, string kandidat)
    {
        var r = Normalisieren(referenz); var k = Normalisieren(kandidat);
        return modus switch
        {
            "menge" => ZeilenMenge(referenz).SetEquals(ZeilenMenge(kandidat)),
            "enthaelt" => r.Length > 0 && k.Contains(r, StringComparison.Ordinal),
            "woerter" => Woerter(referenz) is { Count: > 0 } wr && wr.IsSubsetOf(Woerter(kandidat)),
            "exakt" => referenz.TrimEnd('\n') == kandidat.TrimEnd('\n'),
            _ => r == k,
        };
    }

    static HashSet<string> Woerter(string s) =>
        Regex.Replace(s, @"^insgesamt \d+\s*$", "", RegexOptions.Multiline).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet();

    static HashSet<string> ZeilenMenge(string s) => s.Split('\n').Select(Normalisieren).Where(z => z.Length > 0).ToHashSet();

    public static string ProbeAusfuehren(Terminal t, string probe)
    {
        switch (probe)
        {
            case "@pwd": return t.Aktuell.Cwd;
            case "@benutzer": return t.Aktuell.Wer.Name;
            case "@rechner": return t.Aktuell.M.Hostname;
        }
        if (probe.StartsWith("@var ")) { var n = probe[5..].Trim(); return t.Aktuell.Vars.TryGetValue(n, out var w) ? w : "(nicht gesetzt)"; }
        if (probe.StartsWith("@env ")) { var n = probe[5..].Trim(); return t.Aktuell.Exportiert.Contains(n) && t.Aktuell.Vars.TryGetValue(n, out var w) ? w : "(nicht exportiert)"; }
        if (probe.StartsWith("@alias ")) { var n = probe[7..].Trim(); return t.Aktuell.Aliase.TryGetValue(n, out var w) ? w : "(kein Alias)"; }
        var m = t.Lokal;
        if (probe.StartsWith("@") && probe.IndexOf(' ') is var sp and > 1 && m.Fernrechner.TryGetValue(probe[1..sp], out var fern))
        {
            m = fern; probe = probe[(sp + 1)..];
        }
        var root = new Shell(m, m.Benutzer("root")!, "/root");
        var p = new Puffer();
        try { root.Ausfuehren(probe, p, p); } catch (Exception e) { p.Schreiben("!" + e.GetType().Name); }
        return p.ToString();
    }

    public static Pruefergebnis Pruefen(Uebung u, IReadOnlyList<string> eintraege)
    {
        var meldungen = new List<string>();
        if (eintraege.Count == 0)
            return new Pruefergebnis { Bestanden = false, Meldungen = { "Du hast noch keinen Befehl eingegeben." } };
        var welten = new List<IReadOnlyList<string>?> { null };
        welten.AddRange(u.Varianten);
        for (int w = 0; w < welten.Count; w++)
        {
            var refT = Abspielen(u, welten[w], u.Loesung);
            var userT = Abspielen(u, welten[w], eintraege);
            var fehler = new List<string>();
            if (u.Ausgabe != "")
            {
                var refAus = refT.Ausgaben.LastOrDefault() ?? "";
                if (!userT.Ausgaben.Any(a => AusgabePasst(u.Ausgabe, refAus, a)))
                    fehler.Add("Die verlangte Ausgabe ist noch nicht erschienen.");
            }
            foreach (var p in u.Pruefungen)
            {
                if (ProbeNormal(ProbeAusfuehren(refT, p.Probe)) != ProbeNormal(ProbeAusfuehren(userT, p.Probe)))
                    fehler.Add(p.Fehler);
            }
            int gesamt = u.Pruefungen.Count + (u.Ausgabe != "" ? 1 : 0);
            if (fehler.Count > 0)
            {
                if (w == 0) return new Pruefergebnis { Bestanden = false, Meldungen = fehler.Distinct().ToList(), Gesamt = gesamt, Erfuellt = Math.Max(0, gesamt - fehler.Count) };
                return new Pruefergebnis
                {
                    Bestanden = false, NurFuerDieseDaten = true, Gesamt = gesamt, Erfuellt = gesamt - 1,
                    Meldungen = { "Fast: Mit genau diesen Daten stimmt es, aber deine Lösung muss allgemein funktionieren. LinuxLab hat sie zusätzlich mit veränderten Dateien getestet – dort passte das Ergebnis nicht. Lass den Befehl das Ergebnis selbst ermitteln, statt es einzutippen." },
                };
            }
        }
        int alle = u.Pruefungen.Count + (u.Ausgabe != "" ? 1 : 0);
        return new Pruefergebnis { Bestanden = true, Meldungen = { "Richtig gelöst!" }, Gesamt = alle, Erfuellt = alle };
    }
}
