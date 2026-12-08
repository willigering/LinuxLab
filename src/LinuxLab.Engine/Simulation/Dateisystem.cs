using System.Text;

namespace LinuxLab.Engine.Simulation;

public enum Knotenart { Datei, Verzeichnis, Link }

/// <summary>Ein Eintrag im virtuellen Dateisystem. Rechte als Oktalzahl inklusive Sonderrechten (z. B. 0b100_111_101_101).</summary>
public sealed class Knoten
{
    public string Name { get; set; } = "";
    public Knotenart Art { get; set; }
    public int Modus { get; set; }
    public string Besitzer { get; set; } = "root";
    public string Gruppe { get; set; } = "root";
    public DateTime Geaendert { get; set; }
    public string Inhalt { get; set; } = "";
    public string LinkZiel { get; set; } = "";
    public Knoten? Eltern { get; set; }
    public SortedDictionary<string, Knoten> Kinder { get; } = new(StringComparer.Ordinal);

    public bool IstVerzeichnis => Art == Knotenart.Verzeichnis;
    public bool IstDatei => Art == Knotenart.Datei;
    public bool IstLink => Art == Knotenart.Link;

    public long Groesse => Art switch
    {
        Knotenart.Datei => Inhalt.StartsWith(Archiv.Kennung, StringComparison.Ordinal) ? Archiv.Groesse(Inhalt) : Encoding.UTF8.GetByteCount(Inhalt),
        Knotenart.Link => Encoding.UTF8.GetByteCount(LinkZiel),
        _ => 4096,
    };

    public string Pfad
    {
        get
        {
            if (Eltern is null) return "/";
            var teile = new List<string>();
            for (var k = this; k.Eltern is not null; k = k.Eltern) teile.Add(k.Name);
            teile.Reverse();
            return "/" + string.Join('/', teile);
        }
    }

    public Knoten Klonen(Knoten? eltern)
    {
        var k = new Knoten
        {
            Name = Name, Art = Art, Modus = Modus, Besitzer = Besitzer, Gruppe = Gruppe,
            Geaendert = Geaendert, Inhalt = Inhalt, LinkZiel = LinkZiel, Eltern = eltern,
        };
        foreach (var (n, kind) in Kinder) k.Kinder[n] = kind.Klonen(k);
        return k;
    }

    /// <summary>„drwxr-xr-x“ wie bei ls -l.</summary>
    public string RechteText()
    {
        char typ = Art switch { Knotenart.Verzeichnis => 'd', Knotenart.Link => 'l', _ => '-' };
        int m = Art == Knotenart.Link ? 0b111_111_111 : Modus;
        var sb = new StringBuilder();
        sb.Append(typ);
        sb.Append(Rechte.Dreier(m >> 6 & 7, (m & 0b100_000_000_000) != 0, 's'));
        sb.Append(Rechte.Dreier(m >> 3 & 7, (m & 0b010_000_000_000) != 0, 's'));
        sb.Append(Rechte.Dreier(m & 7, (m & 0b001_000_000_000) != 0, 't'));
        return sb.ToString();
    }
}

public static class Rechte
{
    public static string Dreier(int bits, bool sonder, char sonderZeichen)
    {
        char r = (bits & 4) != 0 ? 'r' : '-';
        char w = (bits & 2) != 0 ? 'w' : '-';
        char x = (bits & 1) != 0 ? 'x' : '-';
        if (sonder) x = x == 'x' ? sonderZeichen : char.ToUpperInvariant(sonderZeichen);
        return $"{r}{w}{x}";
    }

    public static string Oktal(int modus) => Convert.ToString(modus & 0b111_111_111_111, 8);
}

/// <summary>Fehler beim Zugriff auf das Dateisystem, mit deutscher Meldung wie unter Linux.</summary>
public sealed class DateiFehler : Exception
{
    public DateiFehler(string meldung) : base(meldung) { }
    public static DateiFehler NichtGefunden() => new("Datei oder Verzeichnis nicht gefunden");
    public static DateiFehler KeineBerechtigung() => new("Keine Berechtigung");
    public static DateiFehler KeinVerzeichnis() => new("Ist kein Verzeichnis");
    public static DateiFehler IstVerzeichnis() => new("Ist ein Verzeichnis");
    public static DateiFehler Existiert() => new("Die Datei existiert bereits");
    public static DateiFehler NichtLeer() => new("Das Verzeichnis ist nicht leer");
}

public enum Zugriff { Lesen = 4, Schreiben = 2, Ausfuehren = 1 }

/// <summary>Virtuelles Dateisystem mit Besitzern, Gruppen und Rechten. Es berührt nie das echte Dateisystem.</summary>
public sealed class Dateisystem
{
    public Knoten Wurzel { get; private set; }

    public Dateisystem()
    {
        Wurzel = new Knoten { Name = "", Art = Knotenart.Verzeichnis, Modus = 0b111_101_101, Geaendert = Uhr.Start };
    }

    Dateisystem(Knoten wurzel) { Wurzel = wurzel; }

    public Dateisystem Klonen() => new(Wurzel.Klonen(null));

