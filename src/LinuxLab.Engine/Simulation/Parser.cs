using System.Text;

namespace LinuxLab.Engine.Simulation;

/// <summary>Eingabe ist noch nicht fertig (offenes Anführungszeichen, if ohne fi …). Das Terminal fragt dann mit „> “ nach.</summary>
public sealed class UnvollstaendigException : Exception { public UnvollstaendigException() : base("unvollständig") { } }

public sealed class SyntaxFehler : Exception { public SyntaxFehler(string m) : base(m) { } }

public enum Quote { Keine, Einfach, Doppelt }

public abstract record WortTeil;
public sealed record TextTeil(string Text, Quote Q) : WortTeil;
public sealed record VarTeil(string Name, bool InDoppelt, string Op = "", string Arg = "") : WortTeil;
public sealed record BefehlTeil(string Quelle, bool InDoppelt) : WortTeil;
public sealed record RechenTeil(string Ausdruck, bool InDoppelt) : WortTeil;

public sealed class Wort
{
    public List<WortTeil> Teile { get; } = new();
    /// <summary>Ein einfaches, ungequotetes Wort (für Schlüsselwörter wie if, then, done).</summary>
    public string? Roh => Teile.Count == 1 && Teile[0] is TextTeil { Q: Quote.Keine } t ? t.Text : Teile.Count == 0 ? "" : null;
    public string Anzeige()
    {
        var sb = new StringBuilder();
        foreach (var t in Teile)
            sb.Append(t switch
            {
                TextTeil x => x.Text,
                VarTeil v => "$" + v.Name,
                BefehlTeil b => "$(" + b.Quelle + ")",
                RechenTeil r => "$((" + r.Ausdruck + "))",
                _ => "",
            });
        return sb.ToString();
    }
    public static Wort Literal(string s) { var w = new Wort(); w.Teile.Add(new TextTeil(s, Quote.Einfach)); return w; }
}

public sealed class Heredoc
{
    public string Ende { get; init; } = "";
    public bool TabsWeg { get; init; }
    public bool Woertlich { get; init; }
    public string Inhalt { get; set; } = "";
    public bool Fertig { get; set; }
}

public sealed record Umleitung(string Op, Wort? Ziel, Heredoc? Doc);

public abstract class Befehl { public List<Umleitung> Umleitungen { get; } = new(); }
public sealed class EinfacherBefehl : Befehl
{
    public List<(string Name, Wort Wert, bool Anhaengen)> Zuweisungen { get; } = new();
    public List<Wort> Woerter { get; } = new();
}
public sealed class WennBefehl : Befehl
{
    public List<(Liste Bedingung, Liste Rumpf)> Zweige { get; } = new();
    public Liste? Sonst { get; set; }
}
public sealed class FuerBefehl : Befehl
{
    public string Variable { get; init; } = "";
    public List<Wort>? Werte { get; init; }
    public Liste Rumpf { get; init; } = new();
}
public sealed class SolangeBefehl : Befehl
{
    public Liste Bedingung { get; init; } = new();
    public Liste Rumpf { get; init; } = new();
    public bool Bis { get; init; }
}
public sealed class FallBefehl : Befehl
{
    public Wort Wert { get; init; } = new();
    public List<(List<Wort> Muster, Liste Rumpf)> Faelle { get; } = new();
}
public sealed class GruppenBefehl : Befehl
{
    public Liste Inhalt { get; init; } = new();
    public bool Unterschale { get; init; }
}
public sealed class FunktionsDefinition : Befehl
{
    public string Name { get; init; } = "";
    public Befehl Rumpf { get; init; } = null!;
}
public sealed class RechenBefehl : Befehl { public string Ausdruck { get; init; } = ""; }

public sealed class Pipeline
{
    public List<Befehl> Befehle { get; } = new();
    public bool Negiert { get; set; }
}
public sealed class UndOder
{
    public List<Pipeline> Teile { get; } = new();
    public List<string> Ops { get; } = new();
    public bool Hintergrund { get; set; }
}
public sealed class Liste { public List<UndOder> Eintraege { get; } = new(); }

enum TokArt { Wort, Op, Ende }

sealed class Token
{
    public TokArt Art;
    public string Op = "";
    public Wort? Wort;
    public override string ToString() => Art == TokArt.Wort ? Wort!.Anzeige() : Art == TokArt.Op ? Op : "EOF";
}

