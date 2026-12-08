using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

/// <summary>Kleiner awk-Interpreter: Muster, BEGIN/END, print/printf, Variablen, Arrays, if/for/while, Vergleich, Regex.</summary>
public static class Awk
{
    public static int Ausfuehren(Aufruf a)
    {
        var args = a.Args.ToList();
        string fs = " ";
        var vorbelegt = new Dictionary<string, string>();
        while (args.Count > 0 && args[0].StartsWith('-') && args[0].Length > 1)
        {
            if (args[0].StartsWith("-F")) { var v = args[0].Length > 2 ? args[0][2..] : args.Count > 1 ? args[1] : " "; if (args[0].Length == 2) args.RemoveAt(1); fs = Shell.Escapes(v); args.RemoveAt(0); continue; }
            if (args[0] == "-v" && args.Count > 1) { var t = args[1].Split('=', 2); if (t.Length == 2) vorbelegt[t[0]] = Shell.Escapes(t[1]); args.RemoveRange(0, 2); continue; }
            break;
        }
        if (args.Count == 0) return a.Fehler("Aufruf: awk [-F fs] [-v var=wert] 'programm' [datei …]", 2);
        Programm p;
        try { p = new AwkParser(args[0]).Programm(); }
        catch (FormatException e) { a.Err.Schreiben($"awk: Syntaxfehler: {e.Message}\n"); return 2; }
        var lauf = new Lauf(a, p) { FS = fs };
        foreach (var (n, w) in vorbelegt) lauf.Vars[n] = new Wert(w);
        int st = 0;
        try
        {
            lauf.Bloecke(p.Begin);
            if (p.Haupt.Count > 0 || p.End.Count > 0)
            {
                foreach (var (_, inhalt) in Werkzeug.Eingaben(a, args.Skip(1).ToList(), (d, f) => { a.Err.Schreiben($"awk: Fatal: Datei „{d}“ kann nicht zum Lesen geöffnet werden: {f}\n"); st = 2; }))
                    foreach (var z in Werkzeug.Zeilen(inhalt))
                    {
                        lauf.NR++;
                        lauf.ZeileSetzen(z);
                        try
                        {
                            foreach (var r in p.Haupt)
                                if (r.Muster is null || lauf.Wahr(lauf.Eval(r.Muster)))
                                {
                                    if (r.Aktion is null) lauf.Ausgabe(lauf.Felder[0] + "\n");
                                    else lauf.Anweisung(r.Aktion);
                                }
                        }
                        catch (NextSignal) { }
                    }
            }
            lauf.Bloecke(p.End);
        }
        catch (ExitSig x) { st = x.Code; }
        catch (FormatException e) { a.Err.Schreiben($"awk: {e.Message}\n"); return 2; }
        return st;
    }

    sealed class NextSignal : Exception { }
    sealed class ExitSig : Exception { public int Code; public ExitSig(int c) { Code = c; } }

    public readonly struct Wert
    {
        public readonly string? S; public readonly double N; public readonly bool IstZahl;
        public Wert(string s) { S = s; IstZahl = false; N = 0; }
        public Wert(double n) { N = n; IstZahl = true; S = null; }
        public string Text => IstZahl ? Format(N) : S ?? "";
        public double Zahl => IstZahl ? N : ZahlAus(S ?? "");
        public static string Format(double d) => d == Math.Floor(d) && Math.Abs(d) < 1e16 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("0.######", CultureInfo.InvariantCulture);
        public static double ZahlAus(string s) { var m = Regex.Match(s.TrimStart(), @"^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?"); return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : 0; }
        public bool SiehtNachZahl => IstZahl || Regex.IsMatch((S ?? "").Trim(), @"^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?$");
    }

