using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public static class Glob
{
    public static string Escapen(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s) { if (c is '*' or '?' or '[' or ']' or '\\') sb.Append('\\'); sb.Append(c); }
        return sb.ToString();
    }

    public static string Entescapen(string s) => Regex.Replace(s, @"\\(.)", "$1");

    public static Regex AlsRegex(string muster, bool punktSchuetzen = false)
    {
        var sb = new StringBuilder("^");
        for (int i = 0; i < muster.Length; i++)
        {
            char c = muster[i];
            if (c == '\\' && i + 1 < muster.Length) { sb.Append(Regex.Escape(muster[i + 1].ToString())); i++; continue; }
            if (c == '*') { sb.Append(punktSchuetzen ? "[^/]*" : ".*"); continue; }
            if (c == '?') { sb.Append(punktSchuetzen ? "[^/]" : "."); continue; }
            if (c == '[')
            {
                int e = i + 2 <= muster.Length ? muster.IndexOf(']', Math.Min(i + 2, muster.Length)) : -1;
                if (e > 0)
                {
                    var innen = muster[(i + 1)..e];
                    if (innen.StartsWith('!')) innen = "^" + innen[1..];
                    sb.Append('[').Append(innen.Replace("\\", "\\\\")).Append(']');
                    i = e; continue;
                }
            }
            sb.Append(Regex.Escape(c.ToString()));
        }
        sb.Append('$');
        try { return new Regex(sb.ToString(), RegexOptions.CultureInvariant); }
        catch (ArgumentException) { return new Regex("^" + Regex.Escape(muster) + "$"); }
    }

    public static bool Passt(string muster, string text) => AlsRegex(muster).IsMatch(text);

    public static bool HatGlob(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\') { i++; continue; }
            if (s[i] is '*' or '?' or '[') return true;
        }
        return false;
    }

    /// <summary>Dateinamen-Expansion relativ zum aktuellen Ordner. Ergebnis sortiert wie bei Bash.</summary>
    public static List<string> Dateien(Shell sh, string muster)
    {
        bool absolut = muster.StartsWith('/');
        var teile = muster.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var kandidaten = new List<(string anzeige, string pfad)> { (absolut ? "/" : "", absolut ? "/" : sh.Cwd) };
        for (int t = 0; t < teile.Length; t++)
        {
            var teil = teile[t];
            var neu = new List<(string, string)>();
            foreach (var (anzeige, pfad) in kandidaten)
            {
                string Verbinden(string a, string n) => a == "" ? n : a.EndsWith('/') ? a + n : a + "/" + n;
                if (!HatGlob(teil))
                {
                    var name = Entescapen(teil);
                    var p = Dateisystem.Normalisieren(name, pfad);
                    Knoten? k;
                    try { k = sh.M.Fs.Finden(p, true, sh.Wer); } catch (DateiFehler) { k = null; }
                    if (k is not null) neu.Add((Verbinden(anzeige, name), p));
                    continue;
                }
                Knoten? ordner;
                try { ordner = sh.M.Fs.Finden(pfad, true, sh.Wer); } catch (DateiFehler) { ordner = null; }
                if (ordner is null || !ordner.IstVerzeichnis || !Dateisystem.Darf(ordner, sh.Wer, Zugriff.Lesen)) continue;
                var re = AlsRegex(teil);
                foreach (var n in ordner.Kinder.Keys)
                {
                    if (n.StartsWith('.') && !teil.StartsWith('.')) continue;
                    if (!re.IsMatch(n)) continue;
                    neu.Add((Verbinden(anzeige, n), Dateisystem.Normalisieren(n, pfad)));
                }
            }
            kandidaten = neu;
        }
        var erg = kandidaten.Select(k => k.anzeige).Where(a => a != "").ToList();
        erg.Sort(Sortierung.Vergleich);
        return erg;
    }
}

/// <summary>Sortierung wie ls/Bash unter de_DE.UTF-8: Groß-/Kleinschreibung und Satzzeichen zuerst ignorieren.</summary>
public static class Sortierung
{
    public static int Vergleich(string a, string b)
    {
        static string Schluessel(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        int c = string.CompareOrdinal(Schluessel(a), Schluessel(b));
        if (c != 0) return c;
        c = string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant());
        return c != 0 ? c : -string.CompareOrdinal(a, b);
    }
}

/// <summary>Ganzzahl-Arithmetik für $(( … )) und test.</summary>
public static class Rechnen
{
    public static long Auswerten(string ausdruck, Shell sh)
    {
        var p = new RechenParser(ausdruck, sh);
        if (p.Leer) return 0;
        var w = p.Zuweisung();
        p.Ende();
        return w;
    }