/// <summary>Lexer und Parser für eine Bash-ähnliche Shell (Teilmenge, aber mit echten Regeln für Quoting, Pipes, Umleitungen und Kontrollstrukturen).</summary>
public sealed class Parser
{
    readonly string s;
    int i;
    Token? vorschau;
    readonly List<Heredoc> offeneHeredocs = new();

    Parser(string quelle) { s = quelle.Replace("\r\n", "\n").Replace('\r', '\n'); }

    public static Liste Parsen(string quelle)
    {
        var p = new Parser(quelle);
        var l = p.ListeLesen(ende: Array.Empty<string>());
        var t = p.Naechstes();
        if (t.Art != TokArt.Ende) throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{t}“");
        if (p.offeneHeredocs.Count > 0) throw new UnvollstaendigException();
        return l;
    }

    // ------------------------------------------------------------ Lexer

    Token Naechstes() { if (vorschau is not null) { var t = vorschau; vorschau = null; return t; } return Lesen(); }
    Token Spaehen() => vorschau ??= Lesen();

    static bool IstTrenner(char c) => c is ' ' or '\t' or '\n' or ';' or '&' or '|' or '<' or '>' or '(' or ')';

    Token Lesen()
    {
        while (i < s.Length)
        {
            char c = s[i];
            if (c is ' ' or '\t') { i++; continue; }
            if (c == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i += 2; continue; }
            if (c == '#') { while (i < s.Length && s[i] != '\n') i++; continue; }
            break;
        }
        if (i >= s.Length) return new Token { Art = TokArt.Ende };
        char z = s[i];
        if (z == '\n')
        {
            i++;
            HeredocsLesen();
            return new Token { Art = TokArt.Op, Op = "\n" };
        }
        string? op = OperatorAn(i);
        if (op is not null) { i += op.Length; return new Token { Art = TokArt.Op, Op = op }; }
        return new Token { Art = TokArt.Wort, Wort = WortLesen() };
    }

    string? OperatorAn(int p)
    {
        string[] ops = { "2>&1", ">&2", "1>&2", "&>>", "2>>", "<<-", "<<<", "&&", "||", ";;", ">>", "<<", "&>", "2>", "1>", "|", ";", "&", "(", ")", "<", ">" };
        foreach (var o in ops)
        {
            if (string.CompareOrdinal(s, p, o, 0, o.Length) != 0) continue;
            if ((o[0] == '2' || o[0] == '1') && p > 0 && !IstTrenner(s[p - 1])) continue;
            return o;
        }
        return null;
    }

    void HeredocsLesen()
    {
        foreach (var h in offeneHeredocs)
        {
            var sb = new StringBuilder();
            bool gefunden = false;
            while (i < s.Length)
            {
                int nl = s.IndexOf('\n', i);
                string zeile = nl < 0 ? s[i..] : s[i..nl];
                i = nl < 0 ? s.Length : nl + 1;
                string vergleich = h.TabsWeg ? zeile.TrimStart('\t') : zeile;
                if (vergleich == h.Ende) { gefunden = true; break; }
                sb.Append(h.TabsWeg ? zeile.TrimStart('\t') : zeile).Append('\n');
            }
            if (!gefunden) throw new UnvollstaendigException();
            h.Inhalt = sb.ToString();
            h.Fertig = true;
        }
        offeneHeredocs.Clear();
    }

    Wort WortLesen()
    {
        var w = new Wort();
        var roh = new StringBuilder();
        void Flush() { if (roh.Length > 0) { w.Teile.Add(new TextTeil(roh.ToString(), Quote.Keine)); roh.Clear(); } }
        while (i < s.Length)
        {
            char c = s[i];
            if (IstTrenner(c))
            {
                // „=(“ o. ä. kommt in dieser Teilmenge nicht vor; Trenner beendet das Wort
                break;
            }
            if (c == '\\')
            {
                if (i + 1 >= s.Length) { i++; break; }
                if (s[i + 1] == '\n') { i += 2; continue; }
                Flush();
                w.Teile.Add(new TextTeil(s[i + 1].ToString(), Quote.Einfach));
                i += 2; continue;
            }
            if (c == '\'')
            {
                Flush();
                int e = s.IndexOf('\'', i + 1);
                if (e < 0) throw new UnvollstaendigException();
                w.Teile.Add(new TextTeil(s[(i + 1)..e], Quote.Einfach));
                i = e + 1; continue;
            }
            if (c == '"') { Flush(); i++; DoppeltLesen(w); continue; }
            if (c == '$' || c == '`') { var t = DollarLesen(false); if (t is null) { roh.Append(c); i++; } else { Flush(); w.Teile.Add(t); } continue; }
            roh.Append(c); i++;
        }
        Flush();
        return w;
    }

