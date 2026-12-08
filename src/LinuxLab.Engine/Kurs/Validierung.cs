using LinuxLab.Engine.Simulation;

namespace LinuxLab.Engine.Kurs;

/// <summary>Selbstkontrolle der Kursdaten (für Tests und das Autorenwerkzeug).</summary>
public static class Validierung
{
    public static List<string> Pruefen(Uebung u)
    {
        var p = new List<string>();
        if (u.Ausgabe == "" && u.Pruefungen.Count == 0) p.Add("Weder Ausgabe- noch Zustandsprüfung.");
        if (u.Loesung.Count == 0) p.Add("Keine Musterlösung.");
        var r = Pruefer.Pruefen(u, u.Loesung);
        if (!r.Bestanden) p.Add("Musterlösung besteht nicht: " + string.Join(" | ", r.Meldungen));
        for (int i = 0; i < u.Alternativen.Count; i++)
        {
            var ra = Pruefer.Pruefen(u, u.Alternativen[i]);
            if (!ra.Bestanden) p.Add($"Alternative {i + 1} [{string.Join(" ⏎ ", u.Alternativen[i])}] besteht nicht: {string.Join(" | ", ra.Meldungen)}");
        }
        for (int i = 0; i < u.Falsch.Count; i++)
        {
            var rf = Pruefer.Pruefen(u, u.Falsch[i]);
            if (rf.Bestanden) p.Add($"Falschlösung {i + 1} [{string.Join(" ⏎ ", u.Falsch[i])}] wird akzeptiert.");
        }
        // Die Aufgabe muss etwas verlangen: Ausgabe nicht leer, Zustand ändert sich
        if (u.Ausgabe != "")
        {
            var (m, sh) = Pruefer.Startwelt(u, null, false);
            var t = new Terminal(m, sh);
            foreach (var e in u.Loesung) t.Eingeben(e);
            if (string.IsNullOrWhiteSpace(t.Ausgaben.LastOrDefault())) p.Add("Die Musterlösung erzeugt keine Ausgabe.");
        }
        if (u.Pruefungen.Count > 0)
        {
            var (m0, sh0) = Pruefer.Startwelt(u, null, false);
            var leer = new Terminal(m0, sh0);
            var (m1, sh1) = Pruefer.Startwelt(u, null, false);
            var fertig = new Terminal(m1, sh1);
            foreach (var e in u.Loesung) fertig.Eingeben(e);
            if (u.Pruefungen.All(x => Pruefer.ProbeNormal(Pruefer.ProbeAusfuehren(leer, x.Probe)) == Pruefer.ProbeNormal(Pruefer.ProbeAusfuehren(fertig, x.Probe))))
                p.Add("Keine Prüfung erkennt den Unterschied zwischen Start und Lösung.");
        }
        foreach (var text in new[] { u.Titel, u.Text, u.Hinweis }.Concat(u.Ziele).Concat(u.Setup))
            if (text.Contains("willi", StringComparison.OrdinalIgnoreCase)) p.Add("Name im Kurs gefunden.");
        return p;
    }
}
