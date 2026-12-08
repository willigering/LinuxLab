using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public sealed partial class Shell
{
    public static readonly Dictionary<string, Func<Aufruf, int>> Eingebaut = new(StringComparer.Ordinal)
    {
        ["cd"] = Cd, ["pwd"] = Pwd, ["echo"] = Echo, ["printf"] = Printf, ["export"] = Export, ["unset"] = Unset,
        ["alias"] = Alias, ["unalias"] = Unalias, ["source"] = Source, ["."] = Source, ["exit"] = Exit, ["logout"] = Exit,
        ["return"] = Return, ["break"] = a => Schleife(a, false), ["continue"] = a => Schleife(a, true),
        ["read"] = Read, ["test"] = a => Test.Ausfuehren(a, a.Args), ["["] = TestKlammer, ["[["] = TestDoppelt,
        ["true"] = _ => 0, [":"] = _ => 0, ["false"] = _ => 1, ["type"] = Type, ["history"] = History, ["clear"] = Clear,
        ["shift"] = Shift, ["local"] = Local, ["declare"] = Local, ["umask"] = UmaskB, ["sudo"] = Sudo, ["su"] = Su,
        ["help"] = Hilfe.HelpBefehl, ["set"] = _ => 0, ["exec"] = Exec, ["eval"] = Eval, ["let"] = Let, ["command"] = CommandB,
        ["wait"] = _ => 0, ["jobs"] = BefehleSystem.Jobs, ["fg"] = BefehleSystem.Fg, ["bg"] = BefehleSystem.Fg, ["hash"] = _ => 0,
    };

    static int Cd(Aufruf a)
    {
        var sh = a.Sh;
        var args = a.Args.Where(x => x != "-L" && x != "-P").ToList();
        if (args.Count > 1) return a.Fehler("Zu viele Argumente");
        string ziel = args.Count == 0 ? sh.Vars.GetValueOrDefault("HOME", sh.Wer.Home) : args[0];
        bool zurueck = ziel == "-";
        if (zurueck) ziel = sh.AlterCwd;
        var pfad = sh.Absolut(ziel);
        try
        {
            var k = sh.M.Fs.Finden(pfad, true, sh.Wer) ?? throw DateiFehler.NichtGefunden();
            if (!k.IstVerzeichnis) throw DateiFehler.KeinVerzeichnis();
            if (!Dateisystem.Darf(k, sh.Wer, Zugriff.Ausfuehren)) throw DateiFehler.KeineBerechtigung();
        }
        catch (DateiFehler f) { a.Err.Schreiben($"bash: cd: {ziel}: {f.Message}\n"); return 1; }
        sh.AlterCwd = sh.Cwd;
        sh.Cwd = pfad;
        sh.Vars["OLDPWD"] = sh.AlterCwd;
        if (zurueck) a.Zeile(pfad);
        return 0;
    }

    static int Pwd(Aufruf a)
    {
        if (a.Args.Contains("-P"))
        {
            try { a.Zeile(a.M.Fs.Finden(a.Sh.Cwd, true, null)?.Pfad is { Length: > 0 } p ? p : "/"); }
            catch (DateiFehler) { a.Zeile(a.Sh.Cwd); }
            return 0;
        }
        a.Zeile(a.Sh.Cwd);
        return 0;
    }

    public static string Escapes(string s)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
            char n = s[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case '\\': sb.Append('\\'); break;
                case 'e': sb.Append('\u001b'); break;
                case 'a': break;
                case 'c': return sb.ToString() + "\u0000";
                default: sb.Append('\\').Append(n); break;
            }
        }
        return sb.ToString();
    }

    static int Echo(Aufruf a)
    {
        bool zeilenende = true, esc = false;
        int k = 0;
        while (k < a.Args.Count && Regex.IsMatch(a.Args[k], "^-[neE]+$"))
        {
            if (a.Args[k].Contains('n')) zeilenende = false;
            if (a.Args[k].Contains('e')) esc = true;
            if (a.Args[k].Contains('E')) esc = false;
            k++;
        }
        var text = string.Join(' ', a.Args.Skip(k));
        if (esc) { text = Escapes(text); if (text.EndsWith('\u0000')) { a.Text(text.TrimEnd('\u0000')); return 0; } }
        a.Text(text + (zeilenende ? "\n" : ""));
        return 0;
    }

    static int Printf(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Aufruf: printf [-v var] Format [Argumente]", 2);
        var format = a.Args[0];
        var args = a.Args.Skip(1).ToList();
        int pos = 0;
        var sb = new StringBuilder();
        do
        {
            int vorher = pos;
            var re = new Regex(@"%(-?)(\d*)(?:\.(\d+))?([sdfioxX%c])|\\(.)");
            int last = 0;
            foreach (Match m in re.Matches(format))
            {
                sb.Append(format, last, m.Index - last);
                last = m.Index + m.Length;
                if (m.Groups[5].Success)
                {
                    sb.Append(m.Groups[5].Value switch { "n" => "\n", "t" => "\t", "\\" => "\\", "\"" => "\"", _ => "\\" + m.Groups[5].Value });
                    continue;
                }
                var art = m.Groups[4].Value;
                if (art == "%") { sb.Append('%'); continue; }
                string arg = pos < args.Count ? args[pos++] : "";
                string text = art switch
                {
                    "d" or "i" => long.TryParse(arg, out var l) ? l.ToString() : (arg == "" ? "0" : arg),
                    "f" => double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d.ToString("F" + (m.Groups[3].Success ? m.Groups[3].Value : "6"), CultureInfo.GetCultureInfo("de-DE")) : "0,000000",
                    "x" => long.TryParse(arg, out var x) ? x.ToString("x") : "0",
                    "X" => long.TryParse(arg, out var X) ? X.ToString("X") : "0",
                    "o" => long.TryParse(arg, out var o) ? Convert.ToString(o, 8) : "0",
                    "c" => arg.Length > 0 ? arg[..1] : "",
                    _ => m.Groups[3].Success && int.Parse(m.Groups[3].Value) < arg.Length ? arg[..int.Parse(m.Groups[3].Value)] : arg,
                };
                if (m.Groups[2].Value.Length > 0)
                {
                    int breite = int.Parse(m.Groups[2].Value);
                    text = m.Groups[1].Value == "-" ? text.PadRight(breite) : text.PadLeft(breite);
                }
                sb.Append(text);
            }
            sb.Append(format, last, format.Length - last);
            if (pos == vorher) break;
        } while (pos < args.Count);
        a.Text(sb.ToString());
        return 0;
    }

    static int Export(Aufruf a)
    {
        if (a.Args.Count == 0 || a.Args[0] == "-p")
        {
            foreach (var n in a.Sh.Exportiert.OrderBy(x => x, StringComparer.Ordinal))
                if (a.Sh.Vars.TryGetValue(n, out var w)) a.Zeile($"declare -x {n}=\"{w}\"");
            return 0;
        }
        foreach (var x in a.Args)
        {
            int gl = x.IndexOf('=');
            var name = gl < 0 ? x : x[..gl];
            if (!Parser.IstName(name)) { a.Err.Schreiben($"bash: export: `{x}': Ist kein gültiger Bezeichner.\n"); return 1; }
            if (gl >= 0) a.Sh.Vars[name] = a.Sh.TildeInZuweisung(x[(gl + 1)..]);
            a.Sh.Exportiert.Add(name);
        }
        return 0;
    }

    static int Unset(Aufruf a)
    {
        foreach (var x in a.Args.Where(x => !x.StartsWith('-'))) { a.Sh.Vars.Remove(x); a.Sh.Exportiert.Remove(x); a.Sh.Funktionen.Remove(x); }
        return 0;
    }

    static int Alias(Aufruf a)
    {
        if (a.Args.Count == 0)
        {
            foreach (var (n, w) in a.Sh.Aliase.OrderBy(x => x.Key, StringComparer.Ordinal)) a.Zeile($"alias {n}='{w}'");
            return 0;
        }
        int st = 0;
        foreach (var x in a.Args)
        {
            int gl = x.IndexOf('=');
            if (gl < 0)
            {
                if (a.Sh.Aliase.TryGetValue(x, out var w)) a.Zeile($"alias {x}='{w}'");
                else { a.Err.Schreiben($"bash: alias: {x}: nicht gefunden\n"); st = 1; }
                continue;
            }
            a.Sh.Aliase[x[..gl]] = x[(gl + 1)..];
        }
        return st;
    }

    static int Unalias(Aufruf a)
    {
        foreach (var x in a.Args)
            if (!a.Sh.Aliase.Remove(x)) { a.Err.Schreiben($"bash: unalias: {x}: nicht gefunden\n"); return 1; }
        return 0;
    }

    static int Source(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Dateiname als Argument erforderlich", 2);
        var pfad = a.Pfad(a.Args[0]);
        try
        {
            var k = a.M.Fs.Finden(pfad, true, a.Wer) ?? throw DateiFehler.NichtGefunden();
            if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) throw DateiFehler.KeineBerechtigung();
            var alt = a.Sh.Positionen;
            if (a.Args.Count > 1) a.Sh.Positionen = a.Args.Skip(1).ToList();
            try { return a.Sh.Ausfuehren(k.Inhalt, a.Aus, a.Err, a.Stdin); }
            catch (ReturnSignal r) { return r.Code; }
            finally { a.Sh.Positionen = alt; }
        }
        catch (DateiFehler f) { a.Err.Schreiben($"bash: {a.Args[0]}: {f.Message}\n"); return 1; }
    }

    static int Exit(Aufruf a)
    {
        int code = a.Args.Count > 0 && int.TryParse(a.Args[0], out var c) ? c & 255 : a.Sh.Status;
        throw new ExitSignal(code);
    }

    static int Return(Aufruf a) => throw new ReturnSignal(a.Args.Count > 0 && int.TryParse(a.Args[0], out var c) ? c & 255 : a.Sh.Status);

    static int Schleife(Aufruf a, bool weiter) => throw new SchleifenSignal(weiter, a.Args.Count > 0 && int.TryParse(a.Args[0], out var n) ? Math.Max(1, n) : 1);

    static int Read(Aufruf a)
    {
        var args = new List<string>(a.Args);
        string? prompt = null; bool roh = false;
        for (int k = 0; k < args.Count;)
        {
            if (args[k] == "-p" && k + 1 < args.Count) { prompt = args[k + 1]; args.RemoveRange(k, 2); continue; }
            if (args[k] == "-r") { roh = true; args.RemoveAt(k); continue; }
            if (args[k] is "-s" or "-e") { args.RemoveAt(k); continue; }
            k++;
        }
        _ = roh;
        if (prompt is not null) a.Err.Schreiben(prompt);
        string? zeile;
        if (a.Sh.aktuelleEingabe is not null) zeile = a.Sh.aktuelleEingabe.Naechste();
        else if (a.StdinVorhanden || a.Stdin.Length > 0) zeile = a.Stdin.Length == 0 ? null : a.Stdin.Split('\n')[0];
        else zeile = null;
        if (zeile is null)
        {
            if (!a.StdinVorhanden && a.Sh.aktuelleEingabe is null && a.Stdin.Length == 0 && prompt is not null)
                a.Err.Schreiben("\n(In der Simulation gibt es keine Tastatureingabe für read. Übergib Werte als Argumente oder über eine Pipe.)\n");
            foreach (var n in args) a.Sh.Vars[n] = "";
            return 1;
        }
        if (args.Count == 0) { a.Sh.Vars["REPLY"] = zeile; return 0; }
        var teile = zeile.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        string ifs = a.Sh.Vars.GetValueOrDefault("IFS", " \t\n");
        if (!ifs.Contains(' ') && ifs.Length > 0) teile = zeile.Split(ifs.ToCharArray()).ToList();
        for (int k = 0; k < args.Count; k++)
        {
            if (k == args.Count - 1) a.Sh.Vars[args[k]] = string.Join(ifs.Contains(' ') ? " " : ifs[0].ToString(), teile.Skip(k));
            else a.Sh.Vars[args[k]] = k < teile.Count ? teile[k] : "";
        }
        return 0;
    }

    static int TestKlammer(Aufruf a)
    {
        if (a.Args.Count == 0 || a.Args[^1] != "]") { a.Err.Schreiben("bash: [: Fehlende „]“\n"); return 2; }
        return Test.Ausfuehren(a, a.Args.Take(a.Args.Count - 1).ToList());
    }

    static int TestDoppelt(Aufruf a)
    {
        var args = a.Args.Take(a.Args.Count - 1).ToList();
        // && und || in [[ ]] auswerten (ohne Klammern)
        var gruppen = new List<(List<string> teil, string op)>();
        var akt = new List<string>();
        foreach (var x in args)
        {
            if (x is "&&" or "||") { gruppen.Add((akt, x)); akt = new(); continue; }
            akt.Add(x);
        }
        gruppen.Add((akt, ""));
        bool erg = Test.Ausfuehren(a, gruppen[0].teil, doppelt: true) == 0;
        for (int k = 1; k < gruppen.Count; k++)
        {
            var op = gruppen[k - 1].op;
            if (op == "&&" && !erg) continue;
            if (op == "||" && erg) continue;
            erg = Test.Ausfuehren(a, gruppen[k].teil, doppelt: true) == 0;
        }
        return erg ? 0 : 1;
    }

    static int Type(Aufruf a)
    {
        int st = 0;
        bool nurTyp = a.Args.Contains("-t"), nurPfad = a.Args.Contains("-p") || a.Args.Contains("-P");
        foreach (var n in a.Args.Where(x => !x.StartsWith('-')))
        {
            if (nurTyp || nurPfad)
            {
                var typ = a.Sh.Aliase.ContainsKey(n) ? "alias" : a.Sh.Funktionen.ContainsKey(n) ? "function" : Eingebaut.ContainsKey(n) ? "builtin" : Programme_Which(a.Sh, n) is not null ? "file" : null;
                if (typ is null) { st = 1; continue; }
                if (nurTyp) a.Zeile(typ); else if (typ == "file") a.Zeile(Programme_Which(a.Sh, n)!);
                continue;
            }
            if (a.Sh.Aliase.TryGetValue(n, out var al)) a.Zeile($"{n} ist ein Alias von »{al}«.");
            else if (a.Sh.Funktionen.ContainsKey(n)) a.Zeile($"{n} ist eine Funktion.");
            else if (Eingebaut.ContainsKey(n)) a.Zeile($"{n} ist eine von der Shell mitgelieferte Funktion.");
            else if (Programme_Which(a.Sh, n) is { } p) a.Zeile($"{n} ist {p}");
            else { a.Err.Schreiben($"bash: type: {n}: Nicht gefunden.\n"); st = 1; }
        }
        return st;
    }

    public static string? Programme_Which(Shell sh, string name)
    {
        foreach (var dir in sh.Vars.GetValueOrDefault("PATH", "").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = Dateisystem.Normalisieren(name, dir);
            Knoten? k;
            try { k = sh.M.Fs.Finden(p, true, null); } catch (DateiFehler) { continue; }
            if (k is not null && k.IstDatei && (k.Modus & 0b001_001_001) != 0) return p;
        }
        return null;
    }

    static int History(Aufruf a)
    {
        var h = a.Sh.Elternsitzung?.Historie ?? a.Sh.Historie;
        if (a.Args.Contains("-c")) { h.Clear(); return 0; }
        int start = 0;
        if (a.Args.Count > 0 && int.TryParse(a.Args[0], out var n)) start = Math.Max(0, h.Count - n);
        for (int k = start; k < h.Count; k++) a.Zeile($"{k + 1,5}  {h[k]}");
        return 0;
    }

    static int Clear(Aufruf a) { a.Sh.Wunsch = new Terminalwunsch { Art = Simulation.Wunsch.Leeren }; return 0; }

    static int Shift(Aufruf a)
    {
        int n = a.Args.Count > 0 && int.TryParse(a.Args[0], out var x) ? x : 1;
        if (n > a.Sh.Positionen.Count) return 1;
        a.Sh.Positionen = a.Sh.Positionen.Skip(n).ToList();
        return 0;
    }

    static int Local(Aufruf a)
    {
        foreach (var x in a.Args.Where(x => !x.StartsWith('-')))
        {
            int gl = x.IndexOf('=');
            if (gl < 0) { a.Sh.Vars.TryAdd(x, ""); continue; }
            a.Sh.Vars[x[..gl]] = x[(gl + 1)..];
        }
        return 0;
    }

    static int UmaskB(Aufruf a)
    {
        if (a.Args.Count == 0) { a.Zeile(Convert.ToString(a.Sh.Umask, 8).PadLeft(4, '0')); return 0; }
        if (a.Args[0] == "-S")
        {
            int m = ~a.Sh.Umask & 0b111_111_111;
            string D(int b) => ((b & 4) != 0 ? "r" : "") + ((b & 2) != 0 ? "w" : "") + ((b & 1) != 0 ? "x" : "");
            a.Zeile($"u={D(m >> 6 & 7)},g={D(m >> 3 & 7)},o={D(m & 7)}");
            return 0;
        }
        try { a.Sh.Umask = Convert.ToInt32(a.Args[0], 8) & 0b111_111_111; return 0; }
        catch (FormatException) { a.Err.Schreiben($"bash: umask: {a.Args[0]}: Oktalzahl außerhalb des Wertebereichs\n"); return 1; }
    }

    static int Exec(Aufruf a) => a.Args.Count == 0 ? 0 : a.Sh.Starten(a.Args, a.Aus, a.Err, a.Stdin, a.StdinVorhanden);

    static int Eval(Aufruf a) => a.Sh.Ausfuehren(string.Join(' ', a.Args), a.Aus, a.Err, a.Stdin);

    static int Let(Aufruf a)
    {
        long w = 0;
        foreach (var x in a.Args)
        {
            try { w = Rechnen.Auswerten(x, a.Sh); }
            catch (Exception) { a.Err.Schreiben($"bash: let: {x}: Syntaxfehler im Ausdruck\n"); return 1; }
        }
        return w != 0 ? 0 : 1;
    }

    static int CommandB(Aufruf a)
    {
        var args = a.Args.ToList();
        if (args.Count > 0 && args[0] == "-v")
        {
            if (args.Count < 2) return 1;
            var n = args[1];
            if (Eingebaut.ContainsKey(n)) { a.Zeile(n); return 0; }
            if (Programme_Which(a.Sh, n) is { } p) { a.Zeile(p); return 0; }
            return 1;
        }
        return args.Count == 0 ? 0 : a.Sh.Starten(args, a.Aus, a.Err, a.Stdin, a.StdinVorhanden);
    }

    // ------------------------------------------------------------ sudo und su

    static int Sudo(Aufruf a)
    {
        var sh = a.Sh;
        var args = a.Args.ToList();
        string alsBenutzer = "root";
        bool login = false;
        while (args.Count > 0 && args[0].StartsWith('-'))
        {
            if (args[0] == "-u" && args.Count > 1) { alsBenutzer = args[1]; args.RemoveRange(0, 2); continue; }
            if (args[0] is "-i" or "-s") { login = true; args.RemoveAt(0); continue; }
            if (args[0] == "-l") { a.Zeile($"Benutzer {sh.Wer.Name} darf die folgenden Befehle auf {sh.M.Hostname} ausführen:\n    (ALL : ALL) ALL"); return 0; }
            if (args[0] == "-k") { args.RemoveAt(0); continue; }
            break;
        }
        if (!sh.Wer.IstRoot && !sh.Wer.Gruppen.Contains("sudo") && !sh.Wer.Gruppen.Contains("wheel"))
        {
            a.Err.Schreiben($"{sh.Wer.Name} ist nicht in der sudoers-Datei. Dieser Vorfall wird gemeldet.\n");
            Protokoll.Auth(sh.M, $"sudo: {sh.Wer.Name} : user NOT in sudoers ; PWD={sh.Cwd} ; USER=root ; COMMAND={string.Join(' ', args)}");
            return 1;
        }
        var ziel = sh.M.Benutzer(alsBenutzer);
        if (ziel is null) { a.Err.Schreiben($"sudo: Unbekannter Benutzer: {alsBenutzer}\n"); return 1; }
        void Melden() => Protokoll.Auth(sh.M, $"sudo: {sh.Wer.Name,8} : TTY=pts/0 ; PWD={sh.Cwd} ; USER={alsBenutzer} ; COMMAND={(args.Count == 0 ? "/bin/bash" : string.Join(' ', args))}");
        if (login || args.Count == 0)
        {
            if (!login) { a.Err.Schreiben("Aufruf: sudo [-u Benutzer] Befehl\n"); return 1; }
            Melden();
            var neu = new Shell(sh.M, ziel, ziel.Home) { Elternsitzung = sh.Elternsitzung ?? sh };
            sh.Wunsch = new Terminalwunsch { Art = Simulation.Wunsch.NeueSitzung, Sitzung = neu };
            return 0;
        }
        var kind = sh.Kind(ziel);
        kind.Vars["SUDO_USER"] = sh.Wer.Name;
        kind.Aliase.Clear();
        kind.Vars["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
        int st;
        try { st = kind.Starten(args, a.Aus, a.Err, a.Stdin, a.StdinVorhanden); }
        catch (ExitSignal x) { st = x.Code; }
        finally { Melden(); }
        if (kind.Wunsch is not null) sh.Wunsch = kind.Wunsch;
        return st;
    }

    static int Su(Aufruf a)
    {
        var sh = a.Sh;
        var args = a.Args.Where(x => x is not "-" and not "-l" and not "--login").ToList();
        string name = args.FirstOrDefault(x => !x.StartsWith('-')) ?? "root";
        var ziel = sh.M.Benutzer(name);
        if (ziel is null) { a.Err.Schreiben($"su: Benutzer {name} existiert nicht oder der Benutzereintrag enthält keine Root-Gruppe\n"); return 1; }
        if (!sh.Wer.IstRoot)
        {
            a.Err.Schreiben("Passwort: \nsu: Fehler bei Authentifizierung\n(In LinuxLab werden keine Passwörter abgefragt. Nutze sudo -i oder sudo su - " + name + ".)\n");
            return 1;
        }
        var neu = new Shell(sh.M, ziel, ziel.Home) { Elternsitzung = sh.Elternsitzung ?? sh };
        sh.Wunsch = new Terminalwunsch { Art = Simulation.Wunsch.NeueSitzung, Sitzung = neu };
        return 0;
    }
}

