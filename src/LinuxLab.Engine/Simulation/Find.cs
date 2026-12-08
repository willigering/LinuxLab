using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

/// <summary>find mit den gängigen Tests: -name, -iname, -type, -size, -user, -group, -perm, -empty, -newer, -maxdepth, -mindepth, -exec, -delete, -not, -o.</summary>
public static class Find
{
    abstract record Ausdruck;
    sealed record Test(Func<Knoten, string, bool> Pruefen) : Ausdruck;
    sealed record Nicht(Ausdruck A) : Ausdruck;
    sealed record Und(Ausdruck L, Ausdruck R) : Ausdruck;
    sealed record Oder(Ausdruck L, Ausdruck R) : Ausdruck;
    sealed record Aktion(string Art, List<string> Befehl, bool Plus) : Ausdruck;

    public static int Ausfuehren(Aufruf a)
    {
        var args = a.Args.ToList();
        var starts = new List<string>();
        while (args.Count > 0 && !args[0].StartsWith('-') && args[0] is not "!" and not "(") { starts.Add(args[0]); args.RemoveAt(0); }
        if (starts.Count == 0) starts.Add(".");
        int maxTiefe = int.MaxValue, minTiefe = 0;
        // Globale Optionen herausziehen
        for (int i = 0; i < args.Count;)
        {
            if (args[i] == "-maxdepth" && i + 1 < args.Count && int.TryParse(args[i + 1], out var m)) { maxTiefe = m; args.RemoveRange(i, 2); continue; }
            if (args[i] == "-mindepth" && i + 1 < args.Count && int.TryParse(args[i + 1], out var n)) { minTiefe = n; args.RemoveRange(i, 2); continue; }
            i++;
        }
        Ausdruck? ausdruck;
        var aktionen = new List<Aktion>();
        int pos = 0;
        try
        {
            ausdruck = args.Count == 0 ? null : OderLesen(a, args, ref pos, aktionen);
            if (pos < args.Count) throw new FormatException($"Unbekanntes Prädikat „{args[pos]}“");
        }
        catch (FormatException e) { return a.Fehler(e.Message); }
        bool druckenStandard = aktionen.Count == 0;
        int st = 0;
        var plusSammlung = new Dictionary<Aktion, List<string>>();
        var loeschen = new List<(Knoten k, string anzeige)>();
        foreach (var start in starts)
        {
            var k = Werkzeug.Holen(a, start, out var f);
            if (k is null) { a.Err.Schreiben($"find: ‘{start}’: {f}\n"); st = 1; continue; }
            void Gehen(Knoten n, string anzeige, int tiefe)
            {
                if (tiefe >= minTiefe)
                {
                    bool treffer = ausdruck is null || Auswerten(ausdruck, n, anzeige, a, plusSammlung, loeschen, ref st);
                    if (treffer && druckenStandard) a.Zeile(anzeige);
                }
                if (!n.IstVerzeichnis || tiefe >= maxTiefe || n.IstLink) return;
                if (!Dateisystem.Darf(n, a.Wer, Zugriff.Lesen) || !Dateisystem.Darf(n, a.Wer, Zugriff.Ausfuehren))
                {
                    a.Err.Schreiben($"find: ‘{anzeige}’: Keine Berechtigung\n"); st = 1; return;
                }
                foreach (var c in n.Kinder.Values.ToList())
                    Gehen(c, (anzeige == "/" ? "" : anzeige.TrimEnd('/')) + "/" + c.Name, tiefe + 1);
            }
            Gehen(k, start, 0);
        }
        foreach (var (akt, liste) in plusSammlung)
        {
            var befehl = new List<string>();
            foreach (var t in akt.Befehl) { if (t == "{}") befehl.AddRange(liste); else befehl.Add(t); }
            if (befehl.Count > 0 && a.Sh.Starten(befehl, a.Aus, a.Err, "", false) != 0) st = 1;
        }
        foreach (var (k, anzeige) in Enumerable.Reverse(loeschen))
        {
            try
            {
                if (k.IstVerzeichnis && k.Kinder.Count > 0) throw DateiFehler.NichtLeer();
                a.M.Fs.Entfernen(k, a.Wer);
            }
            catch (DateiFehler e) { a.Err.Schreiben($"find: „{anzeige}“ kann nicht gelöscht werden: {e.Message}\n"); st = 1; }
        }
        return st;
    }

