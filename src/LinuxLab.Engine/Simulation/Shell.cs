using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public interface ISenke { void Schreiben(string text); }

public sealed class Puffer : ISenke
{
    public StringBuilder Text { get; } = new();
    public void Schreiben(string text) { if (Text.Length < 400_000) Text.Append(text); }
    public override string ToString() => Text.ToString();
}

/// <summary>Ausgabe fürs Terminal: merkt sich, ob ein Stück Fehlerausgabe war (rot anzeigen).</summary>
public sealed class TerminalSenke
{
    public List<(string Text, bool Fehler)> Stuecke { get; } = new();
    public ISenke Normal => new Kanal(this, false);
    public ISenke Fehler => new Kanal(this, true);
    sealed class Kanal : ISenke
    {
        readonly TerminalSenke t; readonly bool f;
        public Kanal(TerminalSenke t, bool f) { this.t = t; this.f = f; }
        public void Schreiben(string text)
        {
            if (text.Length == 0) return;
            if (t.Stuecke.Sum(x => x.Text.Length) > 400_000) return;
            if (t.Stuecke.Count > 0 && t.Stuecke[^1].Fehler == f) t.Stuecke[^1] = (t.Stuecke[^1].Text + text, f);
            else t.Stuecke.Add((text, f));
        }
    }
    public string NurNormal => string.Concat(Stuecke.Where(s => !s.Fehler).Select(s => s.Text));
    public string Alles => string.Concat(Stuecke.Select(s => s.Text));
}

public sealed class Aufruf
{
    public Shell Sh { get; init; } = null!;
    public string Name { get; init; } = "";
    public List<string> Args { get; init; } = new();
    public string Stdin { get; init; } = "";
    public bool StdinVorhanden { get; init; }
    public ISenke Aus { get; init; } = null!;
    public ISenke Err { get; init; } = null!;
    public Maschine M => Sh.M;
    public Benutzerkontext Wer => Sh.Wer;
    public void Zeile(string s) => Aus.Schreiben(s + "\n");
    public void Text(string s) => Aus.Schreiben(s);
    public int Fehler(string meldung, int code = 1) { Err.Schreiben(Name + ": " + meldung + "\n"); return code; }
    public string Pfad(string p) => Sh.Absolut(p);
}

sealed class ExitSignal : Exception { public int Code; public ExitSignal(int c) { Code = c; } }
sealed class ReturnSignal : Exception { public int Code; public ReturnSignal(int c) { Code = c; } }
sealed class SchleifenSignal : Exception { public bool Weiter; public int Ebenen; public SchleifenSignal(bool w, int e) { Weiter = w; Ebenen = e; } }
public sealed class AbbruchException : Exception { public AbbruchException(string m) : base(m) { } }

public enum Wunsch { Keiner, Editor, Beenden, Leeren, NeueSitzung }

/// <summary>Ein Wunsch an das Terminal nach einem Befehl (Editor öffnen, Sitzung wechseln …).</summary>
public sealed class Terminalwunsch
{
    public Wunsch Art { get; init; }
    public string Pfad { get; init; } = "";
    public string Inhalt { get; init; } = "";
    public string Titel { get; init; } = "";
    public Shell? Sitzung { get; init; }
    /// <summary>Bei crontab -e: nach dem Speichern als Crontab installieren.</summary>
    public string Zweck { get; init; } = "";
}