    void DoppeltLesen(Wort w)
    {
        var sb = new StringBuilder();
        void Flush() { w.Teile.Add(new TextTeil(sb.ToString(), Quote.Doppelt)); sb.Clear(); }
        while (true)
        {
            if (i >= s.Length) throw new UnvollstaendigException();
            char c = s[i];
            if (c == '"') { i++; Flush(); return; }
            if (c == '\\' && i + 1 < s.Length && s[i + 1] is '"' or '\\' or '$' or '`') { sb.Append(s[i + 1]); i += 2; continue; }
            if (c == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i += 2; continue; }
            if (c == '$' || c == '`')
            {
                var t = DollarLesen(true);
                if (t is null) { sb.Append(c); i++; continue; }
                if (sb.Length > 0) Flush();
                w.Teile.Add(t); continue;
            }
            sb.Append(c); i++;
        }
    }

    WortTeil? DollarLesen(bool inDoppelt)
    {
        if (s[i] == '`')
        {
            int e = s.IndexOf('`', i + 1);
            if (e < 0) throw new UnvollstaendigException();
            var q = s[(i + 1)..e]; i = e + 1;
            return new BefehlTeil(q, inDoppelt);
        }
        if (i + 1 >= s.Length) return null;
        char n = s[i + 1];
        if (n == '(' && i + 2 < s.Length && s[i + 2] == '(')
        {
            int start = i + 3, tiefe = 2, p = start;
            while (p < s.Length && tiefe > 0) { if (s[p] == '(') tiefe++; else if (s[p] == ')') tiefe--; p++; }
            if (tiefe > 0) throw new UnvollstaendigException();
            var ausdruck = s[start..(p - 2)]; i = p;
            return new RechenTeil(ausdruck, inDoppelt);
        }
        if (n == '(')
        {
            int start = i + 2, p = KlammerEnde(start);
            var q = s[start..p]; i = p + 1;
            return new BefehlTeil(q, inDoppelt);
        }
        if (n == '{')
        {
            int e = s.IndexOf('}', i + 2);
            if (e < 0) throw new UnvollstaendigException();
            var inhalt = s[(i + 2)..e]; i = e + 1;
            if (inhalt.StartsWith('#')) return new VarTeil(inhalt[1..], inDoppelt, "#");
            foreach (var op in new[] { ":-", ":=", ":+", "-", "=", "+" })
            {
                int k = inhalt.IndexOf(op, StringComparison.Ordinal);
                if (k > 0 && IstName(inhalt[..k])) return new VarTeil(inhalt[..k], inDoppelt, op, inhalt[(k + op.Length)..]);
            }
            return new VarTeil(inhalt, inDoppelt);
        }
        if (n is '?' or '#' or '@' or '*' or '$' or '!' or '0' or '1' or '2' or '3' or '4' or '5' or '6' or '7' or '8' or '9')
        {
            i += 2; return new VarTeil(n.ToString(), inDoppelt);
        }
        if (char.IsLetter(n) || n == '_')
        {
            int p = i + 1;
            while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_')) p++;
            var name = s[(i + 1)..p]; i = p;
            return new VarTeil(name, inDoppelt);
        }
        return null;
    }

    int KlammerEnde(int start)
    {
        int tiefe = 1, p = start;
        while (p < s.Length)
        {
            char c = s[p];
            if (c == '\'') { int e = s.IndexOf('\'', p + 1); if (e < 0) throw new UnvollstaendigException(); p = e + 1; continue; }
            if (c == '"') { p++; while (p < s.Length && s[p] != '"') { if (s[p] == '\\') p++; p++; } p++; continue; }
            if (c == '\\') { p += 2; continue; }
            if (c == '(') tiefe++;
            else if (c == ')') { tiefe--; if (tiefe == 0) return p; }
            p++;
        }
        throw new UnvollstaendigException();
    }

    public static bool IstName(string n) => n.Length > 0 && (char.IsLetter(n[0]) || n[0] == '_') && n.All(c => char.IsLetterOrDigit(c) || c == '_');

    // ------------------------------------------------------------ Parser

    static readonly HashSet<string> Reserviert = new() { "then", "elif", "else", "fi", "do", "done", "esac", "}", "in" };

    bool IstWort(Token t, string w) => t.Art == TokArt.Wort && t.Wort!.Roh == w;

    void ZeilenUeberspringen() { while (Spaehen() is { Art: TokArt.Op, Op: "\n" }) Naechstes(); }