    static bool Auswerten(Ausdruck e, Knoten k, string anzeige, Aufruf a, Dictionary<Aktion, List<string>> plus, List<(Knoten, string)> loeschen, ref int st)
    {
        switch (e)
        {
            case Test t: return t.Pruefen(k, anzeige);
            case Nicht n: return !Auswerten(n.A, k, anzeige, a, plus, loeschen, ref st);
            case Und u: return Auswerten(u.L, k, anzeige, a, plus, loeschen, ref st) && Auswerten(u.R, k, anzeige, a, plus, loeschen, ref st);
            case Oder o: return Auswerten(o.L, k, anzeige, a, plus, loeschen, ref st) || Auswerten(o.R, k, anzeige, a, plus, loeschen, ref st);
            case Aktion akt:
                switch (akt.Art)
                {
                    case "print": a.Zeile(anzeige); return true;
                    case "printf": a.Text(Printf(akt.Befehl[0], k, anzeige, a)); return true;
                    case "ls": a.Zeile($"{k.RechteText()} {k.Besitzer} {k.Gruppe} {k.Groesse} {anzeige}"); return true;
                    case "delete": loeschen.Add((k, anzeige)); return true;
                    case "exec":
                        if (akt.Plus) { if (!plus.TryGetValue(akt, out var l)) plus[akt] = l = new(); l.Add(anzeige); return true; }
                        var befehl = akt.Befehl.Select(x => x.Replace("{}", anzeige)).ToList();
                        if (befehl.Count == 0) return false;
                        int r = a.Sh.Starten(befehl, a.Aus, a.Err, "", false);
                        if (r != 0) st = 1;
                        return r == 0;
                }
                return true;
        }
        return false;
    }

    static Ausdruck OderLesen(Aufruf a, List<string> args, ref int pos, List<Aktion> aktionen)
    {
        var l = UndLesen(a, args, ref pos, aktionen);
        while (pos < args.Count && args[pos] is "-o" or "-or") { pos++; l = new Oder(l, UndLesen(a, args, ref pos, aktionen)); }
        return l;
    }

    static Ausdruck UndLesen(Aufruf a, List<string> args, ref int pos, List<Aktion> aktionen)
    {
        var l = EinzelLesen(a, args, ref pos, aktionen);
        while (pos < args.Count && args[pos] is not "-o" and not "-or" and not ")")
        {
            if (args[pos] is "-a" or "-and") pos++;
            l = new Und(l, EinzelLesen(a, args, ref pos, aktionen));
        }
        return l;
    }

    static string W(List<string> args, ref int pos, string t) => pos < args.Count ? args[pos++] : throw new FormatException($"Fehlendes Argument für „{t}“");

