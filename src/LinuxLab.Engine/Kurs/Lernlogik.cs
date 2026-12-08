namespace LinuxLab.Engine.Kurs;

/// <summary>Regeln des Lernpfads – ohne Oberfläche, damit sie testbar sind.</summary>
public static class Lernlogik
{
    /// <summary>Ab so vielen gelösten Übungen erscheint „Nächste Lektion“ und die nächste Lektion wird frei.</summary>
    public const int FreigabeAb = 5;

    public static int Geloest(Lektion l, ISet<string> geloest) => l.Uebungen.Count(u => geloest.Contains(u.Id));

    public static bool IstAbgeschlossen(Lektion l, ISet<string> geloest) =>
        l.Uebungen.Count > 0 && Geloest(l, geloest) >= l.Uebungen.Count;

    /// <summary>„Nächste Lektion“ ist sichtbar, sobald genug Übungen gelöst sind.</summary>
    public static bool WeiterSichtbar(Lektion l, ISet<string> geloest) =>
        Geloest(l, geloest) >= Math.Min(FreigabeAb, l.Uebungen.Count);

    /// <summary>Grün wird „Nächste Lektion“ erst, wenn alle Übungen der Lektion gelöst sind.</summary>
    public static bool WeiterGruen(Lektion l, ISet<string> geloest) => IstAbgeschlossen(l, geloest);

    public static bool IstFreigeschaltet(Kursinhalt k, int index, ISet<string> geloest, bool allesFrei = false)
    {
        if (allesFrei || index <= 0) return true;
        if (index >= k.Lektionen.Count) return false;
        return WeiterSichtbar(k.Lektionen[index - 1], geloest);
    }

    public static int AbgeschlosseneLektionen(Kursinhalt k, ISet<string> geloest) =>
        k.Lektionen.Count(l => IstAbgeschlossen(l, geloest));

    public static int GeloesteUebungen(Kursinhalt k, ISet<string> geloest) =>
        k.Lektionen.Sum(l => Geloest(l, geloest));

    public static int AlleUebungen(Kursinhalt k) => k.Lektionen.Sum(l => l.Uebungen.Count);

    public static bool StufeFertig(Kursinhalt k, int stufe, ISet<string> geloest)
    {
        var ls = k.Lektionen.Where(l => l.Stufe == stufe).ToList();
        return ls.Count > 0 && ls.All(l => IstAbgeschlossen(l, geloest));
    }

    /// <summary>Lektion, mit der es weitergeht: die erste freigeschaltete, noch nicht abgeschlossene.</summary>
    public static int Weitermachen(Kursinhalt k, ISet<string> geloest, bool allesFrei = false)
    {
        for (int i = 0; i < k.Lektionen.Count; i++)
            if (IstFreigeschaltet(k, i, geloest, allesFrei) && !IstAbgeschlossen(k.Lektionen[i], geloest)) return i;
        return Math.Max(0, k.Lektionen.Count - 1);
    }
}