    public static string Normalisieren(string pfad, string cwd)
    {
        if (string.IsNullOrEmpty(pfad)) return cwd;
        string voll = pfad.StartsWith('/') ? pfad : (cwd.TrimEnd('/') + "/" + pfad);
        var teile = new List<string>();
        foreach (var t in voll.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (t == ".") continue;
            if (t == "..") { if (teile.Count > 0) teile.RemoveAt(teile.Count - 1); continue; }
            teile.Add(t);
        }
        return "/" + string.Join('/', teile);
    }

    /// <summary>Sucht einen Knoten. Links werden aufgelöst, wenn folgeLetztem true ist (Zwischenpfade immer).</summary>
    public Knoten? Finden(string absolut, bool folgeLetztem = true, Benutzerkontext? wer = null, int tiefe = 0)
    {
        if (tiefe > 20) return null;
        var teile = absolut.Split('/', StringSplitOptions.RemoveEmptyEntries);
        Knoten k = Wurzel;
        string bisher = "";
        for (int i = 0; i < teile.Length; i++)
        {
            if (k.IstLink) { var z = Finden(LinkAbsolut(k, bisher), true, wer, tiefe + 1); if (z is null) return null; k = z; }
            if (!k.IstVerzeichnis) throw DateiFehler.KeinVerzeichnis();
            if (wer is not null && !Darf(k, wer, Zugriff.Ausfuehren)) throw DateiFehler.KeineBerechtigung();
            if (teile[i] == "..") { k = k.Eltern ?? k; bisher = k.Pfad; continue; }
            if (teile[i] == ".") continue;
            if (!k.Kinder.TryGetValue(teile[i], out var kind)) return null;
            bisher = bisher.TrimEnd('/') + "/" + teile[i];
            k = kind;
        }
        if (folgeLetztem && k.IstLink) return Finden(LinkAbsolut(k, bisher), true, wer, tiefe + 1);
        return k;
    }

    static string LinkAbsolut(Knoten link, string linkPfad)
    {
        if (link.LinkZiel.StartsWith('/')) return link.LinkZiel;
        var ordner = linkPfad.Contains('/') ? linkPfad[..linkPfad.LastIndexOf('/')] : "/";
        return Normalisieren(link.LinkZiel, ordner == "" ? "/" : ordner);
    }

    public static bool Darf(Knoten k, Benutzerkontext wer, Zugriff z)
    {
        if (wer.IstRoot)
        {
            if (z != Zugriff.Ausfuehren || k.IstVerzeichnis) return true;
            return (k.Modus & 0b001_001_001) != 0;
        }
        int bits;
        if (k.Besitzer == wer.Name) bits = k.Modus >> 6 & 7;
        else if (wer.Gruppen.Contains(k.Gruppe)) bits = k.Modus >> 3 & 7;
        else bits = k.Modus & 7;
        return (bits & (int)z) != 0;
    }

    public (Knoten eltern, string name) ElternUndName(string absolut, Benutzerkontext? wer)
    {
        if (absolut == "/") throw new DateiFehler("Ist ein Verzeichnis");
        int i = absolut.LastIndexOf('/');
        string ordner = i <= 0 ? "/" : absolut[..i];
        string name = absolut[(i + 1)..];
        var e = Finden(ordner, true, wer) ?? throw DateiFehler.NichtGefunden();
        if (!e.IstVerzeichnis) throw DateiFehler.KeinVerzeichnis();
        return (e, name);
    }

    /// <summary>Legt eine Datei an oder überschreibt sie (Rechte prüfen, Besitzer setzen).</summary>
    public Knoten DateiSchreiben(string absolut, string inhalt, Benutzerkontext wer, bool anhaengen = false, int umask = 0b000_010_010)
    {
        var vorhanden = Finden(absolut, true, wer);
        if (vorhanden is not null)
        {
            if (vorhanden.IstVerzeichnis) throw DateiFehler.IstVerzeichnis();
            if (!Darf(vorhanden, wer, Zugriff.Schreiben)) throw DateiFehler.KeineBerechtigung();
            vorhanden.Inhalt = anhaengen ? vorhanden.Inhalt + inhalt : inhalt;
            vorhanden.Geaendert = Uhr.Jetzt;
            return vorhanden;
        }
        var (e, name) = ElternUndName(absolut, wer);
        if (!Darf(e, wer, Zugriff.Schreiben) || !Darf(e, wer, Zugriff.Ausfuehren)) throw DateiFehler.KeineBerechtigung();
        var neu = new Knoten { Name = name, Art = Knotenart.Datei, Modus = 0b110_110_110 & ~umask, Besitzer = wer.Name, Gruppe = wer.Hauptgruppe, Geaendert = Uhr.Jetzt, Inhalt = inhalt, Eltern = e };
        if ((e.Modus & 0b010_000_000_000) != 0) neu.Gruppe = e.Gruppe;
        e.Kinder[name] = neu;
        e.Geaendert = Uhr.Jetzt;
        return neu;
    }