    static Ausdruck EinzelLesen(Aufruf a, List<string> args, ref int pos, List<Aktion> aktionen)
    {
        if (pos >= args.Count) throw new FormatException("Ausdruck unvollständig");
        var t = args[pos++];
        switch (t)
        {
            case "!": case "-not": return new Nicht(EinzelLesen(a, args, ref pos, aktionen));
            case "(":
                var inner = OderLesen(a, args, ref pos, aktionen);
                if (pos >= args.Count || args[pos] != ")") throw new FormatException("Fehlende „)“");
                pos++; return inner;
            case "-name": { var m = Glob.AlsRegex(W(args, ref pos, t)); return new Test((k, _) => m.IsMatch(Werkzeug.Name(k))); }
            case "-iname": { var w = W(args, ref pos, t); var m = new Regex(Glob.AlsRegex(w).ToString(), RegexOptions.IgnoreCase); return new Test((k, _) => m.IsMatch(Werkzeug.Name(k))); }
            case "-path": case "-wholename": { var m = Glob.AlsRegex(W(args, ref pos, t)); return new Test((_, an) => m.IsMatch(an)); }
            case "-type":
                {
                    var w = W(args, ref pos, t);
                    return new Test((k, _) => w switch { "f" => k.IstDatei, "d" => k.IstVerzeichnis, "l" => k.IstLink, _ => false });
                }
            case "-user": { var w = W(args, ref pos, t); return new Test((k, _) => k.Besitzer == w); }
            case "-group": { var w = W(args, ref pos, t); return new Test((k, _) => k.Gruppe == w); }
            case "-empty": return new Test((k, _) => k.IstVerzeichnis ? k.Kinder.Count == 0 : k.Groesse == 0);
            case "-executable": return new Test((k, _) => Dateisystem.Darf(k, a.Wer, Zugriff.Ausfuehren) && !k.IstVerzeichnis);
            case "-readable": return new Test((k, _) => Dateisystem.Darf(k, a.Wer, Zugriff.Lesen));
            case "-writable": return new Test((k, _) => Dateisystem.Darf(k, a.Wer, Zugriff.Schreiben));
            case "-mtime": case "-mmin":
                {
                    var w = W(args, ref pos, t);
                    var m = Regex.Match(w, @"^([+-]?)(\d+)$");
                    if (!m.Success) throw new FormatException($"Ungültiges Argument „{w}“ für „{t}“");
                    long n = long.Parse(m.Groups[2].Value); string vz = m.Groups[1].Value; bool tage = t == "-mtime";
                    return new Test((k, _) =>
                    {
                        var alter = Uhr.Jetzt - k.Geaendert;
                        long g = tage ? (long)Math.Floor(alter.TotalDays) : (long)Math.Ceiling(alter.TotalMinutes);
                        return vz == "+" ? g > n : vz == "-" ? g < n : g == n;
                    });
                }
            case "-newer":
                {
                    var w = W(args, ref pos, t);
                    var r = a.M.Fs.Finden(a.Pfad(w), true, a.Wer) ?? throw new FormatException($"„{w}“: Datei oder Verzeichnis nicht gefunden");
                    var grenze = r.Geaendert;
                    return new Test((k, _) => k.Geaendert > grenze);
                }
            case "-size":
                {
                    var w = W(args, ref pos, t);
                    var m = Regex.Match(w, @"^([+-]?)(\d+)([ckMG]?)$");
                    if (!m.Success) throw new FormatException($"Ungültiges Argument „{w}“ für „-size“");
                    long n = long.Parse(m.Groups[2].Value);
                    long einheit = m.Groups[3].Value switch { "c" => 1, "k" => 1024, "M" => 1024 * 1024, "G" => 1024L * 1024 * 1024, _ => 512 };
                    string vz = m.Groups[1].Value;
                    return new Test((k, _) =>
                    {
                        if (k.IstVerzeichnis) return false;
                        long g = (long)Math.Ceiling(k.Groesse / (double)einheit);
                        return vz == "+" ? g > n : vz == "-" ? g < n : g == n;
                    });
                }
            case "-perm":
                {
                    var w = W(args, ref pos, t);
                    char art = w[0] is '-' or '/' ? w[0] : '=';
                    var zahl = art == '=' ? w : w[1..];
                    int maske;
                    try { maske = Convert.ToInt32(zahl, 8); } catch (FormatException) { throw new FormatException($"Ungültiger Modus „{w}“"); }
                    return new Test((k, _) =>
                    {
                        int m = k.Modus & 0b111_111_111_111;
                        return art switch { '-' => (m & maske) == maske, '/' => (m & maske) != 0 || maske == 0, _ => m == maske };
                    });
                }
            case "-printf": { var fmt = W(args, ref pos, t); var ak = new Aktion("printf", new() { fmt }, false); aktionen.Add(ak); return ak; }
            case "-print": { var ak = new Aktion("print", new(), false); aktionen.Add(ak); return ak; }
            case "-ls": { var ak = new Aktion("ls", new(), false); aktionen.Add(ak); return ak; }
            case "-delete": { var ak = new Aktion("delete", new(), false); aktionen.Add(ak); return ak; }
            case "-exec": case "-ok":
                {
                    var befehl = new List<string>();
                    bool plus = false;
                    while (true)
                    {
                        if (pos >= args.Count) throw new FormatException("Fehlendes Argument für „-exec“");
                        var x = args[pos++];
                        if (x == ";") break;
                        if (x == "+" && befehl.Count > 0 && befehl[^1] == "{}") { plus = true; break; }
                        befehl.Add(x);
                    }
                    var ak = new Aktion("exec", befehl, plus); aktionen.Add(ak); return ak;
                }
            default: throw new FormatException($"Unbekanntes Prädikat „{t}“");
        }
    }

    static string Printf(string fmt, Knoten k, string anzeige, Aufruf a)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < fmt.Length; i++)
        {
            char c = fmt[i];
            if (c == '\\' && i + 1 < fmt.Length) { i++; sb.Append(fmt[i] switch { 'n' => '\n', 't' => '\t', '\\' => '\\', _ => fmt[i] }); continue; }
            if (c != '%' || i + 1 >= fmt.Length) { sb.Append(c); continue; }
            i++;
            sb.Append(fmt[i] switch
            {
                's' => k.Groesse.ToString(), 'p' => anzeige, 'f' => Werkzeug.Name(k), 'u' => k.Besitzer, 'g' => k.Gruppe,
                'm' => Rechte.Oktal(k.Modus), 'M' => k.RechteText(), 'y' => k.IstVerzeichnis ? "d" : k.IstLink ? "l" : "f",
                'h' => anzeige.Contains('/') ? anzeige[..anzeige.LastIndexOf('/')] : ".", '%' => "%", _ => "%" + fmt[i]
            });
        }
        return sb.ToString();
    }
}