    Liste ListeLesen(string[] ende)
    {
        var l = new Liste();
        while (true)
        {
            var t = Spaehen();
            while (t.Art == TokArt.Op && (t.Op == "\n" || t.Op == ";")) { if (t.Op == ";" && l.Eintraege.Count == 0) throw new SyntaxFehler("Syntaxfehler beim unerwarteten Symbol „;“"); Naechstes(); t = Spaehen(); }
            if (t.Art == TokArt.Ende) return l;
            if (t.Art == TokArt.Op && (t.Op == ")" || t.Op == ";;")) return l;
            if (t.Art == TokArt.Wort && t.Wort!.Roh is { } r && ende.Contains(r)) return l;
            l.Eintraege.Add(UndOderLesen());
            t = Spaehen();
            if (t.Art == TokArt.Op && (t.Op is ";" or "\n" or "&")) { if (t.Op == "&") l.Eintraege[^1].Hintergrund = true; Naechstes(); continue; }
            return l;
        }
    }

    UndOder UndOderLesen()
    {
        var u = new UndOder();
        u.Teile.Add(PipelineLesen());
        while (Spaehen() is { Art: TokArt.Op } t && (t.Op == "&&" || t.Op == "||"))
        {
            Naechstes();
            ZeilenUeberspringen();
            if (Spaehen().Art == TokArt.Ende) throw new UnvollstaendigException();
            u.Ops.Add(t.Op);
            u.Teile.Add(PipelineLesen());
        }
        return u;
    }

    Pipeline PipelineLesen()
    {
        var p = new Pipeline();
        if (IstWort(Spaehen(), "!")) { Naechstes(); p.Negiert = true; }
        p.Befehle.Add(BefehlLesen());
        while (Spaehen() is { Art: TokArt.Op, Op: "|" })
        {
            Naechstes();
            ZeilenUeberspringen();
            if (Spaehen().Art == TokArt.Ende) throw new UnvollstaendigException();
            p.Befehle.Add(BefehlLesen());
        }
        return p;
    }

    void Erwarte(string wort)
    {
        ZeilenUeberspringen();
        var t = Naechstes();
        if (t.Art == TokArt.Ende) throw new UnvollstaendigException();
        if (!IstWort(t, wort)) throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{t}“ (erwartet: „{wort}“)");
    }

    Befehl BefehlLesen()
    {
        var t = Spaehen();
        if (t.Art == TokArt.Ende) throw new UnvollstaendigException();
        Befehl b;
        if (t.Art == TokArt.Op && t.Op == "(")
        {
            Naechstes();
            if (Spaehen() is { Art: TokArt.Op, Op: "(" }) throw new SyntaxFehler("(( … )) wird in LinuxLab nicht unterstützt. Nutze $(( … )) oder [ … ].");
            var inhalt = ListeLesen(Array.Empty<string>());
            var z = Naechstes();
            if (z.Art == TokArt.Ende) throw new UnvollstaendigException();
            if (z.Op != ")") throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{z}“");
            b = new GruppenBefehl { Inhalt = inhalt, Unterschale = true };
        }
        else if (t.Art == TokArt.Op && t.Op is not ("<" or ">" or ">>" or "2>" or "2>>" or "&>" or "<<" or "<<-" or "<<<" or "2>&1" or ">&2" or "1>&2" or "1>" or "&>>"))
            throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{(t.Op == "\n" ? "Zeilenumbruch" : t.Op)}“");
        else if (t.Art == TokArt.Wort && t.Wort!.Roh is { } r && r is "if" or "for" or "while" or "until" or "case" or "{" or "function")
        {
            Naechstes();
            b = r switch
            {
                "if" => WennLesen(),
                "for" => FuerLesen(),
                "while" => SolangeLesen(false),
                "until" => SolangeLesen(true),
                "case" => FallLesen(),
                "function" => FunktionLesen(null),
                _ => GruppeLesen(),
            };
        }
        else if (t.Art == TokArt.Wort && t.Wort!.Roh is { } rw && Reserviert.Contains(rw))
            throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{rw}“");
        else
        {
            var e = EinfachLesen();
            if (e is FunktionsDefinition f) return f;
            b = e;
        }
        UmleitungenLesen(b);
        return b;
    }

    Befehl GruppeLesen()
    {
        var l = ListeLesen(new[] { "}" });
        Erwarte("}");
        return new GruppenBefehl { Inhalt = l };
    }