    // ---------------- AST
    abstract record Ausdruck;
    sealed record Zahl(double W) : Ausdruck;
    sealed record Str(string W) : Ausdruck;
    sealed record Re(string Muster) : Ausdruck;
    sealed record Var(string Name) : Ausdruck;
    sealed record Feld(Ausdruck Index) : Ausdruck;
    sealed record Element(string Name, Ausdruck Index) : Ausdruck;
    sealed record Bin(string Op, Ausdruck L, Ausdruck R) : Ausdruck;
    sealed record Un(string Op, Ausdruck E) : Ausdruck;
    sealed record Zuw(string Op, Ausdruck Ziel, Ausdruck W) : Ausdruck;
    sealed record IncDec(string Op, Ausdruck Ziel, bool Prae) : Ausdruck;
    sealed record Aufr(string Name, List<Ausdruck> Args) : Ausdruck;
    sealed record Bed(Ausdruck B, Ausdruck J, Ausdruck N) : Ausdruck;
    sealed record In(Ausdruck Schluessel, string Array) : Ausdruck;
    sealed record Gruppe(List<Ausdruck> Teile) : Ausdruck;

    abstract record Anw;
    sealed record Block(List<Anw> Liste) : Anw;
    sealed record Druck(List<Ausdruck> Args, bool Format, string? Umleitung, Ausdruck? Ziel) : Anw;
    sealed record AusdrAnw(Ausdruck E) : Anw;
    sealed record Wenn(Ausdruck B, Anw J, Anw? N) : Anw;
    sealed record Solange(Ausdruck B, Anw R) : Anw;
    sealed record Fuer(Anw? Init, Ausdruck? B, Anw? Schritt, Anw R) : Anw;
    sealed record FuerIn(string Var, string Array, Anw R) : Anw;
    sealed record Steuer(string Art, Ausdruck? E) : Anw;
    sealed record Loeschen(string Array, Ausdruck? Index) : Anw;

    sealed record Regel(Ausdruck? Muster, Block? Aktion);
    sealed class Programm { public List<Block> Begin = new(), End = new(); public List<Regel> Haupt = new(); }

    // ---------------- Parser
    sealed class AwkParser
    {
        readonly string s; int i;
        public AwkParser(string s) { this.s = s; }
        void Ws(bool nl = true) { while (i < s.Length) { if (s[i] == '#') { while (i < s.Length && s[i] != '\n') i++; continue; } if (s[i] is ' ' or '\t' or '\r' || (nl && s[i] == '\n') || (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '\n')) { i += s[i] == '\\' ? 2 : 1; continue; } break; } }
        bool Ist(string t, bool nl = true) { Ws(nl); return string.CompareOrdinal(s, i, t, 0, t.Length) == 0; }
        bool Nimm(string t, bool nl = true) { if (Ist(t, nl)) { if (char.IsLetter(t[0]) && i + t.Length < s.Length && (char.IsLetterOrDigit(s[i + t.Length]) || s[i + t.Length] == '_')) return false; i += t.Length; return true; } return false; }
        void Muss(string t) { if (!Nimm(t)) throw new FormatException($"„{t}“ erwartet bei Position {i + 1}"); }
        string? Name() { Ws(false); int st = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; if (st == i || char.IsDigit(s[st])) { i = st; return null; } return s[st..i]; }

        public Programm Programm()
        {
            var p = new Programm();
            while (true)
            {
                Ws(); while (i < s.Length && s[i] == ';') { i++; Ws(); }
                if (i >= s.Length) break;
                if (Nimm("BEGIN")) { p.Begin.Add(BlockLesen()); continue; }
                if (Nimm("END")) { p.End.Add(BlockLesen()); continue; }
                Ausdruck? m = null;
                if (!Ist("{")) { m = Ausdr(); if (Nimm(",", false)) { var m2 = Ausdr(); m = new Bin("bereich", m, m2); } }
                Block? b = Ist("{", false) ? BlockLesen() : null;
                p.Haupt.Add(new Regel(m, b));
            }
            return p;
        }

        Block BlockLesen()
        {
            Muss("{");
            var l = new List<Anw>();
            while (true)
            {
                Ws(); while (i < s.Length && (s[i] == ';' || s[i] == '\n')) { i++; Ws(); }
                if (Nimm("}")) break;
                if (i >= s.Length) throw new FormatException("„}“ fehlt");
                l.Add(Anweisung());
            }
            return new Block(l);
        }

        void Ende() { Ws(false); if (i < s.Length && (s[i] == ';' || s[i] == '\n')) i++; }

