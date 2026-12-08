using System.Globalization;
using System.Text;

namespace LinuxLab.Engine.Simulation;

public sealed partial class Shell
{
    public static readonly Dictionary<string, Func<Aufruf, int>> Programme = ProgrammeAufbauen();

    static Dictionary<string, Func<Aufruf, int>> ProgrammeAufbauen()
    {
        var d = new Dictionary<string, Func<Aufruf, int>>(StringComparer.Ordinal);
        BefehleDateien.Registrieren(d);
        BefehleText.Registrieren(d);
        BefehleBenutzer.Registrieren(d);
        BefehleSystem.Registrieren(d);
        BefehleNetz.Registrieren(d);
        foreach (var k in d.Keys.ToList())
        {
            var f = d[k];
            d[k] = a =>
            {
                if (a.Args.Count == 1 && a.Args[0] == "--help" && Hilfe.Kurz(a.Name) is { } h) { a.Text(h); return 0; }
                if (a.Args.Count == 1 && a.Args[0] == "--version") { a.Zeile($"{a.Name} (LinuxLab-Simulation) 1.0"); return 0; }
                return f(a);
            };
        }
        return d;
    }
}

static class Werkzeug
{
    public static bool IstTerminal(Aufruf a) => a.Aus is not Puffer && a.M.Interaktiv;

    public static string Zitat(string s) => s.Any(c => c is ' ' or '\'' or '"' or '*' or '$') ? "'" + s.Replace("'", "'\\''") + "'" : s;

    public static Knoten? Holen(Aufruf a, string pfad, out string fehler, bool folgen = true)
    {
        fehler = "";
        try
        {
            var k = a.M.Fs.Finden(a.Pfad(pfad), folgen, a.Wer);
            if (k is null) fehler = "Datei oder Verzeichnis nicht gefunden";
            return k;
        }
        catch (DateiFehler f) { fehler = f.Message; return null; }
    }

    /// <summary>Liest Dateien oder stdin (bei „-“ oder ohne Dateien). Fehler werden gemeldet.</summary>
    public static IEnumerable<(string name, string inhalt)> Eingaben(Aufruf a, List<string> dateien, Action<string, string> fehler)
    {
        if (dateien.Count == 0) { yield return ("-", a.Stdin); yield break; }
        foreach (var d in dateien)
        {
            if (d == "-") { yield return ("-", a.Stdin); continue; }
            var k = Holen(a, d, out var f);
            if (k is null) { fehler(d, f); continue; }
            if (k.IstVerzeichnis) { fehler(d, "Ist ein Verzeichnis"); continue; }
            if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) { fehler(d, "Keine Berechtigung"); continue; }
            yield return (d, Lesbar(k.Inhalt));
        }
    }

    public static string Lesbar(string inhalt)
    {
        if (inhalt.StartsWith(Shell.ProgrammKennung, StringComparison.Ordinal)) return "\u007fELF\u0002\u0001\u0001 (Programmdatei – in LinuxLab nur simuliert)\n";
        if (inhalt.StartsWith(Archiv.Kennung, StringComparison.Ordinal)) return "\u001f\u008b (komprimierte Binärdaten)\n";
        return inhalt;
    }

    public static List<string> Zeilen(string text)
    {
        if (text.Length == 0) return new List<string>();
        var l = text.Split('\n').ToList();
        if (text.EndsWith('\n')) l.RemoveAt(l.Count - 1);
        return l;
    }

    public static string Menschlich(long bytes, bool ls = true)
    {
        if (bytes < 1024) return bytes.ToString();
        string[] e = { "K", "M", "G", "T" };
        double w = bytes; int i = -1;
        while (w >= 1024 && i < 3) { w /= 1024; i++; }
        string z = w < 10 ? (Math.Ceiling(w * 10) / 10).ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) : Math.Ceiling(w).ToString(CultureInfo.InvariantCulture);
        return z + e[i];
    }

    public static long Bloecke(Knoten k) => k.IstVerzeichnis ? 4 : k.IstLink ? 0 : (long)Math.Ceiling(k.Groesse / 4096.0) * 4;

    public static string Name(Knoten k) => k.Name == "" ? "/" : k.Name;
}

public static class BefehleDateien
{
    public static void Registrieren(Dictionary<string, Func<Aufruf, int>> d)
    {
        d["ls"] = Ls; d["dir"] = Ls; d["cat"] = Cat; d["mkdir"] = Mkdir; d["rmdir"] = Rmdir; d["touch"] = Touch;
        d["cp"] = Cp; d["mv"] = Mv; d["rm"] = Rm; d["ln"] = Ln; d["stat"] = Stat; d["file"] = FileB; d["tree"] = Tree;
        d["find"] = Find.Ausfuehren; d["du"] = Du; d["df"] = Df; d["basename"] = Basename; d["dirname"] = Dirname;
        d["realpath"] = Realpath; d["readlink"] = Realpath; d["head"] = Head; d["tail"] = Tail; d["less"] = Less; d["more"] = Less;
        d["wc"] = Wc; d["tar"] = Tar; d["gzip"] = Gzip; d["gunzip"] = a => Gzip(a, true); d["zcat"] = Zcat;
        d["nano"] = Editor; d["vi"] = Editor; d["vim"] = Editor; d["editor"] = Editor; d["mcedit"] = Editor;
    }

    // ------------------------------------------------------------ ls

    [ThreadStatic] static bool lsNumerisch;