    Befehl FunktionLesen(string? name)
    {
        if (name is null)
        {
            var t = Naechstes();
            if (t.Art != TokArt.Wort) throw new SyntaxFehler("Funktionsname fehlt");
            name = t.Wort!.Roh ?? throw new SyntaxFehler("Ungültiger Funktionsname");
            if (Spaehen() is { Art: TokArt.Op, Op: "(" }) { Naechstes(); var z = Naechstes(); if (z.Op != ")") throw new SyntaxFehler("„)“ erwartet"); }
        }
        ZeilenUeberspringen();
        var rumpf = BefehlLesen();
        return new FunktionsDefinition { Name = name, Rumpf = rumpf };
    }

    Befehl WennLesen()
    {
        var w = new WennBefehl();
        var bed = ListeLesen(new[] { "then" });
        Erwarte("then");
        var rumpf = ListeLesen(new[] { "elif", "else", "fi" });
        w.Zweige.Add((bed, rumpf));
        while (true)
        {
            ZeilenUeberspringen();
            var t = Naechstes();
            if (t.Art == TokArt.Ende) throw new UnvollstaendigException();
            if (IstWort(t, "fi")) return w;
            if (IstWort(t, "elif"))
            {
                var b2 = ListeLesen(new[] { "then" });
                Erwarte("then");
                w.Zweige.Add((b2, ListeLesen(new[] { "elif", "else", "fi" })));
                continue;
            }
            if (IstWort(t, "else")) { w.Sonst = ListeLesen(new[] { "fi" }); Erwarte("fi"); return w; }
            throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{t}“ (erwartet: „fi“)");
        }
    }

    Befehl FuerLesen()
    {
        var t = Naechstes();
        if (t.Art == TokArt.Ende) throw new UnvollstaendigException();
        if (t.Art == TokArt.Op && t.Op == "(") throw new SyntaxFehler("for ((…)) wird in LinuxLab nicht unterstützt. Nutze for i in $(seq 1 5) oder {1..5}.");
        var name = t.Wort?.Roh;
        if (name is null || !IstName(name)) throw new SyntaxFehler($"„{t}“: Ungültiger Bezeichner");
        List<Wort>? werte = null;
        var n = Spaehen();
        if (n.Art == TokArt.Op && n.Op is ";" or "\n") { Naechstes(); ZeilenUeberspringen(); }
        if (IstWort(Spaehen(), "in"))
        {
            Naechstes();
            werte = new List<Wort>();
            while (Spaehen() is { Art: TokArt.Wort } w) { Naechstes(); werte.Add(w.Wort!); }
            var tr = Naechstes();
            if (tr.Art == TokArt.Ende) throw new UnvollstaendigException();
            if (tr.Op is not (";" or "\n")) throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{tr}“");
        }
        Erwarte("do");
        var rumpf = ListeLesen(new[] { "done" });
        Erwarte("done");
        return new FuerBefehl { Variable = name, Werte = werte, Rumpf = rumpf };
    }

    Befehl SolangeLesen(bool bis)
    {
        var bed = ListeLesen(new[] { "do" });
        Erwarte("do");
        var rumpf = ListeLesen(new[] { "done" });
        Erwarte("done");
        return new SolangeBefehl { Bedingung = bed, Rumpf = rumpf, Bis = bis };
    }

    Befehl FallLesen()
    {
        var t = Naechstes();
        if (t.Art != TokArt.Wort) throw new UnvollstaendigException();
        var f = new FallBefehl { Wert = t.Wort! };
        Erwarte("in");
        while (true)
        {
            ZeilenUeberspringen();
            var n = Spaehen();
            if (n.Art == TokArt.Ende) throw new UnvollstaendigException();
            if (IstWort(n, "esac")) { Naechstes(); return f; }
            if (n is { Art: TokArt.Op, Op: "(" }) Naechstes();
            var muster = new List<Wort>();
            while (true)
            {
                var m = Naechstes();
                if (m.Art == TokArt.Ende) throw new UnvollstaendigException();
                if (m.Art != TokArt.Wort) throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{m}“");
                muster.Add(m.Wort!);
                var x = Naechstes();
                if (x.Art == TokArt.Ende) throw new UnvollstaendigException();
                if (x.Op == "|") continue;
                if (x.Op == ")") break;
                throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{x}“");
            }
            var rumpf = ListeLesen(new[] { "esac" });
            f.Faelle.Add((muster, rumpf));
            ZeilenUeberspringen();
            var e = Spaehen();
            if (e is { Art: TokArt.Op, Op: ";;" }) { Naechstes(); continue; }
            if (IstWort(e, "esac")) { Naechstes(); return f; }
            if (e.Art == TokArt.Ende) throw new UnvollstaendigException();
            throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{e}“");
        }
    }

