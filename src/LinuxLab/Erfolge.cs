using LinuxLab.Engine.Kurs;

namespace LinuxLab;

public sealed record Erfolg(string Id, string Titel, string Beschreibung, string Icon, Func<Fortschritt, Kursinhalt, bool> Bedingung);

/// <summary>Erfolge werden immer neu aus dem echten Fortschritt berechnet – ohne Fortschritt ist keiner erreicht.</summary>
public static class Erfolge
{
    static int Geloest(Fortschritt f, Kursinhalt k) => Lernlogik.GeloesteUebungen(k, f.GeloesteAufgaben);
    static bool Stufe(Fortschritt f, Kursinhalt k, int s) => Lernlogik.StufeFertig(k, s, f.GeloesteAufgaben);
    static int VolleQuizze(Fortschritt f, Kursinhalt k) =>
        k.Lektionen.Count(l => l.Quiz.Count > 0 && f.QuizPunkte.GetValueOrDefault(l.Id) == l.Quiz.Count);

    public static readonly IReadOnlyList<Erfolg> Alle = new List<Erfolg>
    {
        new("erste", "Erster Befehl", "Die erste Übung richtig gelöst.", "\uE756", (f, k) => Geloest(f, k) >= 1),
        new("lektion", "Lektion geschafft", "Alle 8 Übungen einer Lektion gelöst.", "\uE73E", (f, k) => Lernlogik.AbgeschlosseneLektionen(k, f.GeloesteAufgaben) >= 1),
        new("quiz", "Quiz-Starter", "Ein Quiz komplett richtig beantwortet.", "\uE9CE", (f, k) => VolleQuizze(f, k) >= 1),
        new("quiz10", "Quiz-Ass", "10 Quizze komplett richtig beantwortet.", "\uE9CE", (f, k) => VolleQuizze(f, k) >= 10),
        new("zehn", "Fleißig", "25 Übungen gelöst.", "\uE8FB", (f, k) => Geloest(f, k) >= 25),
        new("halb", "Halbzeit", "Die Hälfte aller Übungen gelöst.", "\uE9D2", (f, k) => { int n = Lernlogik.AlleUebungen(k); return n > 0 && Geloest(f, k) * 2 >= n; }),
        new("terminal", "Tastenprofi", "500 Befehle eingegeben.", "\uE756", (f, k) => f.Befehle >= 500),
        new("frei", "Freigeist", "5 freie Aufgaben erledigt.", "\uE7C1", (f, k) => f.ErledigteFreieAufgaben.Count(id => k.FreieAufgaben.Any(a => a.Id == id)) >= 5),
        new("projekt", "Projektarbeit", "Ein Projekt vollständig umgesetzt.", "\uE8B7", (f, k) => k.Projekte.Any(p => p.Schritte.Count > 0 && p.Schritte.All(s => f.ErledigteProjektschritte.Contains(s.Id)))),
        new("stufe1", "Grundlagen sitzen", "Stufe 1 (Grundlagen) abgeschlossen.", "\uE8F1", (f, k) => Stufe(f, k, 1)),
        new("stufe2", "Dateiverwalter", "Stufe 2 (Dateien) abgeschlossen.", "\uE8B7", (f, k) => Stufe(f, k, 2)),
        new("stufe3", "Spürnase", "Stufe 3 (Text und Suchen) abgeschlossen.", "\uE721", (f, k) => Stufe(f, k, 3)),
        new("stufe4", "Rechteverwalter", "Stufe 4 (Rechte und Benutzer) abgeschlossen.", "\uE72E", (f, k) => Stufe(f, k, 4)),
        new("stufe5", "Systempfleger", "Stufe 5 (System) abgeschlossen.", "\uE7F4", (f, k) => Stufe(f, k, 5)),
        new("stufe6", "Netzwerker", "Stufe 6 (Netzwerk und Skripte) abgeschlossen.", "\uE968", (f, k) => Stufe(f, k, 6)),
        new("alles", "Linux-Profi", "Wirklich alle Übungen gelöst. Stark!", "\uE734", (f, k) => { int n = Lernlogik.AlleUebungen(k); return n > 0 && Geloest(f, k) >= n; }),
    };

    public static HashSet<string> Erreicht(Fortschritt f, Kursinhalt k) =>
        Alle.Where(e => e.Bedingung(f, k)).Select(e => e.Id).ToHashSet();
}