    public Knoten VerzeichnisAnlegen(string absolut, Benutzerkontext wer, int umask = 0b000_010_010)
    {
        if (Finden(absolut, false, wer) is not null) throw DateiFehler.Existiert();
        var (e, name) = ElternUndName(absolut, wer);
        if (!Darf(e, wer, Zugriff.Schreiben) || !Darf(e, wer, Zugriff.Ausfuehren)) throw DateiFehler.KeineBerechtigung();
        var neu = new Knoten { Name = name, Art = Knotenart.Verzeichnis, Modus = 0b111_111_111 & ~umask, Besitzer = wer.Name, Gruppe = wer.Hauptgruppe, Geaendert = Uhr.Jetzt, Eltern = e };
        if ((e.Modus & 0b010_000_000_000) != 0) { neu.Gruppe = e.Gruppe; neu.Modus |= 0b010_000_000_000; }
        e.Kinder[name] = neu;
        e.Geaendert = Uhr.Jetzt;
        return neu;
    }

    /// <summary>Entfernt einen Eintrag (Schreibrecht im Elternordner, Sticky-Bit beachten).</summary>
    public void Entfernen(Knoten k, Benutzerkontext wer)
    {
        var e = k.Eltern ?? throw DateiFehler.KeineBerechtigung();
        if (!Darf(e, wer, Zugriff.Schreiben) || !Darf(e, wer, Zugriff.Ausfuehren)) throw DateiFehler.KeineBerechtigung();
        if ((e.Modus & 0b001_000_000_000) != 0 && !wer.IstRoot && k.Besitzer != wer.Name && e.Besitzer != wer.Name)
            throw new DateiFehler("Die Operation ist nicht erlaubt");
        e.Kinder.Remove(k.Name);
        e.Geaendert = Uhr.Jetzt;
    }

    public void Einhaengen(Knoten eltern, Knoten k, string name)
    {
        k.Name = name;
        k.Eltern = eltern;
        eltern.Kinder[name] = k;
        eltern.Geaendert = Uhr.Jetzt;
    }

    public IEnumerable<Knoten> Alle(Knoten start)
    {
        yield return start;
        if (!start.IstVerzeichnis) yield break;
        foreach (var k in start.Kinder.Values)
            foreach (var u in Alle(k)) yield return u;
    }

    // ---- Bequeme Helfer für Szenarien (ohne Rechteprüfung) ----

    public Knoten Ordner(string pfad, string besitzer = "root", string gruppe = "root", int modus = 0b111_101_101)
    {
        var k = Wurzel;
        foreach (var t in pfad.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!k.Kinder.TryGetValue(t, out var kind))
            {
                kind = new Knoten { Name = t, Art = Knotenart.Verzeichnis, Modus = modus, Besitzer = besitzer, Gruppe = gruppe, Geaendert = Uhr.Start, Eltern = k };
                k.Kinder[t] = kind;
            }
            k = kind;
        }
        k.Besitzer = besitzer; k.Gruppe = gruppe; k.Modus = modus;
        return k;
    }

    public Knoten Datei(string pfad, string inhalt, string besitzer = "root", string gruppe = "root", int modus = 0b110_100_100, DateTime? zeit = null)
    {
        int i = pfad.LastIndexOf('/');
        var e = Finden(i <= 0 ? "/" : pfad[..i]) ?? Ordner(i <= 0 ? "/" : pfad[..i]);
        var k = new Knoten { Name = pfad[(i + 1)..], Art = Knotenart.Datei, Inhalt = inhalt, Besitzer = besitzer, Gruppe = gruppe, Modus = modus, Geaendert = zeit ?? Uhr.Start, Eltern = e };
        e.Kinder[k.Name] = k;
        return k;
    }

    public Knoten Link(string pfad, string ziel, string besitzer = "root", string gruppe = "root")
    {
        int i = pfad.LastIndexOf('/');
        var e = Finden(i <= 0 ? "/" : pfad[..i]) ?? Ordner(pfad[..i]);
        var k = new Knoten { Name = pfad[(i + 1)..], Art = Knotenart.Link, LinkZiel = ziel, Besitzer = besitzer, Gruppe = gruppe, Modus = 0b111_111_111, Geaendert = Uhr.Start, Eltern = e };
        e.Kinder[k.Name] = k;
        return k;
    }
}

/// <summary>Feste Uhr der Simulation, damit Ausgaben bei jedem Lauf gleich sind.</summary>
public static class Uhr
{
    public static readonly DateTime Start = new(2026, 12, 8, 8, 30, 0);
    public static readonly DateTime Jetzt = new(2026, 12, 8, 9, 15, 0);
    static readonly string[] Monate = { "Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez" };
    public static string LsZeit(DateTime t) => $"{Monate[t.Month - 1]} {t.Day,2} {t:HH:mm}";
    public static string DateText(DateTime t)
    {
        string[] tage = { "So", "Mo", "Di", "Mi", "Do", "Fr", "Sa" };
        return $"{tage[(int)t.DayOfWeek]} {t.Day,2}. {Monate[t.Month - 1]} {t:HH:mm:ss} CET {t.Year}";
    }
}