    static bool IstUmleitung(Token t) => t.Art == TokArt.Op && t.Op is "<" or ">" or ">>" or "2>" or "2>>" or "&>" or "&>>" or "<<" or "<<-" or "<<<" or "2>&1" or ">&2" or "1>&2" or "1>";

    void UmleitungenLesen(Befehl b)
    {
        while (IstUmleitung(Spaehen())) b.Umleitungen.Add(UmleitungLesen());
    }

    Umleitung UmleitungLesen()
    {
        var op = Naechstes().Op;
        if (op is "2>&1" or ">&2" or "1>&2") return new Umleitung(op, null, null);
        var z = Naechstes();
        if (z.Art == TokArt.Ende) throw new SyntaxFehler("Syntaxfehler beim unerwarteten Symbol „Zeilenumbruch“");
        if (z.Art != TokArt.Wort) throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{(z.Op == "\n" ? "Zeilenumbruch" : z.Op)}“");
        if (op is "<<" or "<<-")
        {
            bool woertlich = z.Wort!.Teile.Any(t => t is TextTeil { Q: not Quote.Keine });
            string ende = string.Concat(z.Wort.Teile.OfType<TextTeil>().Select(t => t.Text));
            var h = new Heredoc { Ende = ende, TabsWeg = op == "<<-", Woertlich = woertlich };
            offeneHeredocs.Add(h);
            return new Umleitung(op, z.Wort, h);
        }
        return new Umleitung(op == "1>" ? ">" : op, z.Wort, null);
    }

    Befehl EinfachLesen()
    {
        var e = new EinfacherBefehl();
        bool zuweisungMoeglich = true;
        while (true)
        {
            var t = Spaehen();
            if (IstUmleitung(t)) { e.Umleitungen.Add(UmleitungLesen()); continue; }
            if (t.Art != TokArt.Wort) break;
            // [[ … ]]: Operatoren dazwischen als Wörter lesen
            if (e.Woerter.Count == 0 && t.Wort!.Roh == "[[")
            {
                Naechstes();
                e.Woerter.Add(t.Wort);
                while (true)
                {
                    var x = Naechstes();
                    if (x.Art == TokArt.Ende) throw new UnvollstaendigException();
                    if (x.Art == TokArt.Wort) { e.Woerter.Add(x.Wort!); if (x.Wort!.Roh == "]]") break; continue; }
                    if (x.Op == "\n") throw new SyntaxFehler("Syntaxfehler: „]]“ fehlt");
                    e.Woerter.Add(Wort.Literal(x.Op));
                }
                continue;
            }
            Naechstes();
            var w = t.Wort!;
            if (zuweisungMoeglich && w.Teile.Count > 0 && w.Teile[0] is TextTeil { Q: Quote.Keine } erst)
            {
                int gl = erst.Text.IndexOf('=');
                if (gl > 0)
                {
                    bool anh = erst.Text[gl - 1] == '+';
                    var name = erst.Text[..(anh ? gl - 1 : gl)];
                    if (IstName(name))
                    {
                        var wert = new Wort();
                        var rest = erst.Text[(gl + 1)..];
                        if (rest.Length > 0) wert.Teile.Add(new TextTeil(rest, Quote.Keine));
                        wert.Teile.AddRange(w.Teile.Skip(1));
                        e.Zuweisungen.Add((name, wert, anh));
                        continue;
                    }
                }
            }
            // name() { … }
            if (e.Woerter.Count == 0 && e.Zuweisungen.Count == 0 && w.Roh is { } fn && IstName(fn) && Spaehen() is { Art: TokArt.Op, Op: "(" })
            {
                Naechstes();
                var z = Naechstes();
                if (z.Op != ")") throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{z}“");
                return FunktionLesen(fn);
            }
            zuweisungMoeglich = false;
            e.Woerter.Add(w);
        }
        if (e.Woerter.Count == 0 && e.Zuweisungen.Count == 0 && e.Umleitungen.Count == 0)
        {
            var t = Spaehen();
            if (t.Art == TokArt.Ende) throw new UnvollstaendigException();
            throw new SyntaxFehler($"Syntaxfehler beim unerwarteten Symbol „{(t.Op == "\n" ? "Zeilenumbruch" : t.ToString())}“");
        }
        return e;
    }
}