/// <summary>Die simulierte Bash. Führt geparste Befehle gegen eine <see cref="Maschine"/> aus.</summary>
public sealed partial class Shell
{
    public Maschine M { get; }
    public Benutzerkontext Wer { get; private set; }
    public string Cwd { get; set; }
    public string AlterCwd { get; set; }
    public Dictionary<string, string> Vars { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Exportiert { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Befehl> Funktionen { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Aliase { get; } = new(StringComparer.Ordinal);
    public List<string> Positionen { get; set; } = new();
    public string Skriptname { get; set; } = "bash";
    public int Status { get; set; }
    public int Umask { get; set; } = 0b000_000_010;
    public List<string> Historie { get; } = new();
    public Terminalwunsch? Wunsch { get; set; }
    public Shell? Elternsitzung { get; set; }
    int schritte;
    int tiefe;
    int zufall = 4242;
    public const int MaxSchritte = 20000;

    public Shell(Maschine m, Benutzerkontext wer, string? cwd = null)
    {
        M = m; Wer = wer;
        Cwd = cwd ?? wer.Home;
        AlterCwd = Cwd;
        Vars["HOME"] = wer.Home; Vars["USER"] = wer.Name; Vars["LOGNAME"] = wer.Name; Vars["SHELL"] = "/bin/bash";
        Vars["PATH"] = wer.IstRoot ? "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin" : "/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:/usr/games";
        Vars["LANG"] = "de_DE.UTF-8"; Vars["TERM"] = "xterm-256color"; Vars["IFS"] = " \t\n";
        foreach (var v in new[] { "HOME", "USER", "LOGNAME", "SHELL", "PATH", "LANG", "TERM" }) Exportiert.Add(v);
        if (!wer.IstRoot) { Aliase["ll"] = "ls -alF"; Aliase["la"] = "ls -A"; }
        Aliase["grep"] = "grep --color=auto";
    }

    /// <summary>Unter-Shell (Skript, sudo, Klammern): erbt Umgebung, eigene Variablen.</summary>
    public Shell Kind(Benutzerkontext? wer = null, bool alles = false)
    {
        var k = new Shell(M, wer ?? Wer, Cwd) { Umask = Umask, schritte = schritte, tiefe = tiefe + 1, Elternsitzung = Elternsitzung };
        foreach (var e in Exportiert) if (Vars.TryGetValue(e, out var w)) { k.Vars[e] = w; k.Exportiert.Add(e); }
        if (wer is not null && wer.Name != Wer.Name)
        {
            k.Vars["USER"] = wer.Name; k.Vars["LOGNAME"] = wer.Name;
            if (wer.IstRoot) k.Vars["HOME"] = Vars.GetValueOrDefault("HOME", Wer.Home);
        }
        if (alles)
        {
            foreach (var (n, w) in Vars) k.Vars[n] = w;
            foreach (var (n, f) in Funktionen) k.Funktionen[n] = f;
            foreach (var (n, a) in Aliase) k.Aliase[n] = a;
            k.Positionen = new List<string>(Positionen);
            k.Status = Status;
        }
        if (tiefe > 40) throw new AbbruchException("Zu tiefe Verschachtelung (Simulation abgebrochen).");
        return k;
    }

    public string Prompt()
    {
        string pfad = Cwd == Wer.Home ? "~" : Cwd.StartsWith(Wer.Home + "/", StringComparison.Ordinal) ? "~" + Cwd[Wer.Home.Length..] : Cwd;
        return $"{Wer.Name}@{M.Hostname}:{pfad}{(Wer.IstRoot ? "#" : "$")} ";
    }

    public string Absolut(string p)
    {
        if (p == "~" || p.StartsWith("~/", StringComparison.Ordinal)) p = Vars.GetValueOrDefault("HOME", Wer.Home) + p[1..];
        return Dateisystem.Normalisieren(p, Cwd);
    }

    // ------------------------------------------------------------ Ausführen

    /// <summary>Führt eine (ggf. mehrzeilige) Eingabe aus. Fehler im Parser landen als Meldung in err.</summary>
    public int Ausfuehren(string quelle, ISenke aus, ISenke err, string stdin = "")
    {
        Liste l;
        try { l = Parser.Parsen(quelle); }
        catch (SyntaxFehler e) { err.Schreiben("bash: " + e.Message + "\n"); Status = 2; return 2; }
        try { return ListeAusfuehren(l, aus, err, stdin); }
        catch (AbbruchException e) { err.Schreiben("bash: " + e.Message + "\n"); Status = 130; return 130; }
    }

    public void Schritt2() => Schritt();
    void Schritt()
    {
        if (++schritte > MaxSchritte) throw new AbbruchException("Abgebrochen: Die Befehle laufen zu lange (vermutlich eine Endlosschleife).");
    }

    public int ListeAusfuehren(Liste l, ISenke aus, ISenke err, string stdin)
    {
        int st = Status;
        foreach (var e in l.Eintraege) st = e.Hintergrund ? HintergrundStarten(e, aus, err, stdin) : UndOderAusfuehren(e, aus, err, stdin);
        return st;
    }

    public string LetzterHintergrund { get; set; } = "";
    static readonly HashSet<string> LangLaufend = new() { "sleep", "yes", "tail", "ping", "top", "python3", "bash", "sh", "watch", "less", "nano", "vim" };

    /// <summary>befehl &amp;: Läuft im Hintergrund weiter (als Job mit eigener PID).</summary>
    int HintergrundStarten(UndOder u, ISenke aus, ISenke err, string stdin)
    {
        var w = u.Teile[0].Befehle[0] is EinfacherBefehl eb ? eb.Woerter.Select(x => x.Anzeige()).ToList() : new List<string>();
        if (w.Count > 1 && w[0] == "nohup") w.RemoveAt(0);
        string name = w.Count > 0 ? w[0].Split('/').Last() : "";
        bool bleibt = LangLaufend.Contains(name) || name.EndsWith(".sh");
        if (name == "ping" && w.Contains("-c")) bleibt = false;
        if (name == "tail" && !w.Contains("-f")) bleibt = false;
        int nr = M.Prozesse.Where(p => p.Job > 0 && p.Benutzer == Wer.Name).Select(p => p.Job).DefaultIfEmpty(0).Max() + 1;
        var proz = M.ProzessStarten(Wer.Name, string.Join(' ', w), 0.0, 0.1, "pts/0");
        proz.Job = nr;
        LetzterHintergrund = proz.Pid.ToString();
        err.Schreiben($"[{nr}] {proz.Pid}\n");
        if (!bleibt) { M.Prozesse.Remove(proz); return UndOderAusfuehren(u, aus, err, stdin); }
        Status = 0;
        return 0;
    }

    int UndOderAusfuehren(UndOder u, ISenke aus, ISenke err, string stdin)
    {
        int st = PipelineAusfuehren(u.Teile[0], aus, err, stdin);
        for (int k = 0; k < u.Ops.Count; k++)
        {
            if (u.Ops[k] == "&&" && st != 0) continue;
            if (u.Ops[k] == "||" && st == 0) continue;
            st = PipelineAusfuehren(u.Teile[k + 1], aus, err, stdin);
        }
        return st;
    }

    int PipelineAusfuehren(Pipeline p, ISenke aus, ISenke err, string stdin)
    {
        Schritt();
        int st = 0;
        string eingabe = stdin;
        bool eingabeDa = false;
        for (int k = 0; k < p.Befehle.Count; k++)
        {
            bool letzter = k == p.Befehle.Count - 1;
            var puffer = letzter ? null : new Puffer();
            st = BefehlAusfuehren(p.Befehle[k], letzter ? aus : puffer!, err, eingabe, eingabeDa || k > 0);
            if (!letzter) { eingabe = puffer!.ToString(); eingabeDa = true; }
        }
        if (p.Negiert) st = st == 0 ? 1 : 0;
        Status = st;
        return st;
    }

    int BefehlAusfuehren(Befehl b, ISenke aus, ISenke err, string stdin, bool stdinDa)
    {
        // Umleitungen vorbereiten
        ISenke o = aus, e = err;
        var schreiben = new List<(string pfad, Puffer puf, bool anh)>();
        foreach (var u in b.Umleitungen)
        {
            switch (u.Op)
            {
                case "2>&1": e = o; continue;
                case ">&2": case "1>&2": o = e; continue;
                case "<<": case "<<-":
                    stdin = u.Doc!.Woertlich ? u.Doc.Inhalt : InDoppeltErsetzen(u.Doc.Inhalt, err);
                    stdinDa = true; continue;
                case "<<<":
                    stdin = string.Join(' ', WortExpandieren(u.Ziel!, err)) + "\n"; stdinDa = true; continue;
            }
            var ziele = WortExpandieren(u.Ziel!, err);
            if (ziele.Count != 1) { err.Schreiben($"bash: {u.Ziel!.Anzeige()}: Mehrdeutige Umlenkung\n"); Status = 1; return 1; }
            var ziel = ziele[0];
            if (u.Op == "<")
            {
                try
                {
                    var k = M.Fs.Finden(Absolut(ziel), true, Wer) ?? throw DateiFehler.NichtGefunden();
                    if (k.IstVerzeichnis) throw DateiFehler.IstVerzeichnis();
                    if (!Dateisystem.Darf(k, Wer, Zugriff.Lesen)) throw DateiFehler.KeineBerechtigung();
                    stdin = k.Inhalt; stdinDa = true;
                }
                catch (DateiFehler f) { err.Schreiben($"bash: {ziel}: {f.Message}\n"); Status = 1; return 1; }
                continue;
            }
            if (ziel == "/dev/null") { var nichts = new Puffer(); if (u.Op is ">" or ">>") o = nichts; else if (u.Op is "2>" or "2>>") e = nichts; else { o = nichts; e = nichts; } continue; }
            if (ziel is "/dev/stderr") { if (u.Op is ">" or ">>") o = e; continue; }
            if (ziel is "/dev/stdout") { if (u.Op is "2>" or "2>>") e = o; continue; }
            // Datei sofort anlegen bzw. leeren (wie die echte Shell), dann am Ende schreiben
            bool anh = u.Op is ">>" or "2>>" or "&>>";
            try
            {
                var pfad = Absolut(ziel);
                M.Fs.DateiSchreiben(pfad, "", Wer, anhaengen: true, Umask);
                if (!anh) M.Fs.DateiSchreiben(pfad, "", Wer, false, Umask);
                var puf = new Puffer();
                schreiben.Add((pfad, puf, true));
                if (u.Op is ">" or ">>") o = puf; else if (u.Op is "2>" or "2>>") e = puf; else { o = puf; e = puf; }
            }
            catch (DateiFehler f) { err.Schreiben($"bash: {ziel}: {f.Message}\n"); Status = 1; return 1; }
        }
        int st;
        try
        {
            st = b switch
            {
                EinfacherBefehl eb => EinfachAusfuehren(eb, o, e, stdin, stdinDa),
                WennBefehl w => WennAusfuehren(w, o, e, stdin),
                FuerBefehl f => FuerAusfuehren(f, o, e, stdin),
                SolangeBefehl s => SolangeAusfuehren(s, o, e, stdin),
                FallBefehl c => FallAusfuehren(c, o, e, stdin),
                GruppenBefehl g => g.Unterschale ? Kind(alles: true).ListeAusfuehren(g.Inhalt, o, e, stdin) : ListeAusfuehren(g.Inhalt, o, e, stdin),
                FunktionsDefinition fd => FunktionDefinieren(fd),
                _ => 0,
            };
        }
        finally
        {
            foreach (var (pfad, puf, _) in schreiben)
            {
                try { M.Fs.DateiSchreiben(pfad, puf.ToString(), Wer, anhaengen: true, Umask); }
                catch (DateiFehler) { }
            }
        }
        Status = st;
        return st;
    }

    int FunktionDefinieren(FunktionsDefinition fd) { Funktionen[fd.Name] = fd.Rumpf; return 0; }

    int WennAusfuehren(WennBefehl w, ISenke o, ISenke e, string stdin)
    {
        foreach (var (bed, rumpf) in w.Zweige)
        {
            if (ListeAusfuehren(bed, o, e, stdin) == 0) return ListeAusfuehren(rumpf, o, e, stdin);
        }
        return w.Sonst is null ? 0 : ListeAusfuehren(w.Sonst, o, e, stdin);
    }

    int FuerAusfuehren(FuerBefehl f, ISenke o, ISenke e, string stdin)
    {
        var werte = f.Werte is null ? new List<string>(Positionen) : f.Werte.SelectMany(w => WortExpandieren(w, e)).ToList();
        int st = 0;
        foreach (var w in werte)
        {
            Schritt();
            Vars[f.Variable] = w;
            try { st = ListeAusfuehren(f.Rumpf, o, e, stdin); }
            catch (SchleifenSignal s)
            {
                if (s.Ebenen > 1) { s.Ebenen--; throw; }
                if (s.Weiter) continue; break;
            }
        }
        return st;
    }

    int SolangeAusfuehren(SolangeBefehl s, ISenke o, ISenke e, string stdin)
    {
        int st = 0;
        // „while read …; done < datei“: die Eingabe wird zeilenweise verbraucht
        var eingabe = new EingabeStrom(stdin);
        while (true)
        {
            Schritt();
            aktuelleEingabe = eingabe;
            int b = ListeAusfuehren(s.Bedingung, o, e, stdin);
            aktuelleEingabe = null;
            if (s.Bis ? b == 0 : b != 0) break;
            try { st = ListeAusfuehren(s.Rumpf, o, e, ""); }
            catch (SchleifenSignal sig)
            {
                if (sig.Ebenen > 1) { sig.Ebenen--; throw; }
                if (sig.Weiter) continue; break;
            }
        }
        return st;
    }

    internal sealed class EingabeStrom
    {
        readonly string[] zeilen; int pos;
        public EingabeStrom(string text)
        {
            zeilen = text.Length == 0 ? Array.Empty<string>() : text.TrimEnd('\n').Split('\n');
            if (text.Length > 0 && text == "\n") zeilen = new[] { "" };
        }
        public string? Naechste() => pos < zeilen.Length ? zeilen[pos++] : null;
    }
    internal EingabeStrom? aktuelleEingabe;

    int FallAusfuehren(FallBefehl c, ISenke o, ISenke e, string stdin)
    {
        var wert = string.Join(' ', WortExpandieren(c.Wert, e));
        foreach (var (muster, rumpf) in c.Faelle)
        {
            foreach (var m in muster)
            {
                var mu = MusterText(m, e);
                if (Glob.Passt(mu, wert)) return ListeAusfuehren(rumpf, o, e, stdin);
            }
        }
        return 0;
    }

    int EinfachAusfuehren(EinfacherBefehl b, ISenke o, ISenke e, string stdin, bool stdinDa)
    {
        var args = new List<string>();
        letzteBefehlsersetzung = null;
        // Alias (nur das erste Wort, nur ungequotet)
        var woerter = b.Woerter;
        if (woerter.Count > 0 && woerter[0].Roh is { } ersterRoh && Aliase.TryGetValue(ersterRoh, out var alias) && !ersterRoh.Contains('/'))
        {
            try
            {
                var al = Parser.Parsen(alias + " ");
                if (al.Eintraege.Count == 1 && al.Eintraege[0].Teile.Count == 1 && al.Eintraege[0].Teile[0].Befehle[0] is EinfacherBefehl ab)
                    woerter = ab.Woerter.Concat(woerter.Skip(1)).ToList();
            }
            catch (Exception) { }
        }
        foreach (var w in woerter) args.AddRange(WortExpandieren(w, e));
        if (args.Count == 0)
        {
            foreach (var (n, wert, anh) in b.Zuweisungen)
            {
                if (n is "UID" or "EUID") { e.Schreiben($"bash: {n}: Schreibgeschützte Variable.\n"); return 1; }
                var v = TildeInZuweisung(string.Join(' ', WortExpandieren(wert, e, teilen: false)), wert);
                Vars[n] = anh ? Vars.GetValueOrDefault(n, "") + v : v;
                if (n == "PWD" ) Cwd = Absolut(v);
            }
            return letzteBefehlsersetzung ?? 0;
        }
        Dictionary<string, string?>? sicherung = null;
        if (b.Zuweisungen.Count > 0)
        {
            sicherung = new();
            foreach (var (n, wert, _) in b.Zuweisungen)
            {
                sicherung[n] = Vars.TryGetValue(n, out var alt) ? alt : null;
                Vars[n] = string.Join(' ', WortExpandieren(wert, e, teilen: false));
            }
        }
        try { return Starten(args, o, e, stdin, stdinDa, b.Zuweisungen.Select(z => z.Name).ToList()); }
        finally
        {
            if (sicherung is not null)
                foreach (var (n, alt) in sicherung) { if (alt is null) Vars.Remove(n); else Vars[n] = alt; }
        }
    }

    int? letzteBefehlsersetzung;

    /// <summary>Startet ein Programm, eine Funktion oder ein eingebautes Kommando.</summary>
    public int Starten(List<string> args, ISenke o, ISenke e, string stdin, bool stdinDa, List<string>? temporaerExportiert = null)
    {
        Schritt();
        var name = args[0];
        var aufruf = new Aufruf { Sh = this, Name = name, Args = args.Skip(1).ToList(), Stdin = stdin, StdinVorhanden = stdinDa, Aus = o, Err = e };
        if (Funktionen.TryGetValue(name, out var fn))
        {
            var altePos = Positionen;
            Positionen = args.Skip(1).ToList();
            try { return BefehlAusfuehren(fn, o, e, stdin, stdinDa); }
            catch (ReturnSignal r) { return r.Code; }
            finally { Positionen = altePos; }
        }
        if (Eingebaut.TryGetValue(name, out var eb)) return eb(aufruf);
        if (name.Contains('/')) return DateiStarten(Absolut(name), aufruf, name);
        // PATH durchsuchen
        foreach (var dir in Vars.GetValueOrDefault("PATH", "").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var kandidat = Dateisystem.Normalisieren(name, dir);
            Knoten? k;
            try { k = M.Fs.Finden(kandidat, true, null); } catch (DateiFehler) { continue; }
            if (k is null || !k.IstDatei || (k.Modus & 0b001_001_001) == 0) continue;
            return DateiStarten(kandidat, aufruf, name);
        }
        if (Pakete.ProgrammAusPaket(name) is { } paket)
        {
            e.Schreiben($"Befehl '{name}' nicht gefunden, kann aber installiert werden mit:\nsudo apt install {paket}\n");
            return 127;
        }
        e.Schreiben($"{name}: Befehl nicht gefunden\n");
        return 127;
    }

    public const string ProgrammKennung = "\u0001ELF ";

    int DateiStarten(string pfad, Aufruf a, string anzeigename)
    {
        Knoten? k;
        try { k = M.Fs.Finden(pfad, true, Wer); }
        catch (DateiFehler f) { a.Err.Schreiben($"bash: {anzeigename}: {f.Message}\n"); return 126; }
        if (k is null) { a.Err.Schreiben($"bash: {anzeigename}: Datei oder Verzeichnis nicht gefunden\n"); return 127; }
        if (k.IstVerzeichnis) { a.Err.Schreiben($"bash: {anzeigename}: Ist ein Verzeichnis\n"); return 126; }
        if (!Dateisystem.Darf(k, Wer, Zugriff.Ausfuehren)) { a.Err.Schreiben($"bash: {anzeigename}: Keine Berechtigung\n"); return 126; }
        if (k.Inhalt.StartsWith(ProgrammKennung, StringComparison.Ordinal))
        {
            var prog = k.Inhalt[ProgrammKennung.Length..].Trim();
            if (Programme.TryGetValue(prog, out var p))
            {
                // Programme mit Setuid-Bit (z. B. passwd) laufen als Besitzer
                return p(new Aufruf { Sh = this, Name = Path.GetFileName(anzeigename), Args = a.Args, Stdin = a.Stdin, StdinVorhanden = a.StdinVorhanden, Aus = a.Aus, Err = a.Err });
            }
            a.Err.Schreiben($"bash: {anzeigename}: Programm kann in der Simulation nicht ausgeführt werden\n");
            return 126;
        }
        if (!Dateisystem.Darf(k, Wer, Zugriff.Lesen)) { a.Err.Schreiben($"bash: {anzeigename}: Keine Berechtigung\n"); return 126; }
        return SkriptAusfuehren(k.Inhalt, anzeigename, a.Args, a.Aus, a.Err, a.Stdin);
    }

    /// <summary>In Zuweisungen ersetzt bash ~ auch nach einem Doppelpunkt (PATH=$PATH:~/bin).</summary>
    public string TildeInZuweisung(string v, Wort? roh = null)
    {
        if (roh is not null && roh.Anzeige().IndexOfAny(new[] { '\'', '"' }) >= 0) return v;
        var home = Vars.GetValueOrDefault("HOME", Wer.Home);
        v = Regex.Replace(v, @"(?<=(^|:))~(?=(/|:|$))", home);
        return v;
    }

    public int SkriptAusfuehren(string inhalt, string name, List<string> args, ISenke o, ISenke e, string stdin)
    {
        var kind = Kind();
        kind.Skriptname = name;
        kind.Positionen = args;
        try { return kind.Ausfuehren(inhalt, o, e, stdin); }
        catch (ExitSignal x) { return x.Code; }
        catch (ReturnSignal r) { return r.Code; }
        catch (SchleifenSignal) { return 0; }
        finally { schritte = kind.schritte; }
    }

    // ------------------------------------------------------------ Expansion

    sealed record Stueck(string Text, bool Gequotet, bool Teilbar, bool FeldEnde = false);

    public List<string> WortExpandieren(Wort w, ISenke err, bool teilen = true)
    {
        // Klammer-Expansion {a,b} und {1..5} nur bei einfachen, ungequoteten Wörtern
        if (teilen && w.Teile.All(t => t is TextTeil { Q: Quote.Keine }) && w.Teile.Count > 0)
        {
            var text = string.Concat(w.Teile.Cast<TextTeil>().Select(t => t.Text));
            if (text.Contains('{') && text.Contains('}'))
            {
                var erg = new List<string>();
                foreach (var x in Klammern.Expandieren(text))
                {
                    var nw = new Wort(); nw.Teile.Add(new TextTeil(x, Quote.Keine));
                    erg.AddRange(WortExpandierenOhneKlammern(nw, err, teilen));
                }
                return erg;
            }
        }
        return WortExpandierenOhneKlammern(w, err, teilen);
    }

    List<string> WortExpandierenOhneKlammern(Wort w, ISenke err, bool teilen)
    {
        var stuecke = new List<Stueck>();
        for (int k = 0; k < w.Teile.Count; k++)
        {
            var t = w.Teile[k];
            switch (t)
            {
                case TextTeil x:
                    var text = x.Text;
                    if (k == 0 && x.Q == Quote.Keine && (text == "~" || text.StartsWith("~/", StringComparison.Ordinal)))
                    {
                        stuecke.Add(new Stueck(Vars.GetValueOrDefault("HOME", Wer.Home), true, false));
                        text = text[1..];
                    }
                    else if (k == 0 && x.Q == Quote.Keine && text.StartsWith('~') && Regex.Match(text, @"^~([a-z_][a-z0-9_-]*)(/.*)?$") is { Success: true } mm && M.Benutzer(mm.Groups[1].Value) is { } bk)
                    {
                        stuecke.Add(new Stueck(bk.Home, true, false));
                        text = mm.Groups[2].Value;
                    }
                    stuecke.Add(new Stueck(text, x.Q != Quote.Keine, false));
                    break;
                case VarTeil v:
                    if ((v.Name == "@" || v.Name == "*") && v.InDoppelt && v.Name == "@")
                    {
                        for (int p = 0; p < Positionen.Count; p++)
                        {
                            stuecke.Add(new Stueck(Positionen[p], true, false));
                            if (p < Positionen.Count - 1) stuecke.Add(new Stueck("", true, false, FeldEnde: true));
                        }
                        if (Positionen.Count == 0) stuecke.Add(new Stueck("", true, false, FeldEnde: true));
                        break;
                    }
                    stuecke.Add(new Stueck(VariableLesen(v, err), v.InDoppelt, !v.InDoppelt));
                    break;
                case BefehlTeil b:
                    stuecke.Add(new Stueck(Befehlsersetzung(b.Quelle, err), b.InDoppelt, !b.InDoppelt));
                    break;
                case RechenTeil r:
                    long wert;
                    try { wert = Rechnen.Auswerten(InDoppeltErsetzen(r.Ausdruck, err), this); }
                    catch (Exception ex) when (ex is FormatException or DivideByZeroException or InvalidOperationException)
                    { err.Schreiben($"bash: {r.Ausdruck}: {(ex is DivideByZeroException ? "Division durch 0" : "Syntaxfehler im Ausdruck")}\n"); wert = 0; }
                    stuecke.Add(new Stueck(wert.ToString(), r.InDoppelt, !r.InDoppelt));
                    break;
            }
        }
        // Felder bilden
        var felder = new List<List<Stueck>>();
        var aktuell = new List<Stueck>();
        bool hatInhalt = false;
        string ifs = Vars.GetValueOrDefault("IFS", " \t\n");
        foreach (var s in stuecke)
        {
            if (s.FeldEnde) { felder.Add(aktuell); aktuell = new(); hatInhalt = false; continue; }
            if (s.Teilbar && teilen)
            {
                var teile = s.Text.Split(ifs.ToCharArray());
                for (int p = 0; p < teile.Length; p++)
                {
                    if (p > 0 && (hatInhalt || aktuell.Count > 0)) { if (hatInhalt) felder.Add(aktuell); aktuell = new(); hatInhalt = false; }
                    if (teile[p].Length > 0) { aktuell.Add(s with { Text = teile[p] }); hatInhalt = true; }
                }
            }
            else
            {
                aktuell.Add(s);
                if (s.Gequotet || s.Text.Length > 0) hatInhalt = true;
            }
        }
        if (hatInhalt) felder.Add(aktuell);
        var ergebnis = new List<string>();
        foreach (var f in felder)
        {
            var roh = string.Concat(f.Select(x => x.Text));
            bool globbar = teilen && f.Any(x => !x.Gequotet && x.Text.IndexOfAny(new[] { '*', '?', '[' }) >= 0);
            if (globbar)
            {
                var muster = string.Concat(f.Select(x => x.Gequotet ? Glob.Escapen(x.Text) : x.Text));
                var treffer = Glob.Dateien(this, muster);
                if (treffer.Count > 0) { ergebnis.AddRange(treffer); continue; }
            }
            ergebnis.Add(roh);
        }
        return ergebnis;
    }

    /// <summary>Muster für case/[[ == ]]: gequotete Teile wörtlich.</summary>
    public string MusterText(Wort w, ISenke err)
    {
        var sb = new StringBuilder();
        foreach (var t in w.Teile)
        {
            switch (t)
            {
                case TextTeil x: sb.Append(x.Q == Quote.Keine ? x.Text : Glob.Escapen(x.Text)); break;
                case VarTeil v: sb.Append(v.InDoppelt ? Glob.Escapen(VariableLesen(v, err)) : VariableLesen(v, err)); break;
                case BefehlTeil b: sb.Append(Befehlsersetzung(b.Quelle, err)); break;
                case RechenTeil r: sb.Append(Rechnen.Auswerten(r.Ausdruck, this)); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Ersetzt $VAR, ${…}, $(…) und $((…)) in einem Text wie in doppelten Anführungszeichen (Heredoc).</summary>
    public string InDoppeltErsetzen(string text, ISenke err)
    {
        if (!text.Contains('$') && !text.Contains('`')) return text;
        try
        {
            var w = Parser.Parsen("echo -n \"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\\\\$", "\\$") + "\"");
            if (w.Eintraege[0].Teile[0].Befehle[0] is EinfacherBefehl eb)
                return string.Join(' ', WortExpandieren(eb.Woerter[2], err, teilen: false));
        }
        catch (Exception ex) when (ex is SyntaxFehler or UnvollstaendigException) { }
        return text;
    }

    string Befehlsersetzung(string quelle, ISenke err)
    {
        var puf = new Puffer();
        var kind = Kind(alles: true);
        try { kind.Ausfuehren(quelle, puf, err); }
        catch (ExitSignal) { }
        catch (SchleifenSignal) { }
        schritte = kind.schritte;
        letzteBefehlsersetzung = kind.Status;
        Status = kind.Status;
        return puf.ToString().TrimEnd('\n');
    }

    public string VariableLesen(VarTeil v, ISenke err)
    {
        string? wert = v.Name switch
        {
            "?" => Status.ToString(),
            "!" => LetzterHintergrund,
            "#" => Positionen.Count.ToString(),
            "@" or "*" => string.Join(' ', Positionen),
            "$" => "4711",
            "0" => Skriptname,
            "RANDOM" => (zufall = (zufall * 1103515245 + 12345) & 0x7fff).ToString(),
            "PWD" => Cwd,
            "OLDPWD" => AlterCwd,
            "HOSTNAME" => M.Hostname,
            "UID" => Wer.Uid.ToString(),
            "EUID" => Wer.Uid.ToString(),
            _ when v.Name.Length == 1 && char.IsDigit(v.Name[0]) => int.Parse(v.Name) - 1 < Positionen.Count ? Positionen[int.Parse(v.Name) - 1] : null,
            _ => Vars.TryGetValue(v.Name, out var w) ? w : null,
        };
        if (v.Name.Length > 1 && v.Name.All(char.IsDigit)) wert = int.Parse(v.Name) - 1 < Positionen.Count ? Positionen[int.Parse(v.Name) - 1] : null;
        switch (v.Op)
        {
            case "#": return (wert ?? "").Length.ToString();
            case ":-": return string.IsNullOrEmpty(wert) ? InDoppeltErsetzen(v.Arg, err) : wert;
            case "-": return wert ?? InDoppeltErsetzen(v.Arg, err);
            case ":=": if (string.IsNullOrEmpty(wert)) { wert = InDoppeltErsetzen(v.Arg, err); Vars[v.Name] = wert; } return wert;
            case "=": if (wert is null) { wert = InDoppeltErsetzen(v.Arg, err); Vars[v.Name] = wert; } return wert;
            case ":+": return string.IsNullOrEmpty(wert) ? "" : InDoppeltErsetzen(v.Arg, err);
            case "+": return wert is null ? "" : InDoppeltErsetzen(v.Arg, err);
        }
        return wert ?? "";
    }

    public string? Variable(string name) => name switch
    {
        "PWD" => Cwd,
        "HOSTNAME" => M.Hostname,
        "UID" => Wer.Uid.ToString(),
        _ => Vars.TryGetValue(name, out var w) ? w : null,
    };
}

/// <summary>Klammer-Expansion wie in Bash: {a,b,c} und {1..5}.</summary>
public static class Klammern
{
    public static List<string> Expandieren(string s)
    {
        int start = -1, tiefe = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '{') { if (tiefe == 0) start = i; tiefe++; }
            else if (s[i] == '}' && tiefe > 0)
            {
                tiefe--;
                if (tiefe == 0)
                {
                    var innen = s[(start + 1)..i];
                    var vor = s[..start]; var nach = s[(i + 1)..];
                    var m = Regex.Match(innen, @"^(-?\d+)\.\.(-?\d+)$");
                    List<string>? werte = null;
                    if (m.Success)
                    {
                        int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                        if (Math.Abs(b - a) <= 1000)
                        {
                            werte = new();
                            int schritt = a <= b ? 1 : -1;
                            int breite = m.Groups[1].Value.StartsWith('0') && m.Groups[1].Value.Length > 1 ? m.Groups[1].Value.Length : 0;
                            for (int x = a; ; x += schritt) { werte.Add(breite > 0 ? x.ToString().PadLeft(breite, '0') : x.ToString()); if (x == b) break; }
                        }
                    }
                    else if (Regex.Match(innen, @"^([a-zA-Z])\.\.([a-zA-Z])$") is { Success: true } mb)
                    {
                        werte = new();
                        char a = mb.Groups[1].Value[0], b = mb.Groups[2].Value[0];
                        int schritt = a <= b ? 1 : -1;
                        for (char x = a; ; x = (char)(x + schritt)) { werte.Add(x.ToString()); if (x == b) break; }
                    }
                    else
                    {
                        var teile = TeileOberste(innen);
                        if (teile.Count > 1) werte = teile;
                    }
                    if (werte is null) continue;
                    var erg = new List<string>();
                    foreach (var w in werte)
                        foreach (var x in Expandieren(vor + w + nach)) erg.Add(x);
                    return erg;
                }
            }
        }
        return new List<string> { s };
    }

    static List<string> TeileOberste(string s)
    {
        var l = new List<string>(); int tiefe = 0; var sb = new StringBuilder();
        foreach (var c in s)
        {
            if (c == '{') tiefe++;
            if (c == '}') tiefe--;
            if (c == ',' && tiefe == 0) { l.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        l.Add(sb.ToString());
        return l;
    }
}
