using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public static class BefehleText
{
    public static void Registrieren(Dictionary<string, Func<Aufruf, int>> d)
    {
        d["grep"] = Grep; d["egrep"] = a => Grep(a, true); d["fgrep"] = Grep; d["sort"] = Sort; d["uniq"] = Uniq; d["cut"] = Cut;
        d["tr"] = Tr; d["sed"] = Sed; d["awk"] = Awk.Ausfuehren; d["tee"] = Tee; d["xargs"] = Xargs; d["seq"] = Seq;
        d["diff"] = Diff; d["md5sum"] = a => Hash(a, MD5.HashData); d["sha256sum"] = a => Hash(a, SHA256.HashData);
        d["rev"] = Rev; d["nl"] = Nl; d["tac"] = Tac;
    }

    /// <summary>POSIX-Grundregex (BRE) oder erweiterte (ERE) in .NET-Regex übersetzen.</summary>
    public static string RegexUebersetzen(string muster, bool erweitert)
    {
        muster = muster.Replace("[:digit:]", "0-9").Replace("[:alpha:]", "a-zA-ZäöüÄÖÜß").Replace("[:alnum:]", "a-zA-Z0-9äöüÄÖÜß")
            .Replace("[:upper:]", "A-ZÄÖÜ").Replace("[:lower:]", "a-zäöüß").Replace("[:space:]", "\\s").Replace("[:punct:]", "!-/:-@\\[-`{-~");
        if (erweitert) return muster.Replace("\\<", "\\b").Replace("\\>", "\\b");
        var sb = new StringBuilder();
        for (int i = 0; i < muster.Length; i++)
        {
            char c = muster[i];
            if (c == '\\' && i + 1 < muster.Length)
            {
                char n = muster[++i];
                if (n is '(' or ')' or '|' or '+' or '?' or '{' or '}') sb.Append(n);
                else if (n is '<' or '>') sb.Append("\\b");
                else sb.Append('\\').Append(n);
                continue;
            }
            if (c is '(' or ')' or '|' or '+' or '?' or '{' or '}') { sb.Append('\\').Append(c); continue; }
            if (c == '[') { int e = muster.IndexOf(']', i + 2); if (e > 0) { sb.Append(muster, i, e - i + 1); i = e; continue; } }
            sb.Append(c);
        }
        return sb.ToString();
    }

    static int Grep(Aufruf a) => Grep(a, false);

    static int Grep(Aufruf a, bool egrep)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "eABCm", erlaubt: "ivcnlLrRwxoEFhHqsZ", langMitWert: new[] { "include", "exclude" });
        var muster = new List<string>();
        muster.AddRange(o.Werteliste('e'));
        var rest = o.Rest.ToList();
        if (muster.Count == 0)
        {
            if (rest.Count == 0) return a.Fehler("Aufruf: grep [OPTION]… MUSTER [DATEI]…\n„grep --help“ gibt Ihnen mehr Informationen.", 2);
            muster.Add(rest[0]); rest.RemoveAt(0);
        }
        bool erweitert = egrep || o.Hat('E') || a.Name == "egrep";
        var teile = muster.SelectMany(m => m.Split('\n')).Select(m => o.Hat('F') || a.Name == "fgrep" ? Regex.Escape(m) : RegexUebersetzen(m, erweitert)).ToList();
        string re = string.Join("|", teile.Select(t => "(?:" + t + ")"));
        if (o.Hat('w')) re = @"(?<![\wäöüÄÖÜß])(?:" + re + @")(?![\wäöüÄÖÜß])";
        if (o.Hat('x')) re = "^(?:" + re + ")$";
        Regex regex;
        try { regex = new Regex(re, o.Hat('i') ? RegexOptions.IgnoreCase : RegexOptions.None); }
        catch (ArgumentException) { return a.Fehler("Ungültiger regulärer Ausdruck", 2); }
        bool rek = o.Hat('r') || o.Hat('R');
        int danach = int.TryParse(o.Wert('A') ?? o.Wert('C'), out var aa) ? aa : 0;
        int davor = int.TryParse(o.Wert('B') ?? o.Wert('C'), out var bb) ? bb : 0;
        int max = int.TryParse(o.Wert('m'), out var mm) ? mm : int.MaxValue;
        var quellen = new List<(string name, string inhalt)>();
        int st = 1; bool fehler = false;
        if (rest.Count == 0 && rek) rest.Add(".");
        if (rest.Count == 0) quellen.Add(("(Standardeingabe)", a.Stdin));
        foreach (var d in rest)
        {
            if (d == "-") { quellen.Add(("(Standardeingabe)", a.Stdin)); continue; }
            var k = Werkzeug.Holen(a, d, out var f);
            if (k is null) { if (!o.Hat('s')) a.Err.Schreiben($"grep: {d}: {f}\n"); fehler = true; continue; }
            if (k.IstVerzeichnis)
            {
                if (!rek) { if (!o.Hat('s')) a.Err.Schreiben($"grep: {d}: Ist ein Verzeichnis\n"); continue; }
                void Sammeln(Knoten n, string pfad)
                {
                    if (n.IstVerzeichnis)
                    {
                        if (!Dateisystem.Darf(n, a.Wer, Zugriff.Lesen) || !Dateisystem.Darf(n, a.Wer, Zugriff.Ausfuehren)) { a.Err.Schreiben($"grep: {pfad}: Keine Berechtigung\n"); fehler = true; return; }
                        foreach (var c in n.Kinder.Values) if (!c.IstLink) Sammeln(c, pfad.TrimEnd('/') + "/" + c.Name);
                        return;
                    }
                    if (o.Lang.TryGetValue("include", out var inc) && !Glob.Passt(inc, n.Name)) return;
                    if (!Dateisystem.Darf(n, a.Wer, Zugriff.Lesen)) { a.Err.Schreiben($"grep: {pfad}: Keine Berechtigung\n"); fehler = true; return; }
                    if (n.Inhalt.StartsWith(Shell.ProgrammKennung, StringComparison.Ordinal)) return;
                    quellen.Add((pfad, n.Inhalt));
                }
                Sammeln(k, d);
                continue;
            }
            if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) { if (!o.Hat('s')) a.Err.Schreiben($"grep: {d}: Keine Berechtigung\n"); fehler = true; continue; }
            quellen.Add((d, k.Inhalt));
        }
        bool namen = (quellen.Count > 1 || rek) && !o.Hat('h') || o.Hat('H');
        foreach (var (name, inhalt) in quellen)
        {
            var zeilen = Werkzeug.Zeilen(Werkzeug.Lesbar(inhalt));
            int treffer = 0;
            var ausgegeben = new HashSet<int>();
            int letzte = -2;
            for (int i = 0; i < zeilen.Count && treffer < max; i++)
            {
                bool passt = regex.IsMatch(zeilen[i]) != o.Hat('v');
                if (!passt) continue;
                treffer++;
                if (o.Hat('q') || o.Hat('l') || o.Hat('L') || o.Hat('c')) continue;
                if ((davor > 0 || danach > 0) && letzte >= 0 && i - davor > letzte + 1) a.Zeile("--");
                for (int j = Math.Max(0, i - davor); j < i; j++)
                    if (ausgegeben.Add(j)) a.Zeile((namen ? name + "-" : "") + (o.Hat('n') ? (j + 1) + "-" : "") + zeilen[j]);
                ausgegeben.Add(i);
                string pref = (namen ? name + ":" : "") + (o.Hat('n') ? (i + 1) + ":" : "");
                if (o.Hat('o') && !o.Hat('v')) foreach (Match m in regex.Matches(zeilen[i])) { if (m.Length > 0) a.Zeile(pref + m.Value); }
                else a.Zeile(pref + zeilen[i]);
                for (int j = i + 1; j <= Math.Min(zeilen.Count - 1, i + danach); j++)
                    if (ausgegeben.Add(j) && !(regex.IsMatch(zeilen[j]) != o.Hat('v'))) a.Zeile((namen ? name + "-" : "") + (o.Hat('n') ? (j + 1) + "-" : "") + zeilen[j]);
                letzte = Math.Min(zeilen.Count - 1, i + danach);
            }
            if (treffer > 0) st = st == 2 ? 2 : 0;
            if (o.Hat('q')) continue;
            if (o.Hat('c')) a.Zeile((namen ? name + ":" : "") + treffer);
            if (o.Hat('l') && treffer > 0) a.Zeile(name);
            if (o.Hat('L') && treffer == 0) a.Zeile(name);
        }
        if (o.Hat('q') && st == 0) return 0;
        return fehler && st != 0 ? 2 : st;
    }

    static int Sort(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "kto", erlaubt: "nrufkthbMVo");
        int st = 0;
        var zeilen = new List<string>();
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, o.Rest, (d, f) => { a.Err.Schreiben($"sort: {d} kann nicht gelesen werden: {f}\n"); st = 2; }))
            zeilen.AddRange(Werkzeug.Zeilen(inhalt));
        if (st != 0) return st;
        char? trenner = o.Wert('t') is { Length: > 0 } t ? t[0] : null;
        int feld = 0, feldEnde = 0; bool feldNum = false;
        if (o.Wert('k') is { } k)
        {
            var m = Regex.Match(k, @"^(\d+)(?:\.\d+)?([nr]*)(?:,(\d+)(?:\.\d+)?[nr]*)?$");
            if (!m.Success) return a.Fehler($"Ungültige Feldangabe „{k}“", 2);
            feld = int.Parse(m.Groups[1].Value);
            feldEnde = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            feldNum = Regex.Replace(k, @"[\d.,]", "").Contains('n');
        }
        bool numerisch = o.Hat('n') || feldNum, mensch = o.Hat('h');
        string Schluessel(string z)
        {
            if (feld == 0) return z;
            var teile = trenner is null ? Regex.Split(z.Trim(), @"\s+") : z.Split(trenner.Value);
            if (feld > teile.Length) return "";
            int ende = feldEnde == 0 ? teile.Length : Math.Min(feldEnde, teile.Length);
            return string.Join(trenner?.ToString() ?? " ", teile.Skip(feld - 1).Take(ende - feld + 1));
        }
        double Zahl(string s)
        {
            var m = Regex.Match(s.Trim(), @"^-?\d+([.,]\d+)?([KMGT]?)");
            if (!m.Success) return 0;
            double w = double.Parse(m.Value.TrimEnd('K', 'M', 'G', 'T').Replace(',', '.'), CultureInfo.InvariantCulture);
            if (mensch) w *= m.Groups[2].Value switch { "K" => 1e3, "M" => 1e6, "G" => 1e9, "T" => 1e12, _ => 1 };
            return w;
        }
        Comparison<string> vergleich = (x, y) =>
        {
            string kx = Schluessel(x), ky = Schluessel(y);
            int c = numerisch || mensch ? Zahl(kx).CompareTo(Zahl(ky)) : Sortierung.Vergleich(kx, ky);
            if (c == 0 && feld > 0) c = Sortierung.Vergleich(x, y);
            if (c == 0 && (numerisch || mensch)) c = Sortierung.Vergleich(x, y);
            return c;
        };
        var sortiert = zeilen.OrderBy(z => z, Comparer<string>.Create(vergleich)).ToList();
        if (o.Hat('r')) sortiert.Reverse();
        if (o.Hat('u'))
        {
            var eindeutig = new List<string>();
            foreach (var z in sortiert) if (eindeutig.Count == 0 || vergleich(eindeutig[^1], z) != 0 || (feld == 0 && !numerisch && eindeutig[^1] != z && !o.Hat('f'))) eindeutig.Add(z);
            sortiert = eindeutig;
        }
        var ausgabe = string.Concat(sortiert.Select(z => z + "\n"));
        if (o.Wert('o') is { } ziel)
        {
            try { a.M.Fs.DateiSchreiben(a.Pfad(ziel), ausgabe, a.Wer, false, a.Sh.Umask); }
            catch (DateiFehler e) { return a.Fehler($"{ziel}: {e.Message}", 2); }
        }
        else a.Text(ausgabe);
        return 0;
    }

    static int Uniq(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "cdui");
        int st = 0;
        var zeilen = new List<string>();
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, o.Rest.Take(1).ToList(), (d, f) => { a.Err.Schreiben($"uniq: {d}: {f}\n"); st = 1; }))
            zeilen.AddRange(Werkzeug.Zeilen(inhalt));
        var gruppen = new List<(string z, int n)>();
        foreach (var z in zeilen)
        {
            if (gruppen.Count > 0 && string.Equals(gruppen[^1].z, z, o.Hat('i') ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) gruppen[^1] = (gruppen[^1].z, gruppen[^1].n + 1);
            else gruppen.Add((z, 1));
        }
        foreach (var (z, n) in gruppen)
        {
            if (o.Hat('d') && n < 2) continue;
            if (o.Hat('u') && n > 1) continue;
            a.Zeile(o.Hat('c') ? $"{n,7} {z}" : z);
        }
        return st;
    }

    static List<(int von, int bis)> Bereiche(string liste)
    {
        var l = new List<(int, int)>();
        foreach (var t in liste.Split(','))
        {
            var m = Regex.Match(t, @"^(\d*)-(\d*)$");
            if (m.Success) l.Add((m.Groups[1].Value == "" ? 1 : int.Parse(m.Groups[1].Value), m.Groups[2].Value == "" ? int.MaxValue : int.Parse(m.Groups[2].Value)));
            else if (int.TryParse(t, out var n) && n > 0) l.Add((n, n));
            else throw new FormatException(t);
        }
        return l;
    }

    static int Cut(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "dfcb", erlaubt: "dfcbs", langMitWert: new[] { "output-delimiter" });
        string trenner = o.Wert('d') ?? "\t";
        if (trenner.Length != 1) return a.Fehler("Das Trennzeichen muss ein einzelnes Zeichen sein");
        string? liste = o.Wert('f') ?? o.Wert('c') ?? o.Wert('b');
        if (liste is null) return a.Fehler("Sie müssen eine Liste von Bytes, Zeichen oder Feldern angeben\n„cut --help“ liefert weitere Informationen.");
        List<(int von, int bis)> b;
        try { b = Bereiche(liste); } catch (FormatException) { return a.Fehler($"Ungültiger Feldwert „{liste}“"); }
        bool InListe(int n) => b.Any(x => n >= x.von && n <= x.bis);
        string aus = o.Lang.GetValueOrDefault("output-delimiter") ?? trenner;
        int st = 0;
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, o.Rest, (d, f) => { a.Err.Schreiben($"cut: {d}: {f}\n"); st = 1; }))
            foreach (var z in Werkzeug.Zeilen(inhalt))
            {
                if (o.Wert('f') is not null)
                {
                    if (!z.Contains(trenner[0])) { if (!o.Hat('s')) a.Zeile(z); continue; }
                    var teile = z.Split(trenner[0]);
                    a.Zeile(string.Join(aus, teile.Where((_, i) => InListe(i + 1))));
                }
                else a.Zeile(new string(z.Where((_, i) => InListe(i + 1)).ToArray()));
            }
        return st;
    }

    static string Menge(string s)
    {
        s = s.Replace("[:upper:]", "A-Z").Replace("[:lower:]", "a-z").Replace("[:digit:]", "0-9").Replace("[:space:]", " \t\n").Replace("[:alpha:]", "a-zA-Z").Replace("[:punct:]", "!-/:-@[-`{-~");
        s = Shell.Escapes(s);
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i + 2 < s.Length && s[i + 1] == '-' && s[i] <= s[i + 2]) { for (char c = s[i]; c <= s[i + 2]; c++) sb.Append(c); i += 2; }
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }

    static int Tr(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "dsc");
        if (o.Rest.Count == 0) return a.Fehler("Fehlender Operand");
        var m1 = Menge(o.Rest[0]);
        var sb = new StringBuilder();
        if (o.Hat('d'))
        {
            foreach (var c in a.Stdin) if (m1.Contains(c) == o.Hat('c')) sb.Append(c);
        }
        else if (o.Rest.Count >= 2)
        {
            var m2 = Menge(o.Rest[1]);
            if (m2.Length == 0) return a.Fehler("Wenn nicht übersetzt wird, darf die zweite Zeichenkette nicht leer sein");
            foreach (var c in a.Stdin)
            {
                int i = m1.LastIndexOf(c);
                sb.Append(i < 0 ? c : m2[Math.Min(i, m2.Length - 1)]);
            }
        }
        else if (o.Hat('s')) sb.Append(a.Stdin);
        else return a.Fehler($"Fehlender Operand nach „{o.Rest[0]}“");
        var text = sb.ToString();
        if (o.Hat('s'))
        {
            var menge = o.Rest.Count >= 2 && !o.Hat('d') ? Menge(o.Rest[1]) : m1;
            var r = new StringBuilder();
            foreach (var c in text) { if (r.Length > 0 && r[^1] == c && menge.Contains(c)) continue; r.Append(c); }
            text = r.ToString();
        }
        a.Text(text);
        return 0;
    }

    // ------------------------------------------------------------ sed

    sealed record SedBefehl(string? Von, string? Bis, char Art, Regex? Such, string Ersatz, bool Global, bool Drucken, string Text, bool Negiert);

    static int Sed(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "e", erlaubt: "niErse");
        var skripte = new List<string>();
        var rest = o.Rest.ToList();
        foreach (var x in a.Args.Select((v, i) => (v, i)).Where(t => t.v == "-e" && t.i + 1 < a.Args.Count)) skripte.Add(a.Args[x.i + 1]);
        if (skripte.Count == 0)
        {
            if (rest.Count == 0) return a.Fehler("Aufruf: sed [OPTION]… {Skript} [Eingabedatei]…", 1);
            skripte.Add(rest[0]); rest.RemoveAt(0);
        }
        bool erw = o.Hat('E') || o.Hat('r');
        List<SedBefehl> befehle;
        try { befehle = skripte.SelectMany(s => SedParsen(s, erw)).ToList(); }
        catch (FormatException e) { return a.Fehler("-e Ausdruck #1, Zeichen 1: " + e.Message); }
        int st = 0;
        if (o.Hat('i'))
        {
            foreach (var d in rest)
            {
                var k = Werkzeug.Holen(a, d, out var f);
                if (k is null) { a.Err.Schreiben($"sed: {d} kann nicht gelesen werden: {f}\n"); st = 2; continue; }
                if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen) || !Dateisystem.Darf(k.Eltern!, a.Wer, Zugriff.Schreiben))
                { a.Err.Schreiben($"sed: {d}: Keine Berechtigung\n"); st = 4; continue; }
                k.Inhalt = SedLauf(Werkzeug.Zeilen(k.Inhalt), befehle, o.Hat('n'));
                k.Geaendert = Uhr.Jetzt;
            }
            return st;
        }
        var zeilen = new List<string>();
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, rest, (d, f) => { a.Err.Schreiben($"sed: {d} kann nicht gelesen werden: {f}\n"); st = 2; }))
            zeilen.AddRange(Werkzeug.Zeilen(inhalt));
        a.Text(SedLauf(zeilen, befehle, o.Hat('n')));
        return st;
    }

    static List<SedBefehl> SedParsen(string s, bool erw)
    {
        var l = new List<SedBefehl>();
        int i = 0;
        string Adresse()
        {
            if (i >= s.Length) return "";
            if (s[i] == '/') { int e = s.IndexOf('/', i + 1); while (e > 0 && s[e - 1] == '\\') e = s.IndexOf('/', e + 1); if (e < 0) throw new FormatException("Nicht beendeter Ausdruck"); var r = s[i..(e + 1)]; i = e + 1; return r; }
            if (s[i] == '$') { i++; return "$"; }
            int st = i; while (i < s.Length && char.IsDigit(s[i])) i++;
            return s[st..i];
        }
        while (i < s.Length)
        {
            while (i < s.Length && (s[i] is ';' or ' ' or '\n')) i++;
            if (i >= s.Length) break;
            var von = Adresse(); string? bis = null;
            if (i < s.Length && s[i] == ',') { i++; bis = Adresse(); }
            bool neg = false;
            while (i < s.Length && s[i] == ' ') i++;
            if (i < s.Length && s[i] == '!') { neg = true; i++; }
            if (i >= s.Length) throw new FormatException("Fehlender Befehl");
            char art = s[i++];
            switch (art)
            {
                case 's':
                    {
                        char tr = s[i++];
                        string Teil() { var sb = new StringBuilder(); while (i < s.Length && s[i] != tr) { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == tr) { sb.Append(tr); i += 2; continue; } sb.Append(s[i++]); } if (i >= s.Length) throw new FormatException("Nicht beendeter „s“-Befehl"); i++; return sb.ToString(); }
                        var such = Teil(); var ersatz = Teil();
                        bool g = false, p = false, ic = false;
                        while (i < s.Length && s[i] is 'g' or 'p' or 'i' or 'I') { if (s[i] == 'g') g = true; else if (s[i] == 'p') p = true; else ic = true; i++; }
                        l.Add(new SedBefehl(von == "" ? null : von, bis, 's', new Regex(RegexUebersetzen(such, erw), ic ? RegexOptions.IgnoreCase : RegexOptions.None), ersatz, g, p, "", neg));
                        break;
                    }
                case 'd': case 'p': case 'q': case '=':
                    l.Add(new SedBefehl(von == "" ? null : von, bis, art, null, "", false, false, "", neg)); break;
                case 'a': case 'i': case 'c':
                    {
                        while (i < s.Length && (s[i] == ' ' || s[i] == '\\')) i++;
                        int e = s.IndexOf(';', i); if (e < 0) e = s.Length;
                        l.Add(new SedBefehl(von == "" ? null : von, bis, art, null, "", false, false, s[i..e], neg)); i = e; break;
                    }
                default: throw new FormatException($"Unbekannter Befehl: „{art}“");
            }
        }
        return l;
    }

    static string SedLauf(List<string> zeilen, List<SedBefehl> befehle, bool still)
    {
        var sb = new StringBuilder();
        var bereichAktiv = new Dictionary<SedBefehl, bool>();
        bool Passt(string adr, string zeile, int nr) =>
            adr == "$" ? nr == zeilen.Count : adr.StartsWith('/') ? new Regex(RegexUebersetzen(adr[1..^1], false)).IsMatch(zeile) : int.TryParse(adr, out var n) && n == nr;
        for (int i = 0; i < zeilen.Count; i++)
        {
            string z = zeilen[i]; int nr = i + 1;
            bool geloescht = false; bool ende = false;
            var nachher = new List<string>();
            foreach (var b in befehle)
            {
                bool trifft;
                if (b.Von is null) trifft = true;
                else if (b.Bis is null) trifft = Passt(b.Von, z, nr);
                else
                {
                    bereichAktiv.TryGetValue(b, out var aktiv);
                    if (!aktiv && Passt(b.Von, z, nr)) { aktiv = true; trifft = true; if (b.Bis != "" && !b.Bis.StartsWith('/') && int.TryParse(b.Bis, out var bn) && bn <= nr) aktiv = false; }
                    else if (aktiv) { trifft = true; if (Passt(b.Bis, z, nr)) aktiv = false; }
                    else trifft = false;
                    bereichAktiv[b] = aktiv;
                }
                if (b.Negiert) trifft = !trifft;
                if (!trifft) continue;
                switch (b.Art)
                {
                    case 's':
                        var ersatz = Regex.Replace(b.Ersatz.Replace("$", "$$"), @"\\(\d)|&", m => m.Value == "&" ? "$0" : "$" + m.Groups[1].Value).Replace("\\n", "\n").Replace("\\t", "\t");
                        var neu = b.Global ? b.Such!.Replace(z, ersatz) : b.Such!.Replace(z, ersatz, 1);
                        if (neu != z || b.Such.IsMatch(z)) { z = neu; if (b.Drucken) sb.Append(z).Append('\n'); }
                        break;
                    case 'd': geloescht = true; break;
                    case 'p': sb.Append(z).Append('\n'); break;
                    case '=': sb.Append(nr).Append('\n'); break;
                    case 'q': ende = true; break;
                    case 'a': nachher.Add(b.Text); break;
                    case 'i': sb.Append(b.Text).Append('\n'); break;
                    case 'c': z = b.Text; break;
                }
                if (geloescht || ende) break;
            }
            if (!geloescht && !still) sb.Append(z).Append('\n');
            foreach (var n in nachher) sb.Append(n).Append('\n');
            if (ende) break;
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------ Kleinere Werkzeuge

    static int Tee(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "ai");
        int st = 0;
        foreach (var d in o.Rest)
        {
            try { a.M.Fs.DateiSchreiben(a.Pfad(d), a.Stdin, a.Wer, o.Hat('a'), a.Sh.Umask); }
            catch (DateiFehler e) { a.Err.Schreiben($"tee: {d}: {e.Message}\n"); st = 1; }
        }
        a.Text(a.Stdin);
        return st;
    }

    static int Xargs(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args.TakeWhile(x => x.StartsWith('-')), mitWert: "nI", erlaubt: "nItr0");
        var befehl = a.Args.SkipWhile(x => x.StartsWith('-')).ToList();
        if (o.Wert('I') is not null || o.Wert('n') is not null)
        {
            // Werte der Optionen stehen evtl. hinter der Option
            int skip = 0;
            for (int i = 0; i < a.Args.Count; i++) { if (a.Args[i] is "-I" or "-n") { skip = i + 2; } else if (a.Args[i].StartsWith('-') && skip <= i) skip = i + 1; else if (skip <= i) break; }
            befehl = a.Args.Skip(skip).ToList();
        }
        if (befehl.Count == 0) befehl.Add("echo");
        var werte = o.Wert('I') is not null ? Werkzeug.Zeilen(a.Stdin) : a.Stdin.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        int st = 0;
        if (o.Wert('I') is { } platz)
        {
            foreach (var w in werte) if (a.Sh.Starten(befehl.Select(x => x.Replace(platz, w)).ToList(), a.Aus, a.Err, "", false) != 0) st = 123;
            return st;
        }
        int n = int.TryParse(o.Wert('n'), out var nn) ? nn : int.MaxValue;
        for (int i = 0; i < werte.Count || i == 0; i += n)
        {
            var teil = werte.Skip(i).Take(n).ToList();
            if (o.Hat('r') && teil.Count == 0) break;
            if (a.Sh.Starten(befehl.Concat(teil).ToList(), a.Aus, a.Err, "", false) != 0) st = 123;
            if (werte.Count == 0) break;
        }
        return st;
    }

    static int Seq(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args.Select(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^-\d+$") ? "\u0002" + x : x).ToList(), mitWert: "s", erlaubt: "ws");
        for (int i = 0; i < o.Rest.Count; i++) o.Rest[i] = o.Rest[i].TrimStart('\u0002');
        var z = o.Rest.Select(x => long.TryParse(x, out var v) ? (long?)v : null).ToList();
        if (z.Count == 0 || z.Any(x => x is null)) return a.Fehler("Ungültiges Argument");
        long von = 1, schritt = 1, bis;
        if (z.Count == 1) bis = z[0]!.Value;
        else if (z.Count == 2) { von = z[0]!.Value; bis = z[1]!.Value; }
        else { von = z[0]!.Value; schritt = z[1]!.Value; bis = z[2]!.Value; }
        if (schritt == 0) return a.Fehler("Ungültiges Null-Inkrement");
        var werte = new List<string>();
        for (long x = von; schritt > 0 ? x <= bis : x >= bis; x += schritt) { werte.Add(x.ToString()); if (werte.Count > 100000) break; }
        int breite = o.Hat('w') ? werte.Max(w => w.Length) : 0;
        a.Text(string.Join(o.Wert('s') ?? "\n", werte.Select(w => w.PadLeft(breite, '0'))) + (werte.Count > 0 ? "\n" : ""));
        return 0;
    }

    static int Diff(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "uqiwyB");
        if (o.Rest.Count != 2) return a.Fehler("Fehlender Operand", 2);
        string? Lesen(string d) { var k = Werkzeug.Holen(a, d, out var f); if (k is null) { a.Err.Schreiben($"diff: {d}: {f}\n"); return null; } return k.Inhalt; }
        var x = Lesen(o.Rest[0]); var y = Lesen(o.Rest[1]);
        if (x is null || y is null) return 2;
        if (x == y) return 0;
        if (o.Hat('q')) { a.Zeile($"Dateien {o.Rest[0]} und {o.Rest[1]} sind verschieden."); return 1; }
        var l1 = Werkzeug.Zeilen(x); var l2 = Werkzeug.Zeilen(y);
        int n = l1.Count, m = l2.Count;
        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) lcs[i, j] = l1[i] == l2[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        int p = 0, q = 0;
        var del = new List<int>(); var add = new List<int>();
        void Block()
        {
            if (del.Count == 0 && add.Count == 0) return;
            string R(List<int> l, int fallback) => l.Count == 0 ? fallback.ToString() : l.Count == 1 ? (l[0] + 1).ToString() : $"{l[0] + 1},{l[^1] + 1}";
            if (del.Count > 0 && add.Count > 0) a.Zeile($"{R(del, 0)}c{R(add, 0)}");
            else if (del.Count > 0) a.Zeile($"{R(del, 0)}d{q}");
            else a.Zeile($"{p}a{R(add, 0)}");
            foreach (var i in del) a.Zeile("< " + l1[i]);
            if (del.Count > 0 && add.Count > 0) a.Zeile("---");
            foreach (var j in add) a.Zeile("> " + l2[j]);
            del.Clear(); add.Clear();
        }
        while (p < n || q < m)
        {
            if (p < n && q < m && l1[p] == l2[q]) { Block(); p++; q++; }
            else if (q < m && (p >= n || lcs[p, q + 1] >= lcs[p + 1, q])) { add.Add(q); q++; }
            else { del.Add(p); p++; }
        }
        Block();
        return 1;
    }

    static int Hash(Aufruf a, Func<byte[], byte[]> f)
    {
        int st = 0;
        var dateien = a.Args.Where(x => !x.StartsWith('-')).ToList();
        foreach (var (name, inhalt) in Werkzeug.Eingaben(a, dateien, (d, e) => { a.Err.Schreiben($"{a.Name}: {d}: {e}\n"); st = 1; }))
            a.Zeile(Convert.ToHexString(f(Encoding.UTF8.GetBytes(inhalt))).ToLowerInvariant() + "  " + name);
        return st;
    }

    static int Rev(Aufruf a)
    {
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, a.Args, (d, e) => a.Err.Schreiben($"rev: {d}: {e}\n")))
            foreach (var z in Werkzeug.Zeilen(inhalt)) a.Zeile(new string(z.Reverse().ToArray()));
        return 0;
    }

    static int Tac(Aufruf a)
    {
        int st = 0;
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, a.Args.Where(x => !x.StartsWith('-')).ToList(), (d, e) => { a.Err.Schreiben($"tac: {d}: {e}\n"); st = 1; }))
            foreach (var z in Enumerable.Reverse(Werkzeug.Zeilen(inhalt))) a.Zeile(z);
        return st;
    }

    static int Nl(Aufruf a)
    {
        int nr = 1;
        foreach (var (_, inhalt) in Werkzeug.Eingaben(a, a.Args.Where(x => !x.StartsWith('-')).ToList(), (d, e) => a.Err.Schreiben($"nl: {d}: {e}\n")))
            foreach (var z in Werkzeug.Zeilen(inhalt)) a.Zeile(z.Length == 0 ? "" : $"{nr++,6}\t{z}");
        return 0;
    }
}