/// <summary>test / [ / [[ … ]]</summary>
public static class Test
{
    public static int Ausfuehren(Aufruf a, List<string> args, bool doppelt = false)
    {
        try { return Auswerten(a, args, doppelt) ? 0 : 1; }
        catch (FormatException e) { a.Err.Schreiben($"bash: {(doppelt ? "[[" : a.Name)}: {e.Message}\n"); return 2; }
    }

    static bool Auswerten(Aufruf a, List<string> args, bool doppelt)
    {
        if (args.Count == 0) return false;
        // -o / -a (nur einfache Form)
        int oder = args.IndexOf("-o");
        if (oder > 0 && !doppelt) return Auswerten(a, args.Take(oder).ToList(), false) || Auswerten(a, args.Skip(oder + 1).ToList(), false);
        int und = args.IndexOf("-a");
        if (und > 0 && args.Count > 3 && !doppelt) return Auswerten(a, args.Take(und).ToList(), false) && Auswerten(a, args.Skip(und + 1).ToList(), false);
        if (args[0] == "!") return !Auswerten(a, args.Skip(1).ToList(), doppelt);
        if (args[0] == "(" && args[^1] == ")") return Auswerten(a, args.Skip(1).Take(args.Count - 2).ToList(), doppelt);
        if (args.Count == 1) return args[0].Length > 0;
        if (args.Count == 2) return Unaer(a, args[0], args[1]);
        if (args.Count == 3) return Binaer(a, args[0], args[1], args[2], doppelt);
        throw new FormatException("Zu viele Argumente");
    }

    static Knoten? K(Aufruf a, string p)
    {
        try { return a.M.Fs.Finden(a.Pfad(p), true, a.Wer); } catch (DateiFehler) { return null; }
    }

    static bool Unaer(Aufruf a, string op, string x) => op switch
    {
        "-z" => x.Length == 0,
        "-n" => x.Length > 0,
        "-e" or "-a" => K(a, x) is not null,
        "-f" => K(a, x) is { IstDatei: true },
        "-d" => K(a, x) is { IstVerzeichnis: true },
        "-L" or "-h" => SafeLink(a, x),
        "-s" => K(a, x) is { } k && k.Groesse > 0 && !k.IstVerzeichnis || K(a, x) is { IstVerzeichnis: true },
        "-r" => K(a, x) is { } k1 && Dateisystem.Darf(k1, a.Wer, Zugriff.Lesen),
        "-w" => K(a, x) is { } k2 && Dateisystem.Darf(k2, a.Wer, Zugriff.Schreiben),
        "-x" => K(a, x) is { } k3 && Dateisystem.Darf(k3, a.Wer, Zugriff.Ausfuehren),
        _ => throw new FormatException($"{op}: Einstelliger (unärer) Operator erwartet"),
    };

    static bool SafeLink(Aufruf a, string x)
    {
        try { return a.M.Fs.Finden(a.Pfad(x), false, a.Wer) is { IstLink: true }; } catch (DateiFehler) { return false; }
    }

    static long Zahl(string s)
    {
        if (long.TryParse(s.Trim(), out var z)) return z;
        throw new FormatException($"{s}: Ganzzahliger Ausdruck erwartet.");
    }

    static bool Binaer(Aufruf a, string l, string op, string r, bool doppelt) => op switch
    {
        "=" or "==" => doppelt ? Glob.Passt(r, l) : l == r,
        "!=" => doppelt ? !Glob.Passt(r, l) : l != r,
        "=~" => System.Text.RegularExpressions.Regex.IsMatch(l, r),
        "-eq" => Zahl(l) == Zahl(r),
        "-ne" => Zahl(l) != Zahl(r),
        "-lt" => Zahl(l) < Zahl(r),
        "-le" => Zahl(l) <= Zahl(r),
        "-gt" => Zahl(l) > Zahl(r),
        "-ge" => Zahl(l) >= Zahl(r),
        "<" => string.CompareOrdinal(l, r) < 0,
        ">" => string.CompareOrdinal(l, r) > 0,
        "-nt" => K(a, l) is { } x && K(a, r) is { } y && x.Geaendert > y.Geaendert,
        _ => throw new FormatException($"{op}: Zweistelliger (binärer) Operator erwartet"),
    };
}

public static class Protokoll
{
    public static void Auth(Maschine m, string text) => Anhaengen(m, "/var/log/auth.log", text);
    public static void Sys(Maschine m, string text) => Anhaengen(m, "/var/log/syslog", text);
    static void Anhaengen(Maschine m, string pfad, string text)
    {
        var k = m.Fs.Finden(pfad);
        if (k is null || !k.IstDatei) return;
        k.Inhalt += $"Dez  8 09:15:00 {m.Hostname} {text}\n";
    }
}