    sealed class RechenParser
    {
        readonly string s; int i; readonly Shell sh;
        public RechenParser(string s, Shell sh) { this.s = s; this.sh = sh; }
        public bool Leer => s.Trim().Length == 0;
        void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        bool Ist(string op) { Ws(); if (string.CompareOrdinal(s, i, op, 0, op.Length) == 0) { i += op.Length; return true; } return false; }
        bool Spaeh(string op) { Ws(); return string.CompareOrdinal(s, i, op, 0, op.Length) == 0; }
        public void Ende() { Ws(); if (i < s.Length) throw new FormatException(); }

        public long Zuweisung()
        {
            Ws();
            int start = i;
            var m = Regex.Match(s[i..], @"^([A-Za-z_][A-Za-z0-9_]*)\s*(\+\+|--|\+=|-=|\*=|/=|%=|=(?!=))");
            if (m.Success)
            {
                var name = m.Groups[1].Value; var op = m.Groups[2].Value;
                i += m.Length;
                long alt = Wert(name);
                long neu = op switch
                {
                    "++" => alt + 1, "--" => alt - 1,
                    "+=" => alt + Zuweisung(), "-=" => alt - Zuweisung(), "*=" => alt * Zuweisung(),
                    "/=" => alt / Zuweisung(), "%=" => alt % Zuweisung(), _ => Zuweisung(),
                };
                sh.Vars[name] = neu.ToString();
                return op is "++" or "--" ? alt : neu;
            }
            i = start;
            return Oder();
        }
        long Wert(string name) { var v = sh.Variable(name); return long.TryParse(v?.Trim(), out var x) ? x : 0; }
        long Oder() { var l = Und(); while (Ist("||")) { var r = Und(); l = (l != 0 || r != 0) ? 1 : 0; } return l; }
        long Und() { var l = Gleich(); while (Ist("&&")) { var r = Gleich(); l = (l != 0 && r != 0) ? 1 : 0; } return l; }
        long Gleich()
        {
            var l = Vergleich();
            while (true)
            {
                if (Ist("==")) l = l == Vergleich() ? 1 : 0;
                else if (Ist("!=")) l = l != Vergleich() ? 1 : 0;
                else return l;
            }
        }
        long Vergleich()
        {
            var l = Summe();
            while (true)
            {
                if (Ist("<=")) l = l <= Summe() ? 1 : 0;
                else if (Ist(">=")) l = l >= Summe() ? 1 : 0;
                else if (Ist("<")) l = l < Summe() ? 1 : 0;
                else if (Ist(">")) l = l > Summe() ? 1 : 0;
                else return l;
            }
        }
        long Summe()
        {
            var l = Produkt();
            while (true)
            {
                if (Spaeh("++") || Spaeh("--")) return l;
                if (Ist("+")) l += Produkt();
                else if (Ist("-")) l -= Produkt();
                else return l;
            }
        }
        long Produkt()
        {
            var l = Potenz();
            while (true)
            {
                if (Ist("*")) l *= Potenz();
                else if (Ist("/")) { var r = Potenz(); if (r == 0) throw new DivideByZeroException(); l /= r; }
                else if (Ist("%")) { var r = Potenz(); if (r == 0) throw new DivideByZeroException(); l %= r; }
                else return l;
            }
        }
        long Potenz() { var b = Unaer(); if (Ist("**")) { var e = Potenz(); long r = 1; for (int k = 0; k < e && k < 64; k++) r *= b; return r; } return b; }
        long Unaer()
        {
            if (Ist("!")) return Unaer() == 0 ? 1 : 0;
            if (Ist("-")) return -Unaer();
            if (Ist("+")) return Unaer();
            return Atom();
        }
        long Atom()
        {
            Ws();
            if (Ist("(")) { var v = Zuweisung(); if (!Ist(")")) throw new FormatException(); return v; }
            if (i < s.Length && s[i] == '$') i++;
            var m = Regex.Match(s[i..], @"^(0x[0-9a-fA-F]+|\d+|[A-Za-z_][A-Za-z0-9_]*)");
            if (!m.Success) throw new FormatException();
            i += m.Length;
            var t = m.Value;
            if (t.StartsWith("0x")) return Convert.ToInt64(t[2..], 16);
            if (char.IsDigit(t[0])) return t.Length > 1 && t[0] == '0' ? Convert.ToInt64(t, 8) : long.Parse(t);
            return Wert(t);
        }
    }
}