        Anw Anweisung()
        {
            Ws();
            if (Ist("{")) return BlockLesen();
            if (Nimm("if")) { Muss("("); var b = Ausdr(); Muss(")"); var j = Anweisung(); int merk = i; Ws(); while (i < s.Length && s[i] == ';') { i++; Ws(); } if (Nimm("else")) return new Wenn(b, j, Anweisung()); i = merk; return new Wenn(b, j, null); }
            if (Nimm("while")) { Muss("("); var b = Ausdr(); Muss(")"); return new Solange(b, Anweisung()); }
            if (Nimm("for"))
            {
                Muss("(");
                int merk = i;
                if (Name() is { } v && Nimm("in") && Name() is { } arr && Nimm(")")) return new FuerIn(v, arr, Anweisung());
                i = merk;
                Anw? init = Ist(";") ? null : new AusdrAnw(Ausdr()); Muss(";");
                Ausdruck? b = Ist(";") ? null : Ausdr(); Muss(";");
                Anw? st = Ist(")") ? null : new AusdrAnw(Ausdr()); Muss(")");
                return new Fuer(init, b, st, Anweisung());
            }
            if (Nimm("next")) { Ende(); return new Steuer("next", null); }
            if (Nimm("exit")) { Ausdruck? e = Ist(";", false) || Ist("}", false) || Ist("\n", false) ? null : Ausdr(); Ende(); return new Steuer("exit", e); }
            if (Nimm("break")) { Ende(); return new Steuer("break", null); }
            if (Nimm("continue")) { Ende(); return new Steuer("continue", null); }
            if (Nimm("delete")) { var n = Name() ?? throw new FormatException("Array erwartet"); Ausdruck? idx = null; if (Nimm("[")) { idx = Ausdr(); Muss("]"); } Ende(); return new Loeschen(n, idx); }
            if (Nimm("printf") || Nimm("print"))
            {
                bool fmt = s[i - 1] == 'f' && s.Substring(i - 6, 6) == "printf";
                var args = new List<Ausdruck>();
                bool klammer = false;
                if (Ist("(", false)) { int merk = i; i++; try { args = Liste(true); Muss(")"); klammer = true; if (!(Ist(";", false) || Ist("}", false) || Ist(">", false) || Ist("|", false) || i >= s.Length || Ist("\n", false))) { i = merk; args = new(); klammer = false; } } catch (FormatException) { i = merk; args = new(); } }
                if (!klammer && !(Ist(";", false) || Ist("}", false) || Ist(">", false) || i >= s.Length || Ist("\n", false))) args = Liste(false);
                string? um = null; Ausdruck? ziel = null;
                if (Nimm(">>", false)) um = ">>"; else if (Nimm(">", false)) um = ">";
                if (um is not null) ziel = Primaer();
                Ende();
                return new Druck(args, fmt, um, ziel);
            }
            var e2 = Ausdr(); Ende();
            return new AusdrAnw(e2);
        }

        List<Ausdruck> Liste(bool inKlammer)
        {
            var l = new List<Ausdruck> { Ausdr(!inKlammer) };
            while (Nimm(",")) l.Add(Ausdr(!inKlammer));
            return l;
        }

        Ausdruck Ausdr(bool ohneGroesser = false) => Zuweisung(ohneGroesser);