    static int Ls(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "laAhRd1trSFipn");
        if (o.HatLang("numeric-uid-gid")) o.Flags.Add('n');
        lsNumerisch = o.Hat('n'); if (lsNumerisch) o.Flags.Add('l');
        foreach (var (lang1, kurz1) in new[] { ("all", 'a'), ("almost-all", 'A'), ("human-readable", 'h'), ("recursive", 'R'), ("directory", 'd'), ("classify", 'F'), ("reverse", 'r') })
            if (o.HatLang(lang1)) o.Flags.Add(kurz1);
        if (o.Lang.TryGetValue("sort", out var sortArt)) o.Flags.Add(sortArt switch { "time" => 't', "size" => 'S', _ => '1' });
        if (o.Unbekannt is not null) return a.Fehler($"Ungültige Option -- '{o.Unbekannt}'\n„ls --help“ liefert weitere Informationen.", 2);
        bool lang = o.Hat('l'), alle = o.Hat('a'), fastAlle = o.Hat('A'), mensch = o.Hat('h'), rek = o.Hat('R'), nurOrdner = o.Hat('d');
        bool einzeln = o.Hat('1') || lang || !Werkzeug.IstTerminal(a);
        var ziele = o.Rest.Count == 0 ? new List<string> { "." } : o.Rest;
        int st = 0;
        var dateien = new List<(string anzeige, Knoten k)>();
        var ordner = new List<(string anzeige, Knoten k)>();
        foreach (var z in ziele)
        {
            var k = Werkzeug.Holen(a, z, out var f, folgen: !(lang && !z.EndsWith('/')) || nurOrdner);
            if (k is null) { a.Err.Schreiben($"ls: Zugriff auf '{z}' nicht möglich: {f}\n"); st = 2; continue; }
            if (k.IstLink && !lang) { try { k = a.M.Fs.Finden(a.Pfad(z), true, a.Wer) ?? k; } catch (DateiFehler) { } }
            if (k.IstVerzeichnis && !nurOrdner) ordner.Add((z, k)); else dateien.Add((z, k));
        }
        bool erste = true;
        if (dateien.Count > 0)
        {
            Ausgeben(a, dateien.Select(x => (x.anzeige, x.k)).ToList(), lang, mensch, einzeln, o, false);
            erste = false;
        }
        bool kopf = ziele.Count > 1 || rek;
        var warteschlange = new List<(string, Knoten)>(ordner);
        for (int i = 0; i < warteschlange.Count; i++)
        {
            var (anzeige, k) = warteschlange[i];
            if (!erste) a.Zeile("");
            erste = false;
            if (kopf) a.Zeile(anzeige + ":");
            if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen))
            {
                a.Err.Schreiben($"ls: Öffnen von Verzeichnis '{anzeige}' nicht möglich: Keine Berechtigung\n"); st = 2; continue;
            }
            var eintraege = new List<(string, Knoten)>();
            if (alle) { eintraege.Add((".", k)); eintraege.Add(("..", k.Eltern ?? k)); }
            foreach (var kind in k.Kinder.Values)
            {
                if (kind.Name.StartsWith('.') && !alle && !fastAlle) continue;
                eintraege.Add((kind.Name, kind));
            }
            if (lang) a.Zeile("insgesamt " + eintraege.Sum(e => Werkzeug.Bloecke(e.Item2)));
            Ausgeben(a, eintraege, lang, mensch, einzeln, o, true);
            if (rek)
            {
                var unter = eintraege.Where(e => e.Item2.IstVerzeichnis && e.Item1 is not "." and not ".." && !e.Item2.IstLink)
                    .OrderBy(e => e.Item1, Comparer<string>.Create(Sortierung.Vergleich))
                    .Select(e => ((anzeige.EndsWith('/') ? anzeige : anzeige + "/") + e.Item1, e.Item2)).ToList();
                warteschlange.InsertRange(i + 1, unter);
            }
        }
        return st;
    }

    static void Ausgeben(Aufruf a, List<(string name, Knoten k)> e, bool lang, bool mensch, bool einzeln, Optionen o, bool imOrdner)
    {
        var vergleich = Comparer<string>.Create(Sortierung.Vergleich);
        IEnumerable<(string name, Knoten k)> sortiert = e.OrderBy(x => x.name, vergleich);
        if (o.Hat('S')) sortiert = e.OrderByDescending(x => x.k.Groesse).ThenBy(x => x.name, vergleich);
        if (o.Hat('t')) sortiert = e.OrderByDescending(x => x.k.Geaendert).ThenBy(x => x.name, vergleich);
        var liste = sortiert.ToList();
        if (o.Hat('r')) liste.Reverse();
        string Endung(Knoten k) => o.Hat('p') && !o.Hat('F') ? (k.IstVerzeichnis ? "/" : "") : !o.Hat('F') ? "" : k.IstVerzeichnis ? "/" : k.IstLink ? "@" : (k.Modus & 0b001_001_001) != 0 ? "*" : "";
        if (!lang)
        {
            var namen = liste.Select(x => x.name + Endung(x.k)).ToList();
            if (einzeln) { foreach (var n in namen) a.Zeile(n); return; }
            Spalten(a, namen);
            return;
        }
        int Links(Knoten k) => k.IstVerzeichnis ? 2 + k.Kinder.Values.Count(x => x.IstVerzeichnis) : 1;
        var zeilen = liste.Select(x => (
            r: x.k.RechteText(), l: Links(x.k).ToString(),
            b: lsNumerisch ? (a.M.PasswdLesen().FirstOrDefault(p => p.Name == x.k.Besitzer)?.Uid.ToString() ?? x.k.Besitzer) : x.k.Besitzer,
            g: lsNumerisch ? (a.M.GruppenLesen().FirstOrDefault(p => p.Name == x.k.Gruppe)?.Gid.ToString() ?? x.k.Gruppe) : x.k.Gruppe,
            s: mensch ? Werkzeug.Menschlich(x.k.Groesse) : x.k.Groesse.ToString(),
            z: Uhr.LsZeit(x.k.Geaendert), n: x.name + Endung(x.k) + (x.k.IstLink ? " -> " + x.k.LinkZiel : ""))).ToList();
        if (zeilen.Count == 0) return;
        int wl = zeilen.Max(z => z.l.Length), wb = zeilen.Max(z => z.b.Length), wg = zeilen.Max(z => z.g.Length), ws = zeilen.Max(z => z.s.Length);
        foreach (var z in zeilen)
            a.Zeile($"{z.r} {z.l.PadLeft(wl)} {z.b.PadRight(wb)} {z.g.PadRight(wg)} {z.s.PadLeft(ws)} {z.z} {z.n}");
    }

    public static void Spalten(Aufruf a, List<string> namen)
    {
        if (namen.Count == 0) return;
        const int breite = 80;
        if (namen.Sum(n => n.Length + 2) - 2 <= breite) { a.Zeile(string.Join("  ", namen)); return; }
        for (int zeilen = 1; zeilen <= namen.Count; zeilen++)
        {
            int spalten = (namen.Count + zeilen - 1) / zeilen;
            var breiten = new int[spalten];
            for (int s = 0; s < spalten; s++)
                for (int z = 0; z < zeilen; z++) { int i = s * zeilen + z; if (i < namen.Count) breiten[s] = Math.Max(breiten[s], namen[i].Length); }
            if (breiten.Sum() + 2 * (spalten - 1) > breite && zeilen < namen.Count) continue;
            for (int z = 0; z < zeilen; z++)
            {
                var sb = new StringBuilder();
                for (int s = 0; s < spalten; s++)
                {
                    int i = s * zeilen + z;
                    if (i >= namen.Count) continue;
                    bool letzte = s == spalten - 1 || (s + 1) * zeilen + z >= namen.Count;
                    sb.Append(letzte ? namen[i] : namen[i].PadRight(breiten[s] + 2));
                }
                a.Zeile(sb.ToString().TrimEnd());
            }
            return;
        }
    }

    // ------------------------------------------------------------ cat, head, tail, less, wc

    static int Cat(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "nAbsETvet");
        bool zeigeEnde = o.Hat('E') || o.Hat('A') || o.Hat('e'), zeigeTab = o.Hat('T') || o.Hat('A') || o.Hat('t');
        int st = 0, nr = 1;
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, o.Rest, (d, f) => { a.Err.Schreiben($"cat: {d}: {f}\n"); st = 1; }))
        {
            if (!o.Hat('n') && !o.Hat('b') && !zeigeEnde && !zeigeTab) { a.Text(inhalt); continue; }
            foreach (var z in Werkzeug.Zeilen(inhalt))
            {
                if (o.Hat('b') && z.Length == 0) { a.Zeile(""); continue; }
                a.Zeile((o.Hat('n') || o.Hat('b') ? $"{nr++,6}\t" : "") + (zeigeTab ? z.Replace("\t", "^I") : z) + (zeigeEnde ? "$" : ""));
            }
        }
        return st;
    }

    static int Head(Aufruf a) => KopfEnde(a, true);
    static int Tail(Aufruf a) => KopfEnde(a, false);

    static int KopfEnde(Aufruf a, bool kopf)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "nc", zahlOption: true, erlaubt: "nqvcfF");
        string nText = o.Wert('n') ?? o.Wert('#') ?? "10";
        bool abZeile = !kopf && nText.StartsWith('+');
        if (!int.TryParse(nText.TrimStart('+', '-'), out int n)) return a.Fehler($"ungültige Anzahl von Zeilen: „{nText}“");
        int st = 0;
        var eingaben = Werkzeug.Eingaben(a, o.Rest, (d, f) => { a.Err.Schreiben($"{a.Name}: '{d}' kann nicht zum Lesen geöffnet werden: {f}\n"); st = 1; }).ToList();
        bool koepfe = eingaben.Count > 1 && !o.Hat('q');
        bool erste = true;
        foreach (var (name, inhalt) in eingaben)
        {
            if (koepfe) { if (!erste) a.Zeile(""); a.Zeile($"==> {name} <=="); }
            erste = false;
            if (o.Wert('c') is { } c && int.TryParse(c, out var bytes))
            {
                a.Text(kopf ? new string(inhalt.Take(bytes).ToArray()) : inhalt[Math.Max(0, inhalt.Length - bytes)..]);
                continue;
            }
            var z = Werkzeug.Zeilen(inhalt);
            IEnumerable<string> teil = kopf
                ? (nText.StartsWith('-') ? z.Take(Math.Max(0, z.Count - n)) : z.Take(n))
                : abZeile ? z.Skip(Math.Max(0, n - 1)) : z.Skip(Math.Max(0, z.Count - n));
            foreach (var x in teil) a.Zeile(x);
        }
        if (!kopf && (o.Hat('f') || o.Hat('F')))
            a.Err.Schreiben("(tail -f: In LinuxLab kommen keine neuen Zeilen dazu, die Ausgabe endet hier.)\n");
        return st;
    }

    static int Less(Aufruf a)
    {
        int st = 0;
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, a.Args.Where(x => !x.StartsWith('-')).ToList(), (d, f) => { a.Err.Schreiben($"{d}: {f}\n"); st = 1; }))
            a.Text(inhalt);
        return st;
    }

    static int Wc(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "lwcmL");
        bool l = o.Hat('l'), w = o.Hat('w'), c = o.Hat('c') || o.Hat('m');
        if (!l && !w && !c) l = w = c = true;
        int st = 0;
        var werte = new List<(long l, long w, long c, string name)>();
        foreach (var (name, inhalt) in Werkzeug.Eingaben(a, o.Rest, (d, f) => { a.Err.Schreiben($"wc: {d}: {f}\n"); st = 1; }))
            werte.Add((inhalt.Count(ch => ch == '\n'), inhalt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length, o.Hat('m') ? inhalt.Length : Encoding.UTF8.GetByteCount(inhalt), name));
        if (werte.Count > 1) werte.Add((werte.Sum(x => x.l), werte.Sum(x => x.w), werte.Sum(x => x.c), "insgesamt"));
        bool nurEins = (l ? 1 : 0) + (w ? 1 : 0) + (c ? 1 : 0) == 1;
        int breite = nurEins && o.Rest.Count <= 1 ? 0 : werte.Count == 0 ? 0 : Math.Max(werte.Max(x => Math.Max(x.l, Math.Max(x.w, x.c))).ToString().Length, o.Rest.Count == 0 ? 7 : 1);
        foreach (var x in werte)
        {
            var teile = new List<string>();
            if (l) teile.Add(x.l.ToString().PadLeft(breite));
            if (w) teile.Add(x.w.ToString().PadLeft(breite));
            if (c) teile.Add(x.c.ToString().PadLeft(breite));
            a.Zeile(string.Join(' ', teile) + (x.name == "-" ? "" : " " + x.name));
        }
        return st;
    }

    // ------------------------------------------------------------ Anlegen, Kopieren, Löschen

    static int Mkdir(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "m", erlaubt: "pvm");
        if (o.Rest.Count == 0) return a.Fehler("Fehlender Operand\n„mkdir --help“ liefert weitere Informationen.");
        int st = 0;
        foreach (var z in o.Rest)
        {
            var pfad = a.Pfad(z);
            try
            {
                if (o.Hat('p'))
                {
                    var teile = pfad.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    string akt = "";
                    foreach (var t in teile)
                    {
                        akt += "/" + t;
                        var k = a.M.Fs.Finden(akt, true, a.Wer);
                        if (k is not null) { if (!k.IstVerzeichnis) throw DateiFehler.Existiert(); continue; }
                        a.M.Fs.VerzeichnisAnlegen(akt, a.Wer, a.Sh.Umask);
                        if (o.Hat('v')) a.Zeile($"mkdir: Verzeichnis '{akt}' angelegt");
                    }
                }
                else
                {
                    var neu = a.M.Fs.VerzeichnisAnlegen(pfad, a.Wer, a.Sh.Umask);
                    if (o.Wert('m') is { } m) neu.Modus = Convert.ToInt32(m, 8);
                    if (o.Hat('v')) a.Zeile($"mkdir: Verzeichnis '{z}' angelegt");
                }
            }
            catch (DateiFehler f) { a.Err.Schreiben($"mkdir: das Verzeichnis »{z}« kann nicht angelegt werden: {f.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Rmdir(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "pv");
        if (o.Rest.Count == 0) return a.Fehler("Fehlender Operand");
        int st = 0;
        foreach (var z in o.Rest)
        {
            var k = Werkzeug.Holen(a, z, out var f, folgen: false);
            try
            {
                if (k is null) throw new DateiFehler(f);
                if (!k.IstVerzeichnis) throw DateiFehler.KeinVerzeichnis();
                if (k.Kinder.Count > 0) throw DateiFehler.NichtLeer();
                a.M.Fs.Entfernen(k, a.Wer);
            }
            catch (DateiFehler e) { a.Err.Schreiben($"rmdir: konnte '{z}' nicht entfernen: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Touch(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "dtr", erlaubt: "acmdtr");
        if (o.Rest.Count == 0) return a.Fehler("Fehlender Dateioperand");
        int st = 0;
        foreach (var z in o.Rest)
        {
            var pfad = a.Pfad(z);
            try
            {
                var k = a.M.Fs.Finden(pfad, true, a.Wer);
                if (k is null) { if (!o.Hat('c')) a.M.Fs.DateiSchreiben(pfad, "", a.Wer, false, a.Sh.Umask); }
                else
                {
                    if (!Dateisystem.Darf(k, a.Wer, Zugriff.Schreiben) && k.Besitzer != a.Wer.Name && !a.Wer.IstRoot) throw DateiFehler.KeineBerechtigung();
                    k.Geaendert = Uhr.Jetzt;
                }
            }
            catch (DateiFehler f) { a.Err.Schreiben($"touch: '{z}' kann nicht berührt werden: {f.Message}\n"); st = 1; }
        }
        return st;
    }

    static Knoten Kopie(Knoten q, Benutzerkontext wer, bool erhalten, int umask)
    {
        var k = q.Klonen(null);
        foreach (var x in new Dateisystem().Alle(k))
        {
            x.Geaendert = erhalten ? x.Geaendert : Uhr.Jetzt;
            if (!erhalten || !wer.IstRoot) { x.Besitzer = wer.Name; x.Gruppe = wer.Hauptgruppe; }
            if (!erhalten) x.Modus = x.Modus & ~umask & 0b111_111_111 | 0;
        }
        return k;
    }

    static int Cp(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "t", erlaubt: "rRavpfint", langMitWert: new[] { "target-directory" });
        if (o.Wert('t') is { } zielOrdner) o.Rest.Add(zielOrdner);
        else if (o.Lang.TryGetValue("target-directory", out var zo)) o.Rest.Add(zo);
        bool rek = o.Hat('r') || o.Hat('R') || o.Hat('a');
        bool erhalten = o.Hat('a') || o.Hat('p');
        if (o.Rest.Count < 2) return a.Fehler(o.Rest.Count == 0 ? "Fehlender Dateioperand" : $"Fehlender Zieldatei-Operand hinter '{o.Rest[0]}'");
        var quellen = o.Rest.Take(o.Rest.Count - 1).ToList();
        var zielText = o.Rest[^1];
        var zielPfad = a.Pfad(zielText);
        Knoten? ziel;
        try { ziel = a.M.Fs.Finden(zielPfad, true, a.Wer); } catch (DateiFehler f) { return a.Fehler($"Aufruf von stat für '{zielText}' nicht möglich: {f.Message}"); }
        if (quellen.Count > 1 && ziel is not { IstVerzeichnis: true }) return a.Fehler($"Ziel '{zielText}' ist kein Verzeichnis");
        int st = 0;
        foreach (var q in quellen)
        {
            var qk = Werkzeug.Holen(a, q, out var f);
            if (qk is null) { a.Err.Schreiben($"cp: der Aufruf von stat für '{q}' ist nicht möglich: {f}\n"); st = 1; continue; }
            if (qk.IstVerzeichnis && !rek) { a.Err.Schreiben($"cp: -r nicht angegeben; Verzeichnis '{q}' wird ausgelassen\n"); st = 1; continue; }
            if (!Dateisystem.Darf(qk, a.Wer, Zugriff.Lesen)) { a.Err.Schreiben($"cp: '{q}' kann nicht zum Lesen geöffnet werden: Keine Berechtigung\n"); st = 1; continue; }
            if (qk.IstVerzeichnis && a.M.Fs.Alle(qk).Any(x => !Dateisystem.Darf(x, a.Wer, Zugriff.Lesen))) { a.Err.Schreiben($"cp: Verzeichnis '{q}' kann nicht gelesen werden: Keine Berechtigung\n"); st = 1; continue; }
            try
            {
                string zielVoll = ziel is { IstVerzeichnis: true } ? Dateisystem.Normalisieren(Werkzeug.Name(qk), zielPfad) : zielPfad;
                if (zielVoll == qk.Pfad) { a.Err.Schreiben($"cp: '{q}' und '{zielText}' sind die gleiche Datei\n"); st = 1; continue; }
                if (qk.IstDatei)
                {
                    var vorher = a.M.Fs.Finden(zielVoll, true, a.Wer);
                    if (vorher is { IstVerzeichnis: true }) throw DateiFehler.IstVerzeichnis();
                    var neu = a.M.Fs.DateiSchreiben(zielVoll, qk.Inhalt, a.Wer, false, a.Sh.Umask);
                    if (vorher is null) neu.Modus = qk.Modus & ~a.Sh.Umask & 0b111_111_111;
                    if (erhalten) { neu.Modus = qk.Modus; neu.Geaendert = qk.Geaendert; if (a.Wer.IstRoot) { neu.Besitzer = qk.Besitzer; neu.Gruppe = qk.Gruppe; } }
                }
                else
                {
                    var vorher = a.M.Fs.Finden(zielVoll, true, a.Wer);
                    if (vorher is not null && !vorher.IstVerzeichnis) throw DateiFehler.KeinVerzeichnis();
                    var (eltern, name) = a.M.Fs.ElternUndName(zielVoll, a.Wer);
                    if (!Dateisystem.Darf(eltern, a.Wer, Zugriff.Schreiben)) throw DateiFehler.KeineBerechtigung();
                    var kopie = Kopie(qk, a.Wer, erhalten, a.Sh.Umask);
                    if (!erhalten) foreach (var x in a.M.Fs.Alle(kopie)) x.Modus = (x.IstVerzeichnis ? 0b111_111_111 : 0b110_110_110 | (x.Modus & 0b001_001_001)) & ~a.Sh.Umask;
                    if (vorher is not null) { foreach (var kind in kopie.Kinder.Values.ToList()) a.M.Fs.Einhaengen(vorher, kind, kind.Name); }
                    else a.M.Fs.Einhaengen(eltern, kopie, name);
                }
                if (o.Hat('v')) a.Zeile($"'{q}' -> '{(ziel is { IstVerzeichnis: true } ? zielText.TrimEnd('/') + "/" + Werkzeug.Name(qk) : zielText)}'");
            }
            catch (DateiFehler e) { a.Err.Schreiben($"cp: '{zielText}' kann nicht angelegt werden: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Mv(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "vfin");
        if (o.Rest.Count < 2) return a.Fehler(o.Rest.Count == 0 ? "Fehlender Dateioperand" : $"Fehlender Zieldatei-Operand hinter '{o.Rest[0]}'");
        var quellen = o.Rest.Take(o.Rest.Count - 1).ToList();
        var zielText = o.Rest[^1];
        var zielPfad = a.Pfad(zielText);
        Knoten? ziel;
        try { ziel = a.M.Fs.Finden(zielPfad, true, a.Wer); } catch (DateiFehler f) { return a.Fehler($"Aufruf von stat für '{zielText}' nicht möglich: {f.Message}"); }
        if (quellen.Count > 1 && ziel is not { IstVerzeichnis: true }) return a.Fehler($"Ziel '{zielText}' ist kein Verzeichnis");
        int st = 0;
        foreach (var q in quellen)
        {
            var qk = Werkzeug.Holen(a, q, out var f, folgen: false);
            if (qk is null) { a.Err.Schreiben($"mv: der Aufruf von stat für '{q}' ist nicht möglich: {f}\n"); st = 1; continue; }
            try
            {
                string zielVoll = ziel is { IstVerzeichnis: true } ? Dateisystem.Normalisieren(Werkzeug.Name(qk), zielPfad) : zielPfad;
                if (zielVoll == qk.Pfad || (zielVoll + "/").StartsWith(qk.Pfad + "/", StringComparison.Ordinal))
                {
                    a.Err.Schreiben($"mv: '{q}' kann nicht in ein Unterverzeichnis von sich selbst verschoben werden\n"); st = 1; continue;
                }
                var (eltern, name) = a.M.Fs.ElternUndName(zielVoll, a.Wer);
                if (!Dateisystem.Darf(eltern, a.Wer, Zugriff.Schreiben)) throw DateiFehler.KeineBerechtigung();
                var vorhanden = eltern.Kinder.GetValueOrDefault(name);
                if (vorhanden is { IstVerzeichnis: true } && !qk.IstVerzeichnis) throw new DateiFehler("Ist ein Verzeichnis");
                if (vorhanden is { IstVerzeichnis: true } && vorhanden.Kinder.Count > 0) throw DateiFehler.NichtLeer();
                a.M.Fs.Entfernen(qk, a.Wer);
                a.M.Fs.Einhaengen(eltern, qk, name);
                if (o.Hat('v')) a.Zeile($"umbenannt '{q}' -> '{zielText}'");
            }
            catch (DateiFehler e) { a.Err.Schreiben($"mv: '{q}' kann nicht nach '{zielText}' verschoben werden: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Rm(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "rRfivd");
        bool rek = o.Hat('r') || o.Hat('R'), still = o.Hat('f');
        if (o.Rest.Count == 0) { if (still) return 0; return a.Fehler("Fehlender Operand\n„rm --help“ liefert weitere Informationen."); }
        int st = 0;
        foreach (var z in o.Rest)
        {
            var pfad = a.Pfad(z);
            if (pfad == "/") { a.Err.Schreiben("rm: Es ist gefährlich, rekursiv auf '/' zu arbeiten\nrm: --no-preserve-root verwenden, um diese Sicherheitsmaßnahme zu umgehen\n"); st = 1; continue; }
            var k = Werkzeug.Holen(a, z, out var f, folgen: false);
            if (k is null) { if (!still) { a.Err.Schreiben($"rm: das Entfernen von '{z}' ist nicht möglich: {f}\n"); st = 1; } continue; }
            if (k.IstVerzeichnis && !rek && !(o.Hat('d') && k.Kinder.Count == 0)) { a.Err.Schreiben($"rm: das Entfernen von '{z}' ist nicht möglich: Ist ein Verzeichnis\n"); st = 1; continue; }
            try
            {
                if (k.IstVerzeichnis)
                    foreach (var x in a.M.Fs.Alle(k).Where(x => x.IstVerzeichnis))
                        if (x.Kinder.Count > 0 && (!Dateisystem.Darf(x, a.Wer, Zugriff.Schreiben) || !Dateisystem.Darf(x, a.Wer, Zugriff.Ausfuehren)))
                            throw DateiFehler.KeineBerechtigung();
                a.M.Fs.Entfernen(k, a.Wer);
                if (o.Hat('v')) a.Zeile(k.IstVerzeichnis ? $"Verzeichnis '{z}' wurde entfernt" : $"'{z}' wurde entfernt");
            }
            catch (DateiFehler e) { a.Err.Schreiben($"rm: das Entfernen von '{z}' ist nicht möglich: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Ln(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "sfvn");
        if (o.Rest.Count < 1) return a.Fehler("Fehlender Dateioperand");
        var ziel = o.Rest[0];
        var name = o.Rest.Count > 1 ? o.Rest[1] : Path.GetFileName(ziel.TrimEnd('/'));
        var pfad = a.Pfad(name);
        try
        {
            var vorhanden = a.M.Fs.Finden(pfad, false, a.Wer);
            if (vorhanden is { IstVerzeichnis: true } && !o.Hat('n')) pfad = Dateisystem.Normalisieren(Path.GetFileName(ziel.TrimEnd('/')), pfad);
            if (a.M.Fs.Finden(pfad, false, a.Wer) is { } alt)
            {
                if (!o.Hat('f')) throw DateiFehler.Existiert();
                a.M.Fs.Entfernen(alt, a.Wer);
            }
            var (eltern, n) = a.M.Fs.ElternUndName(pfad, a.Wer);
            if (!Dateisystem.Darf(eltern, a.Wer, Zugriff.Schreiben)) throw DateiFehler.KeineBerechtigung();
            if (o.Hat('s'))
            {
                eltern.Kinder[n] = new Knoten { Name = n, Art = Knotenart.Link, LinkZiel = ziel, Besitzer = a.Wer.Name, Gruppe = a.Wer.Hauptgruppe, Modus = 0b111_111_111, Geaendert = Uhr.Jetzt, Eltern = eltern };
            }
            else
            {
                var q = a.M.Fs.Finden(a.Pfad(ziel), true, a.Wer) ?? throw DateiFehler.NichtGefunden();
                if (q.IstVerzeichnis) return a.Fehler($"'{ziel}': harte Verknüpfung auf Verzeichnis nicht zulässig");
                var kopie = q.Klonen(eltern); kopie.Name = n; eltern.Kinder[n] = kopie;
            }
            if (o.Hat('v')) a.Zeile($"'{name}' -> '{ziel}'");
            return 0;
        }
        catch (DateiFehler e) { return a.Fehler($"die symbolische Verknüpfung '{name}' konnte nicht angelegt werden: {e.Message}"); }
    }

    static int Stat(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "c", erlaubt: "cLt", langMitWert: new[] { "format", "printf" });
        string? format = o.Wert('c') ?? o.Lang.GetValueOrDefault("format") ?? o.Lang.GetValueOrDefault("printf");
        int st = 0;
        foreach (var z in o.Rest)
        {
            var k = Werkzeug.Holen(a, z, out var f, folgen: o.Hat('L'));
            if (k is null) { a.Err.Schreiben($"stat: Aufruf von stat für '{z}' nicht möglich: {f}\n"); st = 1; continue; }
            string typ = k.IstVerzeichnis ? "Verzeichnis" : k.IstLink ? "symbolische Verknüpfung" : k.Groesse == 0 ? "reguläre leere Datei" : "reguläre Datei";
            var benutzer = a.M.PasswdLesen().FirstOrDefault(p => p.Name == k.Besitzer);
            var gruppe = a.M.GruppenLesen().FirstOrDefault(g => g.Name == k.Gruppe);
            if (format is not null)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < format.Length; i++)
                {
                    if (format[i] == '\\' && i + 1 < format.Length && format[i + 1] == 'n') { sb.Append('\n'); i++; continue; }
                    if (format[i] != '%' || i + 1 >= format.Length) { sb.Append(format[i]); continue; }
                    char c = format[++i];
                    sb.Append(c switch
                    {
                        'a' => Rechte.Oktal(k.Modus), 'A' => k.RechteText(), 'U' => k.Besitzer, 'G' => k.Gruppe,
                        'u' => (benutzer?.Uid ?? 0).ToString(), 'g' => (gruppe?.Gid ?? 0).ToString(),
                        'n' => z, 's' => k.Groesse.ToString(), 'F' => typ, 'y' => k.Geaendert.ToString("yyyy-MM-dd HH:mm:ss.000000000 +0100"),
                        'N' => k.IstLink ? $"'{z}' -> '{k.LinkZiel}'" : $"'{z}'", '%' => "%", _ => "?",
                    });
                }
                a.Zeile(sb.ToString());
                continue;
            }
            a.Zeile($"  Datei: {(k.IstLink ? z + " -> " + k.LinkZiel : z)}");
            a.Zeile($"  Größe: {k.Groesse,-15} Blöcke: {Werkzeug.Bloecke(k) * 2,-10} EA Block: 4096   {typ}");
            a.Zeile($"Zugriff: ({Rechte.Oktal(k.Modus).PadLeft(4, '0')}/{k.RechteText()})  Uid: ({benutzer?.Uid ?? 0,5}/{k.Besitzer,8})   Gid: ({gruppe?.Gid ?? 0,5}/{k.Gruppe,8})");
            a.Zeile($"Modifiziert: {k.Geaendert:yyyy-MM-dd HH:mm:ss}.000000000 +0100");
        }
        return st;
    }

    static int FileB(Aufruf a)
    {
        int st = 0;
        foreach (var z in a.Args.Where(x => !x.StartsWith('-')))
        {
            var k = Werkzeug.Holen(a, z, out var f, folgen: false);
            if (k is null) { a.Zeile($"{z}: cannot open `{z}' (No such file or directory)"); st = 1; continue; }
            string art;
            if (k.IstLink) art = $"symbolic link to {k.LinkZiel}";
            else if (k.IstVerzeichnis) art = "directory";
            else if (k.Inhalt.Length == 0) art = "empty";
            else if (k.Inhalt.StartsWith(Shell.ProgrammKennung, StringComparison.Ordinal)) art = "ELF 64-bit LSB pie executable, x86-64, dynamically linked, stripped";
            else if (Archiv.Entpacken(k.Inhalt) is { } ar) art = ar.gz ? "gzip compressed data, from Unix" : "POSIX tar archive (GNU)";
            else if (k.Inhalt.StartsWith("#!/bin/bash") || k.Inhalt.StartsWith("#!/usr/bin/env bash")) art = "Bourne-Again shell script, ASCII text executable";
            else if (k.Inhalt.StartsWith("#!/bin/sh")) art = "POSIX shell script, ASCII text executable";
            else if (k.Name.EndsWith(".csv")) art = "CSV text";
            else if (k.Name.EndsWith(".html")) art = "HTML document, ASCII text";
            else if (k.Name.EndsWith(".jpg") || k.Name.EndsWith(".png")) art = k.Name.EndsWith(".png") ? "PNG image data, 800 x 600, 8-bit/color RGB" : "JPEG image data, JFIF standard 1.01";
            else art = k.Inhalt.Any(c => c > 127) ? "Unicode text, UTF-8 text" : "ASCII text";
            a.Zeile($"{z}: {art}");
        }
        return st;
    }

    static int Tree(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "L", erlaubt: "adfL");
        int maxTiefe = o.Wert('L') is { } l && int.TryParse(l, out var t) ? t : 100;
        var start = o.Rest.Count > 0 ? o.Rest[0] : ".";
        var k = Werkzeug.Holen(a, start, out var f);
        if (k is null || !k.IstVerzeichnis) { a.Zeile($"{start}  [error opening dir]\n\n0 Verzeichnisse, 0 Dateien"); return 2; }
        int ordner = 0, dateien = 0;
        a.Zeile(start);
        void Ebene(Knoten n, string einzug, int tiefe)
        {
            if (tiefe > maxTiefe) return;
            var kinder = n.Kinder.Values.Where(x => o.Hat('a') || !x.Name.StartsWith('.')).Where(x => !o.Hat('d') || x.IstVerzeichnis)
                .OrderBy(x => x.Name, Comparer<string>.Create(Sortierung.Vergleich)).ToList();
            for (int i = 0; i < kinder.Count; i++)
            {
                var x = kinder[i];
                bool letzter = i == kinder.Count - 1;
                a.Zeile(einzug + (letzter ? "└── " : "├── ") + x.Name + (x.IstLink ? " -> " + x.LinkZiel : ""));
                if (x.IstVerzeichnis) { ordner++; if (Dateisystem.Darf(x, a.Wer, Zugriff.Lesen)) Ebene(x, einzug + (letzter ? "    " : "│   "), tiefe + 1); }
                else dateien++;
            }
        }
        if (Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) Ebene(k, "", 1);
        a.Zeile("");
        a.Zeile(o.Hat('d') ? $"{ordner} {(ordner == 1 ? "Verzeichnis" : "Verzeichnisse")}" : $"{ordner} {(ordner == 1 ? "Verzeichnis" : "Verzeichnisse")}, {dateien} {(dateien == 1 ? "Datei" : "Dateien")}");
        return 0;
    }

    static int Du(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "d", erlaubt: "shacd", langMitWert: new[] { "max-depth" });
        var ziele = o.Rest.Count == 0 ? new List<string> { "." } : o.Rest;
        int maxTiefe = o.Wert('d') is { } d && int.TryParse(d, out var x) ? x : o.Lang.TryGetValue("max-depth", out var md) && int.TryParse(md, out var y) ? y : int.MaxValue;
        long gesamt = 0; int st = 0;
        string Groesse(long kb) => o.Hat('h') ? (kb < 1024 ? (kb == 0 ? "0" : kb + ",0K") : Werkzeug.Menschlich(kb * 1024)) : kb.ToString();
        foreach (var z in ziele)
        {
            var k = Werkzeug.Holen(a, z, out var f);
            if (k is null) { a.Err.Schreiben($"du: Zugriff auf '{z}' nicht möglich: {f}\n"); st = 1; continue; }
            long Summe(Knoten n, string anzeige, int tiefe)
            {
                if (!n.IstVerzeichnis) { long b = Werkzeug.Bloecke(n); if (o.Hat('a') && tiefe <= maxTiefe && tiefe > 0) a.Zeile($"{Groesse(b)}\t{anzeige}"); return b; }
                long s = 4;
                if (!Dateisystem.Darf(n, a.Wer, Zugriff.Lesen) || !Dateisystem.Darf(n, a.Wer, Zugriff.Ausfuehren))
                { a.Err.Schreiben($"du: Verzeichnis '{anzeige}' kann nicht gelesen werden: Keine Berechtigung\n"); st = 1; }
                else foreach (var kind in n.Kinder.Values.Where(c => !c.IstLink)) s += Summe(kind, anzeige.TrimEnd('/') + "/" + kind.Name, tiefe + 1);
                if (!o.Hat('s') && tiefe <= maxTiefe) a.Zeile($"{Groesse(s)}\t{anzeige}");
                return s;
            }
            long summe = Summe(k, z, 0);
            if (o.Hat('s')) a.Zeile($"{Groesse(summe)}\t{z}");
            gesamt += summe;
        }
        if (o.Hat('c')) a.Zeile($"{Groesse(gesamt)}\tinsgesamt");
        return st;
    }

    static int Df(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "hTt");
        long belegt = 6_812_344 + a.M.Fs.Alle(a.M.Fs.Wurzel).Sum(Werkzeug.Bloecke) / 4;
        var zeilen = new List<(string fs, string typ, long gr, long bel, string mp)>
        {
            ("tmpfs", "tmpfs", 401_092, 1_196, "/run"),
            ("/dev/sda2", "ext4", 30_787_492, belegt, "/"),
            ("tmpfs", "tmpfs", 2_005_456, 0, "/dev/shm"),
            ("/dev/sda1", "vfat", 524_252, 6_220, "/boot/efi"),
            ("/dev/sdb1", "ext4", 8_154_588, 24 + (a.M.Fs.Finden("/mnt/daten") is { } md ? a.M.Fs.Alle(md).Sum(Werkzeug.Bloecke) : 0), "/mnt/daten"),
        };
        string G(long kb) => o.Hat('h') ? Werkzeug.Menschlich(kb * 1024) : kb.ToString();
        a.Zeile(o.Hat('h') ? "Dateisystem    " + (o.Hat('T') ? "Typ   " : "") + "Größe Benutzt Verf. Verw% Eingehängt auf" : "Dateisystem    " + (o.Hat('T') ? "Typ   " : "") + "1K-Blöcke Benutzt Verfügbar Verw% Eingehängt auf");
        foreach (var z in zeilen)
        {
            long frei = z.gr - z.bel;
            int proz = z.gr == 0 ? 0 : (int)Math.Ceiling(z.bel * 100.0 / z.gr);
            var typ = o.Hat('T') ? z.typ.PadRight(6) : "";
            a.Zeile(o.Hat('h')
                ? $"{z.fs,-15}{typ}{G(z.gr),5} {G(z.bel),7} {G(frei),5} {proz,4}% {z.mp}"
                : $"{z.fs,-15}{typ}{z.gr,9} {z.bel,7} {frei,9} {proz,4}% {z.mp}");
        }
        return 0;
    }

    static int Basename(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Fehlender Operand");
        var n = a.Args[0].TrimEnd('/');
        n = n.Contains('/') ? n[(n.LastIndexOf('/') + 1)..] : n;
        if (a.Args.Count > 1 && n.EndsWith(a.Args[1]) && n != a.Args[1]) n = n[..^a.Args[1].Length];
        a.Zeile(n == "" ? "/" : n);
        return 0;
    }

    static int Dirname(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Fehlender Operand");
        var n = a.Args[0].TrimEnd('/');
        int i = n.LastIndexOf('/');
        a.Zeile(i < 0 ? "." : i == 0 ? "/" : n[..i]);
        return 0;
    }

    static int Realpath(Aufruf a)
    {
        int st = 0;
        foreach (var z in a.Args.Where(x => !x.StartsWith('-')))
        {
            var k = Werkzeug.Holen(a, z, out var f);
            if (k is null) { a.Err.Schreiben($"{a.Name}: {z}: {f}\n"); st = 1; continue; }
            a.Zeile(k.Pfad);
        }
        return st;
    }

    // ------------------------------------------------------------ tar und gzip

    static int Tar(Aufruf a)
    {
        var args = a.Args.ToList();
        if (args.Count > 0 && !args[0].StartsWith('-') && args[0].All(char.IsLetter)) args[0] = "-" + args[0];
        var o = Optionen.Lesen(args, mitWert: "fC", erlaubt: "cxtzvfCj", langMitWert: new[] { "directory", "file" });
        string? datei = o.Wert('f') ?? o.Lang.GetValueOrDefault("file");
        string? ziel = o.Wert('C') ?? o.Lang.GetValueOrDefault("directory");
        bool erstellen = o.Hat('c') || o.HatLang("create"), auspacken = o.Hat('x') || o.HatLang("extract"), auflisten = o.Hat('t') || o.HatLang("list");
        if (!erstellen && !auspacken && !auflisten) return a.Fehler("Sie müssen eine der Optionen „-Acdtrux“, „--delete“ oder „--test-label“ angeben\n„tar --help“ oder „tar --usage“ gibt weitere Informationen.", 2);
        if (datei is null) return a.Fehler("In der Simulation bitte mit -f eine Archivdatei angeben.", 2);
        if (erstellen)
        {
            if (o.Rest.Count == 0) return a.Fehler("Feiges Verweigern, ein leeres Archiv anzulegen", 2);
            var eintraege = new List<Archiv.Eintrag>();
            int st = 0;
            foreach (var q in o.Rest)
            {
                var qPfad = ziel is not null && !q.StartsWith('/') ? a.Pfad(ziel).TrimEnd('/') + "/" + q : q;
                var k = Werkzeug.Holen(a, qPfad, out var f);
                if (k is null) { a.Err.Schreiben($"tar: {q}: Funktion stat ist gescheitert: {f}\n"); st = 2; continue; }
                var basis = q.TrimStart('/').TrimEnd('/');
                if (q.StartsWith('/')) a.Err.Schreiben("tar: Entferne führende „/“ von Elementnamen\n");
                void Rein(Knoten n, string rel)
                {
                    if (!Dateisystem.Darf(n, a.Wer, Zugriff.Lesen)) { a.Err.Schreiben($"tar: {rel}: Funktion open ist gescheitert: Keine Berechtigung\n"); st = 2; return; }
                    eintraege.Add(new Archiv.Eintrag(rel + (n.IstVerzeichnis ? "/" : ""), n.IstVerzeichnis, n.IstVerzeichnis ? "" : n.Inhalt, n.Modus, n.Besitzer, n.Gruppe));
                    if (o.Hat('v')) a.Zeile(rel + (n.IstVerzeichnis ? "/" : ""));
                    if (n.IstVerzeichnis) foreach (var c in n.Kinder.Values.Where(c => !c.IstLink)) Rein(c, rel + "/" + c.Name);
                }
                Rein(k, basis);
            }
            try { a.M.Fs.DateiSchreiben(a.Pfad(datei), Archiv.Packen(eintraege, o.Hat('z') || o.Hat('j')), a.Wer, false, a.Sh.Umask); }
            catch (DateiFehler e) { return a.Fehler($"{datei}: Funktion open ist gescheitert: {e.Message}", 2); }
            return st;
        }
        var ak = Werkzeug.Holen(a, datei, out var fehler);
        if (ak is null) return a.Fehler($"{datei}: Funktion open ist gescheitert: {fehler}\ntar: Fehler ist nicht behebbar: Abbruch", 2);
        if (!Dateisystem.Darf(ak, a.Wer, Zugriff.Lesen)) return a.Fehler($"{datei}: Funktion open ist gescheitert: Keine Berechtigung", 2);
        var inhalt = Archiv.Entpacken(ak.Inhalt);
        if (inhalt is null) return a.Fehler("Das sieht nicht wie ein „tar“-Archiv aus.\ntar: Beende mit Fehlerstatus aufgrund vorheriger Fehler", 2);
        foreach (var e in inhalt.Value.eintraege)
        {
            if (o.Rest.Count > 0 && !o.Rest.Any(r => e.Pfad == r || e.Pfad.StartsWith(r.TrimEnd('/') + "/"))) continue;
            if (auflisten)
            {
                if (o.Hat('v')) a.Zeile($"{(e.Ordner ? "d" : "-")}{new Knoten { Modus = e.Modus }.RechteText()[1..]} {e.Besitzer}/{e.Gruppe} {System.Text.Encoding.UTF8.GetByteCount(e.Inhalt),8} 2026-12-08 08:30 {e.Pfad}");
                else a.Zeile(e.Pfad);
                continue;
            }
            if (o.Hat('v')) a.Zeile(e.Pfad);
            var basisOrdner = ziel is null ? a.Sh.Cwd : a.Pfad(ziel);
            var pfad = Dateisystem.Normalisieren(e.Pfad.TrimEnd('/'), basisOrdner);
            try
            {
                // Elternordner anlegen
                var teile = pfad.Split('/', StringSplitOptions.RemoveEmptyEntries);
                string akt = "";
                for (int i = 0; i < teile.Length - 1; i++)
                {
                    akt += "/" + teile[i];
                    if (a.M.Fs.Finden(akt, true, a.Wer) is null) a.M.Fs.VerzeichnisAnlegen(akt, a.Wer, a.Sh.Umask);
                }
                Knoten neu;
                if (e.Ordner) neu = a.M.Fs.Finden(pfad, true, a.Wer) ?? a.M.Fs.VerzeichnisAnlegen(pfad, a.Wer, a.Sh.Umask);
                else neu = a.M.Fs.DateiSchreiben(pfad, e.Inhalt, a.Wer, false, a.Sh.Umask);
                neu.Modus = a.Wer.IstRoot ? e.Modus : e.Modus & ~a.Sh.Umask;
                if (a.Wer.IstRoot) { neu.Besitzer = e.Besitzer; neu.Gruppe = e.Gruppe; }
            }
            catch (DateiFehler x) { a.Err.Schreiben($"tar: {e.Pfad}: Funktion open ist gescheitert: {x.Message}\n"); }
        }
        return 0;
    }

    static int Gzip(Aufruf a) => Gzip(a, a.Args.Contains("-d"));

    static int Gzip(Aufruf a, bool entpacken)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "dkvfcl");
        int st = 0;
        foreach (var z in o.Rest)
        {
            var k = Werkzeug.Holen(a, z, out var f);
            if (k is null) { a.Err.Schreiben($"{a.Name}: {z}: {f}\n"); st = 1; continue; }
            try
            {
                if (entpacken)
                {
                    if (!z.EndsWith(".gz")) { a.Err.Schreiben($"gzip: {z}: unknown suffix -- ignored\n"); st = 1; continue; }
                    var roh = Archiv.Entpacken(k.Inhalt);
                    string text = roh is { gz: true } && roh.Value.eintraege.Count == 1 && roh.Value.eintraege[0].Pfad == "\u0000" ? roh.Value.eintraege[0].Inhalt
                        : k.Inhalt.StartsWith(Archiv.Kennung + "gz\n") ? Archiv.Kennung + "tar\n" + k.Inhalt[(Archiv.Kennung.Length + 3)..] : k.Inhalt;
                    var neu = a.M.Fs.DateiSchreiben(a.Pfad(z[..^3]), text, a.Wer, false, a.Sh.Umask);
                    neu.Modus = k.Modus;
                }
                else
                {
                    if (z.EndsWith(".gz")) { a.Err.Schreiben($"gzip: {z} already has .gz suffix -- unchanged\n"); st = 1; continue; }
                    var gepackt = Archiv.Packen(new[] { new Archiv.Eintrag("\u0000", false, k.Inhalt, k.Modus, k.Besitzer, k.Gruppe) }, true);
                    var neu = a.M.Fs.DateiSchreiben(a.Pfad(z + ".gz"), gepackt, a.Wer, false, a.Sh.Umask);
                    neu.Modus = k.Modus;
                }
                if (!o.Hat('k')) a.M.Fs.Entfernen(k, a.Wer);
            }
            catch (DateiFehler e) { a.Err.Schreiben($"{a.Name}: {z}: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static int Zcat(Aufruf a)
    {
        int st = 0;
        foreach (var z in a.Args)
        {
            var k = Werkzeug.Holen(a, z, out var f);
            if (k is null) { a.Err.Schreiben($"gzip: {z}: {f}\n"); st = 1; continue; }
            var roh = Archiv.Entpacken(k.Inhalt);
            if (roh is { } r && r.eintraege.Count == 1 && r.eintraege[0].Pfad == "\u0000") a.Text(r.eintraege[0].Inhalt);
            else { a.Err.Schreiben($"gzip: {z}: not in gzip format\n"); st = 1; }
        }
        return st;
    }

    // ------------------------------------------------------------ Editor

    static int Editor(Aufruf a)
    {
        var datei = a.Args.FirstOrDefault(x => !x.StartsWith('-') && !x.StartsWith('+'));
        if (datei is null) return a.Fehler("Bitte gib eine Datei an, z. B. nano notizen.txt");
        var pfad = a.Pfad(datei);
        string inhalt = "";
        try
        {
            var k = a.M.Fs.Finden(pfad, true, a.Wer);
            if (k is { IstVerzeichnis: true }) return a.Fehler($"„{datei}“ ist ein Verzeichnis");
            if (k is not null)
            {
                if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) return a.Fehler($"Fehler beim Lesen von {datei}: Keine Berechtigung");
                inhalt = k.Inhalt;
            }
        }
        catch (DateiFehler e) { return a.Fehler($"{datei}: {e.Message}"); }
        a.Sh.Wunsch = new Terminalwunsch { Art = Wunsch.Editor, Pfad = pfad, Inhalt = inhalt, Titel = (a.Name is "vi" or "vim" ? "vim (vereinfacht)" : "GNU nano (vereinfacht)") + " – " + datei, Sitzung = a.Sh };
        return 0;
    }
}