        Ausdruck Zuweisung(bool og)
        {
            var l = Bedingt(og);
            foreach (var op in new[] { "+=", "-=", "*=", "/=", "%=", "^=" }) if (Nimm(op, false)) return new Zuw(op, l, Zuweisung(og));
            Ws(false);
            if (i < s.Length && s[i] == '=' && (i + 1 >= s.Length || s[i + 1] != '=')) { i++; return new Zuw("=", l, Zuweisung(og)); }
            return l;
        }
        Ausdruck Bedingt(bool og) { var b = Oder(og); if (Nimm("?", false)) { var j = Bedingt(og); Muss(":"); return new Bed(b, j, Bedingt(og)); } return b; }
        Ausdruck Oder(bool og) { var l = Und(og); while (Nimm("||")) l = new Bin("||", l, Und(og)); return l; }
        Ausdruck Und(bool og) { var l = InAusdr(og); while (Nimm("&&")) l = new Bin("&&", l, InAusdr(og)); return l; }
        Ausdruck InAusdr(bool og) { var l = Match(og); int merk = i; if (Nimm("in", false) && Name() is { } arr) return new In(l, arr); i = merk; return l; }
        Ausdruck Match(bool og)
        {
            var l = Vergleich(og);
            while (true)
            {
                if (Nimm("!~", false)) l = new Bin("!~", l, Vergleich(og));
                else if (Ist("~", false)) { i++; l = new Bin("~", l, Vergleich(og)); }
                else return l;
            }
        }
        Ausdruck Vergleich(bool og)
        {
            var l = Verkettung();
            foreach (var op in new[] { "<=", ">=", "==", "!=", "<", ">" })
            {
                if (og && op == ">") continue;
                if (Nimm(op, false)) return new Bin(op, l, Verkettung());
            }
            return l;
        }
        Ausdruck Verkettung()
        {
            var teile = new List<Ausdruck> { Additiv() };
            while (true)
            {
                Ws(false);
                if (i >= s.Length) break;
                char c = s[i];
                bool start = c == '$' || c == '"' || c == '(' || char.IsDigit(c) || c == '!' && i + 1 < s.Length && s[i + 1] != '=' && s[i + 1] != '~' || (char.IsLetter(c) || c == '_') && !Ist("in ") || c == '-' && false;
                if (!start) break;
                int merk = i;
                try { teile.Add(Additiv()); } catch (FormatException) { i = merk; break; }
            }
            return teile.Count == 1 ? teile[0] : new Gruppe(teile);
        }
        Ausdruck Additiv() { var l = Mult(); while (true) { Ws(false); if (i < s.Length && (s[i] == '+' || s[i] == '-') && !(i + 1 < s.Length && (s[i + 1] == s[i] || s[i + 1] == '='))) { var op = s[i++].ToString(); l = new Bin(op, l, Mult()); } else return l; } }
        Ausdruck Mult() { var l = Unaer(); while (true) { Ws(false); if (i < s.Length && (s[i] is '*' or '/' or '%') && !(i + 1 < s.Length && s[i + 1] == '=')) { var op = s[i++].ToString(); l = new Bin(op, l, Unaer()); } else return l; } }
        Ausdruck Unaer()
        {
            Ws(false);
            if (Nimm("!", false)) return new Un("!", Unaer());
            if (i < s.Length && s[i] == '-' && !(i + 1 < s.Length && s[i + 1] == '-')) { i++; return new Un("-", Unaer()); }
            if (i < s.Length && s[i] == '+' && !(i + 1 < s.Length && s[i + 1] == '+')) { i++; return Unaer(); }
            return Potenz();
        }
        Ausdruck Potenz() { var l = Postfix(); if (Nimm("^", false)) return new Bin("^", l, Unaer()); return l; }
        Ausdruck Postfix()
        {
            if (Nimm("++", false)) return new IncDec("++", Postfix(), true);
            if (Nimm("--", false)) return new IncDec("--", Postfix(), true);
            var p = Primaer();
            if (p is Var or Feld or Element) { if (Nimm("++", false)) return new IncDec("++", p, false); if (Nimm("--", false)) return new IncDec("--", p, false); }
            return p;
        }
        Ausdruck Primaer()
        {
            Ws(false);
            if (i >= s.Length) throw new FormatException("Ausdruck erwartet");
            char c = s[i];
            if (c == '$') { i++; return new Feld(Primaer2()); }
            return Primaer2();
        }
        Ausdruck Primaer2()
        {
            Ws(false);
            if (i >= s.Length) throw new FormatException("Ausdruck erwartet");
            char c = s[i];
            if (c == '(') { i++; var e = Ausdr(); Muss(")"); return e; }
            if (c == '"')
            {
                i++; var sb = new StringBuilder();
                while (i < s.Length && s[i] != '"') { if (s[i] == '\\' && i + 1 < s.Length) { i++; sb.Append(s[i] switch { 'n' => '\n', 't' => '\t', '\\' => '\\', '"' => '"', '/' => '/', _ => s[i] }); i++; continue; } sb.Append(s[i++]); }
                i++; return new Str(sb.ToString());
            }
            if (c == '/') { i++; var sb = new StringBuilder(); while (i < s.Length && s[i] != '/') { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '/') { sb.Append('/'); i += 2; continue; } sb.Append(s[i++]); } i++; return new Re(sb.ToString()); }
            if (char.IsDigit(c) || c == '.') { int st = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; return new Zahl(double.Parse(s[st..i], CultureInfo.InvariantCulture)); }
            var n = Name() ?? throw new FormatException($"Unerwartetes Zeichen „{c}“");
            if (i < s.Length && s[i] == '(') { i++; var args = Ist(")") ? new List<Ausdruck>() : Liste(true); Muss(")"); return new Aufr(n, args); }
            if (n is "length" or "getline") return new Aufr(n, new());
            if (i < s.Length && s[i] == '[') { i++; var idx = Liste(true); Muss("]"); return new Element(n, idx.Count == 1 ? idx[0] : new Aufr("\u0001join", idx)); }
            return new Var(n);
        }
    }

    // ---------------- Laufzeit
    sealed class Lauf
    {
        readonly Aufruf a; readonly Programm p;
        public Dictionary<string, Wert> Vars = new();
        public Dictionary<string, Dictionary<string, Wert>> Arrays = new();
        public List<string> Felder = new() { "" };
        public long NR;
        public string FS { get => Get("FS").Text; set => Vars["FS"] = new Wert(value); }
        readonly Dictionary<Ausdruck, bool> bereich = new();
        public Lauf(Aufruf a, Programm p) { this.a = a; this.p = p; Vars["OFS"] = new(" "); Vars["ORS"] = new("\n"); Vars["SUBSEP"] = new("\u001c"); }
        Wert Get(string n) => n switch { "NR" or "FNR" => new Wert(NR), "NF" => new Wert(Felder.Count - 1), _ => Vars.TryGetValue(n, out var w) ? w : new Wert("") };

        public void ZeileSetzen(string z)
        {
            Felder = new List<string> { z };
            var fs = FS;
            if (fs == " ") Felder.AddRange(z.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            else if (z.Length > 0) Felder.AddRange(fs.Length == 1 ? z.Split(fs[0]) : Regex.Split(z, fs));
        }
        void ZeileNeu() => Felder[0] = string.Join(Get("OFS").Text, Felder.Skip(1));

        public void Ausgabe(string t) => a.Aus.Schreiben(t);
        public void Bloecke(List<Block> l) { foreach (var b in l) Anweisung(b); }
        public bool Wahr(Wert w) => w.IstZahl ? w.N != 0 : (w.S ?? "") != "";

        sealed class BreakS : Exception { }
        sealed class ContS : Exception { }

        public void Anweisung(Anw x)
        {
            switch (x)
            {
                case Block b: foreach (var y in b.Liste) Anweisung(y); break;
                case AusdrAnw e: Eval(e.E); break;
                case Druck d:
                    {
                        string text;
                        if (d.Format) { var v = d.Args.Select(Eval).ToList(); text = v.Count == 0 ? "" : Printf(v[0].Text, v.Skip(1).ToList()); }
                        else text = (d.Args.Count == 0 ? Felder[0] : string.Join(Get("OFS").Text, d.Args.Select(e => Eval(e).Text))) + Get("ORS").Text;
                        if (d.Umleitung is not null)
                        {
                            var ziel = Eval(d.Ziel!).Text;
                            try { a.M.Fs.DateiSchreiben(a.Pfad(ziel), text, a.Wer, d.Umleitung == ">>" || geoeffnet.Contains(ziel), a.Sh.Umask); geoeffnet.Add(ziel); }
                            catch (DateiFehler f) { throw new FormatException($"{ziel}: {f.Message}"); }
                        }
                        else Ausgabe(text);
                        break;
                    }
                case Wenn w: if (Wahr(Eval(w.B))) Anweisung(w.J); else if (w.N is not null) Anweisung(w.N); break;
                case Solange s:
                    while (Wahr(Eval(s.B))) { a.Sh.Schritt2(); try { Anweisung(s.R); } catch (BreakS) { break; } catch (ContS) { } }
                    break;
                case Fuer f:
                    if (f.Init is not null) Anweisung(f.Init);
                    while (f.B is null || Wahr(Eval(f.B)))
                    {
                        a.Sh.Schritt2();
                        try { Anweisung(f.R); } catch (BreakS) { break; } catch (ContS) { }
                        if (f.Schritt is not null) Anweisung(f.Schritt);
                    }
                    break;
                case FuerIn fi:
                    foreach (var k in Arr(fi.Array).Keys.ToList())
                    {
                        Vars[fi.Var] = new Wert(k);
                        try { Anweisung(fi.R); } catch (BreakS) { break; } catch (ContS) { }
                    }
                    break;
                case Steuer st:
                    switch (st.Art)
                    {
                        case "next": throw new NextSignal();
                        case "exit": throw new ExitSig(st.E is null ? 0 : (int)Eval(st.E).Zahl);
                        case "break": throw new BreakS();
                        default: throw new ContS();
                    }
                case Loeschen l: if (l.Index is null) Arr(l.Array).Clear(); else Arr(l.Array).Remove(Eval(l.Index).Text); break;
            }
        }
        readonly HashSet<string> geoeffnet = new();

        Dictionary<string, Wert> Arr(string n) { if (!Arrays.TryGetValue(n, out var d)) Arrays[n] = d = new Dictionary<string, Wert>(); return d; }

        void Setzen(Ausdruck ziel, Wert w)
        {
            switch (ziel)
            {
                case Var v:
                    if (v.Name == "NF") { int n = (int)w.Zahl; while (Felder.Count - 1 < n) Felder.Add(""); if (Felder.Count - 1 > n) Felder.RemoveRange(n + 1, Felder.Count - 1 - n); ZeileNeu(); }
                    else Vars[v.Name] = w;
                    break;
                case Feld f:
                    {
                        int idx = (int)Eval(f.Index).Zahl;
                        if (idx == 0) ZeileSetzen(w.Text);
                        else { while (Felder.Count <= idx) Felder.Add(""); Felder[idx] = w.Text; ZeileNeu(); }
                        break;
                    }
                case Element e: Arr(e.Name)[Eval(e.Index).Text] = w; break;
                default: throw new FormatException("Zuweisung an Nicht-Variable");
            }
        }

        static int Cmp(Wert l, Wert r) => l.SiehtNachZahl && r.SiehtNachZahl ? l.Zahl.CompareTo(r.Zahl) : string.CompareOrdinal(l.Text, r.Text);

        Regex RegexAus(Ausdruck e) => new(Befehle(e is Re r ? r.Muster : Eval(e).Text));
        static string Befehle(string m) => BefehleText.RegexUebersetzen(m, true);

        public Wert Eval(Ausdruck e)
        {
            switch (e)
            {
                case Zahl z: return new Wert(z.W);
                case Str s: return new Wert(s.W);
                case Re r: return new Wert(Regex.IsMatch(Felder[0], Befehle(r.Muster)) ? 1 : 0);
                case Var v: return Get(v.Name);
                case Feld f: { int idx = (int)Eval(f.Index).Zahl; return new Wert(idx >= 0 && idx < Felder.Count ? Felder[idx] : ""); }
                case Element el: { var d = Arr(el.Name); var k = Eval(el.Index).Text; if (!d.TryGetValue(k, out var w)) d[k] = w = new Wert(""); return w; }
                case In i: return new Wert(Arr(i.Array).ContainsKey(Eval(i.Schluessel).Text) ? 1 : 0);
                case Gruppe g: return new Wert(string.Concat(g.Teile.Select(t => Eval(t).Text)));
                case Bed b: return Wahr(Eval(b.B)) ? Eval(b.J) : Eval(b.N);
                case Un u: return u.Op == "!" ? new Wert(Wahr(Eval(u.E)) ? 0 : 1) : new Wert(-Eval(u.E).Zahl);
                case IncDec d:
                    {
                        var alt = Eval(d.Ziel).Zahl; var neu = d.Op == "++" ? alt + 1 : alt - 1;
                        Setzen(d.Ziel, new Wert(neu)); return new Wert(d.Prae ? neu : alt);
                    }
                case Zuw z:
                    {
                        Wert w = Eval(z.W);
                        if (z.Op != "=")
                        {
                            double l = Eval(z.Ziel).Zahl, r = w.Zahl;
                            w = new Wert(z.Op switch { "+=" => l + r, "-=" => l - r, "*=" => l * r, "/=" => r == 0 ? throw new FormatException("Division durch Null") : l / r, "%=" => l % r, _ => Math.Pow(l, r) });
                        }
                        Setzen(z.Ziel, w); return w;
                    }
                case Bin b:
                    switch (b.Op)
                    {
                        case "bereich":
                            {
                                bereich.TryGetValue(b, out var aktiv);
                                if (!aktiv) { if (Wahr(Eval(b.L))) { aktiv = !Wahr(Eval(b.R)); bereich[b] = aktiv; return new Wert(1); } return new Wert(0); }
                                if (Wahr(Eval(b.R))) bereich[b] = false;
                                return new Wert(1);
                            }
                        case "&&": return new Wert(Wahr(Eval(b.L)) && Wahr(Eval(b.R)) ? 1 : 0);
                        case "||": return new Wert(Wahr(Eval(b.L)) || Wahr(Eval(b.R)) ? 1 : 0);
                        case "~": return new Wert(RegexAus(b.R).IsMatch(Eval(b.L).Text) ? 1 : 0);
                        case "!~": return new Wert(RegexAus(b.R).IsMatch(Eval(b.L).Text) ? 0 : 1);
                    }
                    {
                        var l = Eval(b.L); var r = Eval(b.R);
                        return b.Op switch
                        {
                            "+" => new Wert(l.Zahl + r.Zahl),
                            "-" => new Wert(l.Zahl - r.Zahl),
                            "*" => new Wert(l.Zahl * r.Zahl),
                            "/" => r.Zahl == 0 ? throw new FormatException("Division durch Null versucht") : new Wert(l.Zahl / r.Zahl),
                            "%" => new Wert(l.Zahl % r.Zahl),
                            "^" => new Wert(Math.Pow(l.Zahl, r.Zahl)),
                            "<" => new Wert(Cmp(l, r) < 0 ? 1 : 0),
                            "<=" => new Wert(Cmp(l, r) <= 0 ? 1 : 0),
                            ">" => new Wert(Cmp(l, r) > 0 ? 1 : 0),
                            ">=" => new Wert(Cmp(l, r) >= 0 ? 1 : 0),
                            "==" => new Wert(Cmp(l, r) == 0 ? 1 : 0),
                            "!=" => new Wert(Cmp(l, r) != 0 ? 1 : 0),
                            _ => throw new FormatException("Operator " + b.Op),
                        };
                    }
                case Aufr f: return Funktion(f);
            }
            throw new FormatException("Ausdruck");
        }

        Wert Funktion(Aufr f)
        {
            Wert A(int i) => i < f.Args.Count ? Eval(f.Args[i]) : new Wert("");
            switch (f.Name)
            {
                case "\u0001join": return new Wert(string.Join(Get("SUBSEP").Text, f.Args.Select(x => Eval(x).Text)));
                case "length":
                    if (f.Args.Count == 1 && f.Args[0] is Var av && Arrays.ContainsKey(av.Name)) return new Wert(Arrays[av.Name].Count);
                    return new Wert((f.Args.Count == 0 ? Felder[0] : A(0).Text).Length);
                case "toupper": return new Wert(A(0).Text.ToUpperInvariant());
                case "tolower": return new Wert(A(0).Text.ToLowerInvariant());
                case "substr":
                    {
                        var t = A(0).Text; int st = (int)Math.Round(A(1).Zahl); int len = f.Args.Count > 2 ? (int)Math.Round(A(2).Zahl) : int.MaxValue;
                        int von = Math.Max(1, st); long bis = f.Args.Count > 2 ? (long)st + len : long.MaxValue;
                        if (von > t.Length) return new Wert("");
                        int ende = (int)Math.Min(t.Length + 1L, bis);
                        return new Wert(ende <= von ? "" : t[(von - 1)..(ende - 1)]);
                    }
                case "index": return new Wert(A(0).Text.IndexOf(A(1).Text, StringComparison.Ordinal) + 1);
                case "int": return new Wert(Math.Truncate(A(0).Zahl));
                case "sqrt": return new Wert(Math.Sqrt(A(0).Zahl));
                case "sprintf": { var v = f.Args.Select(Eval).ToList(); return new Wert(v.Count == 0 ? "" : Printf(v[0].Text, v.Skip(1).ToList())); }
                case "split":
                    {
                        var t = A(0).Text; var name = f.Args[1] is Var v ? v.Name : throw new FormatException("split: Array erwartet");
                        var sep = f.Args.Count > 2 ? A(2).Text : FS;
                        var teile = sep == " " ? t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries) : t.Length == 0 ? Array.Empty<string>() : sep.Length == 1 ? t.Split(sep[0]) : Regex.Split(t, sep);
                        var d = Arr(name); d.Clear();
                        for (int k = 0; k < teile.Length; k++) d[(k + 1).ToString()] = new Wert(teile[k]);
                        return new Wert(teile.Length);
                    }
                case "sub": case "gsub":
                    {
                        var re = RegexAus(f.Args[0]);
                        var ziel = f.Args.Count > 2 ? f.Args[2] : new Feld(new Zahl(0));
                        var alt = Eval(ziel).Text;
                        var ersatz = A(1).Text;
                        int n = 0;
                        string Ersetzen(Match m) { n++; var sb = new StringBuilder(); for (int k = 0; k < ersatz.Length; k++) { if (ersatz[k] == '\\' && k + 1 < ersatz.Length && ersatz[k + 1] == '&') { sb.Append('&'); k++; } else if (ersatz[k] == '&') sb.Append(m.Value); else sb.Append(ersatz[k]); } return sb.ToString(); }
                        var neu = f.Name == "sub" ? re.Replace(alt, Ersetzen, 1) : re.Replace(alt, Ersetzen);
                        if (n > 0) Setzen(ziel, new Wert(neu));
                        return new Wert(n);
                    }
                case "match":
                    {
                        var m = RegexAus(f.Args[1]).Match(A(0).Text);
                        Vars["RSTART"] = new Wert(m.Success ? m.Index + 1 : 0); Vars["RLENGTH"] = new Wert(m.Success ? m.Length : -1);
                        return new Wert(m.Success ? m.Index + 1 : 0);
                    }
                case "system":
                    {
                        var st = a.Sh.Ausfuehren(A(0).Text, a.Aus, a.Err);
                        return new Wert(st);
                    }
            }
            throw new FormatException($"Funktion „{f.Name}“ ist nicht definiert");
        }

        public static string Printf(string fmt, List<Wert> args)
        {
            var sb = new StringBuilder(); int ai = 0;
            for (int i = 0; i < fmt.Length; i++)
            {
                if (fmt[i] != '%') { sb.Append(fmt[i]); continue; }
                if (i + 1 < fmt.Length && fmt[i + 1] == '%') { sb.Append('%'); i++; continue; }
                var m = Regex.Match(fmt[i..], @"^%([-0+ ]*)(\d*)(?:\.(\d+))?([sdifcxXeg])");
                if (!m.Success) { sb.Append('%'); continue; }
                i += m.Length - 1;
                var w = ai < args.Count ? args[ai++] : new Wert("");
                string flags = m.Groups[1].Value; int breite = m.Groups[2].Value == "" ? 0 : int.Parse(m.Groups[2].Value);
                int? prec = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : null;
                string t = m.Groups[4].Value switch
                {
                    "s" => prec is { } p ? w.Text[..Math.Min(p, w.Text.Length)] : w.Text,
                    "d" or "i" => ((long)Math.Truncate(w.Zahl)).ToString(CultureInfo.InvariantCulture),
                    "f" => w.Zahl.ToString("F" + (prec ?? 6), CultureInfo.InvariantCulture),
                    "e" => w.Zahl.ToString((prec ?? 6) == 0 ? "0e+00" : "0." + new string('0', prec ?? 6) + "e+00", CultureInfo.InvariantCulture),
                    "g" => Wert.Format(w.Zahl),
                    "c" => w.IstZahl ? ((char)(int)w.Zahl).ToString() : w.Text.Length > 0 ? w.Text[..1] : "",
                    "x" => ((long)w.Zahl).ToString("x"),
                    _ => ((long)w.Zahl).ToString("X"),
                };
                if (flags.Contains('+') && m.Groups[4].Value is "d" or "i" or "f" && w.Zahl >= 0) t = "+" + t;
                if (flags.Contains('-')) t = t.PadRight(breite);
                else if (flags.Contains('0') && m.Groups[4].Value != "s") t = t.StartsWith('-') ? "-" + t[1..].PadLeft(breite - 1, '0') : t.PadLeft(breite, '0');
                else t = t.PadLeft(breite);
                sb.Append(t);
            }
            return sb.ToString();
        }
    }
}
