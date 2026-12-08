using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public static class BefehleSystem
{
    public static void Registrieren(Dictionary<string, Func<Aufruf, int>> d)
    {
        d["ps"] = Ps; d["top"] = Top; d["htop"] = Top; d["kill"] = Kill; d["killall"] = Killall; d["pkill"] = Pkill; d["pgrep"] = Pgrep;
        d["systemctl"] = Systemctl; d["service"] = Service; d["journalctl"] = Journalctl;
        d["apt"] = Apt; d["apt-get"] = Apt; d["apt-cache"] = Apt; d["dpkg"] = Dpkg;
        d["uname"] = Uname; d["hostname"] = Hostname; d["hostnamectl"] = Hostnamectl; d["uptime"] = Uptime; d["free"] = Free;
        d["date"] = Date; d["sleep"] = a => a.Args.Count == 0 ? a.Fehler("Fehlender Operand") : 0; d["env"] = Env; d["bash"] = BashProgramm; d["sh"] = BashProgramm; d["dash"] = BashProgramm; d["pidof"] = Pidof; d["nice"] = Nice; d["renice"] = Renice; d["pstree"] = Pstree; d["printenv"] = Printenv;
        d["which"] = Which; d["whereis"] = Whereis; d["man"] = Man; d["apropos"] = a => Man(new Aufruf { Sh = a.Sh, Name = "man", Args = new[] { "-k" }.Concat(a.Args).ToList(), Aus = a.Aus, Err = a.Err }); d["crontab"] = Crontab; d["ufw"] = Ufw; d["lsblk"] = Lsblk; d["mount"] = Mount;
        d["nproc"] = a => { a.Zeile(Math.Max(1, Werkzeug.Zeilen(a.M.Fs.Finden("/proc/cpuinfo")?.Inhalt ?? "").Count(z => z.StartsWith("processor"))).ToString()); return 0; }; d["lscpu"] = Lscpu; d["timedatectl"] = Timedatectl;
        d["shutdown"] = Ausschalten; d["reboot"] = Ausschalten; d["poweroff"] = Ausschalten;
        d["cowsay"] = Cowsay; d["neofetch"] = Neofetch; d["nginx"] = Nginx; d["apachectl"] = a => { a.Zeile("Syntax OK"); return 0; }; d["apache2"] = a => 0;
        d["git"] = a => { a.Zeile(a.Args.FirstOrDefault() == "--version" ? "git version 2.43.0" : "git (LinuxLab): In dieser Simulation steht nur „git --version“ zur Verfügung."); return 0; };
        d["mysql"] = Mysql; d["mariadb"] = Mysql; d["sshd"] = a => 0; d["zip"] = a => a.Fehler("In LinuxLab steht zip nicht zur Verfügung – nutze tar.");
        d["visudo"] = a => a.Fehler("Bitte bearbeite /etc/sudoers in LinuxLab nicht direkt. Nutze die Gruppe sudo (usermod -aG sudo NAME).");
    }

    static bool Root(Aufruf a, string meldung)
    {
        if (a.Wer.IstRoot) return true;
        a.Err.Schreiben(meldung + "\n");
        return false;
    }

    // ------------------------------------------------------------ Prozesse

    static string ProzessBefehl(Prozess p) => p.Befehl;

    static int Ps(Aufruf a)
    {
        var m = a.M;
        var args = a.Args.ToList();
        string? sortierung = null; var spalten = new List<string>(); var pids = new List<int>(); string? nurUser = null; string? nurName = null;
        bool alle = false, bsd = false, voll = false, ohneKopf = false;
        for (int i = 0; i < args.Count; i++)
        {
            var x = args[i];
            string Naechster() => i + 1 < args.Count ? args[++i] : "";
            if (x.StartsWith("--sort=")) sortierung = x[7..];
            else if (x == "--sort") sortierung = Naechster();
            else if (x == "--no-headers" || x == "--no-heading") ohneKopf = true;
            else if (x is "-p" or "--pid") pids.AddRange(Naechster().Split(',').Select(v => int.TryParse(v, out var n) ? n : -1));
            else if (x is "-o" or "--format") spalten.AddRange(Naechster().Split(','));
            else if (x.StartsWith("-o") && x.Length > 2) spalten.AddRange(x[2..].Split(','));
            else if (x is "-u" or "-U" or "--user") { nurUser = Naechster(); alle = true; }
            else if (x == "-C") { nurName = Naechster(); alle = true; }
            else if (x.StartsWith('-'))
            {
                for (int c0 = 1; c0 < x.Length; c0++)
                {
                    char c = x[c0];
                    if (c is 'e' or 'A' or 'a' or 'x') alle = true;
                    else if (c == 'f') voll = true;
                    else if (c == 'u') { if (c0 == x.Length - 1 && i + 1 < args.Count && !args[i + 1].StartsWith('-')) { nurUser = Naechster(); alle = true; } else bsd = true; }
                    else if (c == 'o') { spalten.AddRange((c0 + 1 < x.Length ? x[(c0 + 1)..] : Naechster()).Split(',')); break; }
                    else if (c == 'p') { pids.AddRange((c0 + 1 < x.Length ? x[(c0 + 1)..] : Naechster()).Split(',').Select(v => int.TryParse(v, out var n) ? n : -1)); break; }
                }
            }
            else { if (x.Contains('a') || x.Contains('x')) alle = true; if (x.Contains('u')) bsd = true; }
        }
        IEnumerable<Prozess> q = m.Prozesse;
        if (pids.Count > 0) q = q.Where(p => pids.Contains(p.Pid));
        else if (nurName is not null) q = q.Where(p => KurzName(p) == nurName);
        else if (alle) q = q.Where(p => nurUser is null || p.Benutzer == nurUser);
        else q = q.Where(p => p.Terminal == "pts/0" && p.Benutzer == a.Wer.Name);
        var liste = q.OrderBy(p => p.Pid).ToList();
        if (!alle && pids.Count == 0 && nurName is null) liste.Add(new Prozess { Pid = m.NaechstePid, Benutzer = a.Wer.Name, Befehl = "ps", Terminal = "pts/0", Zustand = "R+" });
        if (sortierung is not null)
        {
            bool ab = sortierung.StartsWith('-'); var feld = sortierung.TrimStart('-', '+').Split(',')[0];
            Func<Prozess, double> sel = feld switch { "%cpu" or "pcpu" => p => p.Cpu, "%mem" or "pmem" or "rss" or "vsz" => p => p.Speicher, "pid" => p => p.Pid, _ => p => p.Pid };
            liste = (ab ? liste.OrderByDescending(sel) : liste.OrderBy(sel)).ThenBy(p => p.Pid).ToList();
        }
        if (spalten.Count > 0)
        {
            var kopf = new Dictionary<string, string> { ["pid"] = "PID", ["ppid"] = "PPID", ["user"] = "USER", ["uid"] = "UID", ["comm"] = "COMMAND", ["cmd"] = "CMD", ["args"] = "COMMAND", ["command"] = "COMMAND", ["%cpu"] = "%CPU", ["pcpu"] = "%CPU", ["%mem"] = "%MEM", ["pmem"] = "%MEM", ["stat"] = "STAT", ["tty"] = "TT", ["ni"] = "NI", ["nice"] = "NI", ["start"] = "STARTED", ["time"] = "TIME" };
            foreach (var sp in spalten) if (!kopf.ContainsKey(sp.Split('=')[0])) return a.Fehler($"Fehler: Unbekanntes Format „{sp}“", 1);
            string Wert(Prozess p, string sp) => sp switch
            {
                "pid" => p.Pid.ToString(), "ppid" => (p.Pid == 1 ? 0 : 1).ToString(), "user" => Kuerzen(p.Benutzer, 8), "uid" => (m.Benutzer(p.Benutzer)?.Uid ?? 0).ToString(),
                "comm" => KurzName(p), "%cpu" or "pcpu" => p.Cpu.ToString("0.0", CultureInfo.InvariantCulture), "%mem" or "pmem" => p.Speicher.ToString("0.0", CultureInfo.InvariantCulture),
                "stat" => p.Zustand, "tty" => p.Terminal, "ni" or "nice" => p.Nice.ToString(), "start" => p.Start, "time" => p.Cpu > 50 ? "00:12:47" : "00:00:00", _ => ProzessBefehl(p)
            };
            var namen = spalten.Select(s2 => s2.Split('=')[0]).ToList();
            var zeilen = new List<List<string>>();
            if (!ohneKopf && !spalten.All(s2 => s2.EndsWith('='))) zeilen.Add(spalten.Select(s2 => s2.Contains('=') ? s2[(s2.IndexOf('=') + 1)..] : kopf[s2]).ToList());
            foreach (var p in liste) zeilen.Add(namen.Select(n => Wert(p, n)).ToList());
            var breiten = namen.Select((_, k) => zeilen.Max(z => z[k].Length)).ToList();
            bool Rechts(string n) => n is "pid" or "ppid" or "uid" or "%cpu" or "pcpu" or "%mem" or "pmem" or "ni" or "nice";
            foreach (var z in zeilen)
                a.Zeile(string.Join(" ", z.Select((w, k) => k == z.Count - 1 && !Rechts(namen[k]) ? w : Rechts(namen[k]) ? w.PadLeft(breiten[k]) : w.PadRight(breiten[k]))).TrimEnd());
            return liste.Count == 0 ? 1 : 0;
        }
        if (bsd)
        {
            if (!ohneKopf) a.Zeile("USER         PID %CPU %MEM    VSZ   RSS TTY      STAT START   TIME COMMAND");
            foreach (var p in liste)
                a.Zeile($"{Kuerzen(p.Benutzer, 8),-8} {p.Pid,7} {p.Cpu.ToString("0.0", CultureInfo.InvariantCulture),4} {p.Speicher.ToString("0.0", CultureInfo.InvariantCulture),4} {(int)(p.Speicher * 40000 + 9000),6} {(int)(p.Speicher * 20000 + 1500),5} {p.Terminal,-8} {p.Zustand,-4} {p.Start,-5}   {(p.Cpu > 50 ? "12:47" : "0:00"),4} {ProzessBefehl(p)}");
            return liste.Count == 0 ? 1 : 0;
        }
        if (voll)
        {
            if (!ohneKopf) a.Zeile("UID          PID    PPID  C STIME TTY          TIME CMD");
            foreach (var p in liste)
                a.Zeile($"{Kuerzen(p.Benutzer, 8),-8} {p.Pid,7} {(p.Pid == 1 ? 0 : 1),7} {(int)p.Cpu,2} {p.Start} {p.Terminal,-8} {(p.Cpu > 50 ? "00:12:47" : "00:00:00"),12} {ProzessBefehl(p)}");
            return liste.Count == 0 ? 1 : 0;
        }
        if (!ohneKopf) a.Zeile("    PID TTY          TIME CMD");
        foreach (var p in liste) a.Zeile($"{p.Pid,7} {p.Terminal,-8} {(p.Cpu > 50 ? "00:12:47" : "00:00:00")} {KurzName(p)}");
        return liste.Count == 0 ? 1 : 0;
    }

    /// <summary>bash/sh als Programm: bash -c "…", bash skript.sh args, … | bash, oder neue Shell.</summary>
    static int BashProgramm(Aufruf a)
    {
        var args = a.Args.ToList();
        while (args.Count > 0 && args[0] is "-e" or "-x" or "-u" or "-l" or "--login" or "-i" or "-n") args.RemoveAt(0);
        if (args.Count >= 2 && args[0] == "-c") return a.Sh.SkriptAusfuehren(args[1], args.Count > 2 ? args[2] : a.Name, args.Skip(3).ToList(), a.Aus, a.Err, a.Stdin);
        if (args.Count >= 1 && args[0] == "-c") return a.Fehler("-c: Option erfordert ein Argument", 2);
        if (args.Count >= 1)
        {
            var k = Werkzeug.Holen(a, args[0], out var f);
            if (k is null) { a.Err.Schreiben($"{a.Name}: {args[0]}: {f}\n"); return 127; }
            if (k.IstVerzeichnis) { a.Err.Schreiben($"{a.Name}: {args[0]}: Ist ein Verzeichnis\n"); return 126; }
            if (!Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) { a.Err.Schreiben($"{a.Name}: {args[0]}: Keine Berechtigung\n"); return 126; }
            return a.Sh.SkriptAusfuehren(k.Inhalt, args[0], args.Skip(1).ToList(), a.Aus, a.Err, a.Stdin);
        }
        if (a.StdinVorhanden) return a.Sh.SkriptAusfuehren(a.Stdin, a.Name, new List<string>(), a.Aus, a.Err, "");
        var neu = new Shell(a.M, a.Wer, a.Sh.Cwd) { Elternsitzung = a.Sh.Elternsitzung ?? a.Sh };
        a.Sh.Wunsch = new Terminalwunsch { Art = Wunsch.NeueSitzung, Sitzung = neu };
        return 0;
    }

    static string KurzName(Prozess p) => ProzessBefehl(p).Split(' ')[0].Split('/').Last().TrimEnd(':');

    static int Pidof(Aufruf a)
    {
        var pids = a.M.Prozesse.Where(p => a.Args.Contains(KurzName(p))).OrderByDescending(p => p.Pid).Select(p => p.Pid.ToString()).ToList();
        if (pids.Count == 0) return 1;
        a.Zeile(string.Join(' ', pids));
        return 0;
    }

    internal static int Jobs(Aufruf a)
    {
        var jobs = a.M.Prozesse.Where(p => p.Job > 0 && p.Benutzer == a.Wer.Name).OrderBy(p => p.Job).ToList();
        foreach (var p in jobs)
        {
            string zeichen = p == jobs[^1] ? "+" : p == (jobs.Count > 1 ? jobs[^2] : null) ? "-" : " ";
            string zustand = p.Zustand == "T" ? "Angehalten" : "Läuft";
            a.Zeile(a.Args.Contains("-l") ? $"[{p.Job}]{zeichen} {p.Pid} {zustand,-21} {p.Befehl} &" : $"[{p.Job}]{zeichen}  {zustand,-21} {p.Befehl} &");
        }
        return 0;
    }

    internal static int Fg(Aufruf a)
    {
        var jobs = a.M.Prozesse.Where(p => p.Job > 0 && p.Benutzer == a.Wer.Name).OrderBy(p => p.Job).ToList();
        var p = a.Args.Count == 0 ? jobs.LastOrDefault() : jobs.FirstOrDefault(j => "%" + j.Job == a.Args[0] || j.Job.ToString() == a.Args[0]);
        if (p is null) return a.Fehler("Aktueller: Kein solcher Job");
        if (a.Name == "bg") { p.Zustand = "S"; a.Zeile($"[{p.Job}]+ {p.Befehl} &"); return 0; }
        a.Zeile(p.Befehl);
        a.Zeile("(LinuxLab: Der Job läuft jetzt im Vordergrund und wurde mit Strg+C beendet.)");
        a.M.Prozesse.Remove(p);
        return 0;
    }

    static int Nice(Aufruf a)
    {
        var args = a.Args.ToList(); int wert = 10;
        if (args.Count >= 2 && args[0] == "-n") { int.TryParse(args[1], out wert); args.RemoveRange(0, 2); }
        else if (args.Count >= 1 && args[0].StartsWith("-n") && int.TryParse(args[0][2..], out var w3)) { wert = w3; args.RemoveAt(0); }
        else if (args.Count >= 1 && args[0].StartsWith('-') && int.TryParse(args[0][1..], out var w2)) { wert = w2; args.RemoveAt(0); }
        if (args.Count == 0) { a.Zeile("0"); return 0; }
        if (wert < 0 && !a.Wer.IstRoot) return a.Fehler("Priorität kann nicht gesetzt werden: Keine Berechtigung");
        var p = a.M.ProzessStarten(a.Wer.Name, string.Join(' ', args), 0.0, 0.1, "pts/0");
        p.Nice = Math.Clamp(wert, -20, 19);
        a.Zeile($"(LinuxLab: „{string.Join(' ', args)}“ läuft als PID {p.Pid} mit Nice-Wert {p.Nice}.)");
        return 0;
    }

    static int Renice(Aufruf a)
    {
        var args = a.Args.ToList(); int? wert = null; int st = 0;
        for (int i = 0; i < args.Count; i++)
        {
            var x = args[i];
            if (x == "-n" && i + 1 < args.Count) { wert = int.Parse(args[++i]); continue; }
            if (x == "-p") continue;
            if (wert is null && int.TryParse(x, out var w)) { wert = w; continue; }
            if (!int.TryParse(x, out var pid)) continue;
            var p = a.M.Prozesse.FirstOrDefault(q => q.Pid == pid);
            if (p is null) { a.Err.Schreiben($"renice: Prozess {pid} nicht gefunden\n"); st = 1; continue; }
            if (!a.Wer.IstRoot && (p.Benutzer != a.Wer.Name || wert < p.Nice)) { a.Err.Schreiben($"renice: Priorität für {pid} (Prozesskennung) konnte nicht gesetzt werden: Keine Berechtigung\n"); st = 1; continue; }
            a.Zeile($"{pid} (Prozesskennung) alte Priorität {p.Nice}, neue Priorität {wert}");
            p.Nice = Math.Clamp(wert ?? 0, -20, 19);
        }
        return st;
    }

    static int Pstree(Aufruf a)
    {
        a.Zeile("systemd─┬─cron");
        var rest = a.M.Prozesse.Where(p => p.Pid > 2).Select(KurzName).Where(n => n != "cron").GroupBy(n => n).ToList();
        for (int i = 0; i < rest.Count; i++)
        {
            var g = rest[i]; string n = g.Count() > 1 ? $"{g.Count()}*[{g.Key}]" : g.Key;
            a.Zeile($"        {(i == rest.Count - 1 ? "└─" : "├─")}{n}");
        }
        return 0;
    }

    static string Kuerzen(string s, int n) => s.Length > n ? s[..(n - 1)] + "+" : s;

    static int Top(Aufruf a)
    {
        var m = a.M;
        if (a.Name == "htop" && !m.Installiert.Contains("htop")) return a.Fehler("nicht installiert", 127);
        a.Zeile($"top - 09:15:00 up 45 min,  1 user,  load average: {(m.Prozesse.Any(p => p.Cpu > 50) ? "0,98" : "0,08")}, 0,05, 0,01");
        a.Zeile($"Tasks: {m.Prozesse.Count,3} total,   {m.Prozesse.Count(p => p.Zustand.StartsWith('R')),1} running, {m.Prozesse.Count(p => !p.Zustand.StartsWith('R')),3} sleeping,   0 stopped,   0 zombie");
        double cpu = Math.Min(99.9, m.Prozesse.Sum(p => p.Cpu) / 2);
        a.Zeile($"%Cpu(s): {cpu.ToString("0.0", CultureInfo.InvariantCulture)} us,  0.3 sy,  0.0 ni, {(100 - cpu - 0.3).ToString("0.0", CultureInfo.InvariantCulture)} id,  0.0 wa");
        a.Zeile("MiB Spch:   3916.4 total,   2241.8 free,    812.3 used,    862.3 buff/cache");
        a.Zeile("");
        a.Zeile("    PID USER      PR  NI    VIRT    RES  %CPU  %MEM     TIME+ COMMAND");
        foreach (var p in m.Prozesse.OrderByDescending(p => p.Cpu).ThenBy(p => p.Pid).Take(15))
            a.Zeile($"{p.Pid,7} {Kuerzen(p.Benutzer, 8),-8}  20   0 {(int)(p.Speicher * 40000 + 9000),7} {(int)(p.Speicher * 20000 + 1500),6} {p.Cpu.ToString("0.0", CultureInfo.InvariantCulture),5} {p.Speicher.ToString("0.0", CultureInfo.InvariantCulture),5}   0:00.12 {p.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':')}");
        if (Werkzeug.IstTerminal(a) && !a.Args.Contains("-b")) a.Zeile("\n(LinuxLab zeigt eine Momentaufnahme. In echtem Linux beendest du top mit q.)");
        return 0;
    }

    static readonly Dictionary<string, int> Signale = new() { ["HUP"] = 1, ["INT"] = 2, ["QUIT"] = 3, ["KILL"] = 9, ["USR1"] = 10, ["TERM"] = 15, ["CONT"] = 18, ["STOP"] = 19 };

    static int? SignalLesen(string s)
    {
        s = s.TrimStart('-');
        if (s.StartsWith("s ")) s = s[2..];
        if (int.TryParse(s, out var n)) return n is >= 1 and <= 31 ? n : null;
        s = s.ToUpperInvariant();
        if (s.StartsWith("SIG")) s = s[3..];
        return Signale.TryGetValue(s, out var v) ? v : null;
    }

    /// <summary>Sendet ein Signal. Rückgabe: null = ok, sonst Fehlermeldung.</summary>
    static string? Senden(Aufruf a, Prozess p, int sig)
    {
        if (!a.Wer.IstRoot && p.Benutzer != a.Wer.Name) return "Die Operation ist nicht erlaubt";
        if (sig is 18 or 10 or 19) { p.Zustand = sig == 19 ? "T" : "S"; return null; }
        if (sig == 1 && p.Dienst != "") return null; // Konfiguration neu laden
        if (p.Pid == 1) return null;
        if (p.Haengt && sig is 15 or 2 or 1 or 3) return null; // reagiert nicht
        a.M.Prozesse.Remove(p);
        if (p.Dienst != "" && a.M.Dienste.TryGetValue(p.Dienst, out var d) && !a.M.Prozesse.Any(x => x.Dienst == d.Name))
        {
            d.Aktiv = false; d.Fehlerhaft = sig == 9;
            d.Protokoll.Add($"Dez 08 09:15:00 {a.M.Hostname} systemd[1]: {d.Name}.service: Main process exited, code=killed, status={sig}/{Signale.FirstOrDefault(x => x.Value == sig).Key ?? sig.ToString()}");
        }
        return null;
    }

    static int Kill(Aufruf a)
    {
        var args = a.Args.ToList();
        if (args.Count > 0 && args[0] == "-l") { a.Zeile(" 1) SIGHUP\t 2) SIGINT\t 3) SIGQUIT\t 9) SIGKILL\t10) SIGUSR1\n15) SIGTERM\t18) SIGCONT\t19) SIGSTOP"); return 0; }
        int sig = 15;
        if (args.Count > 0 && args[0] == "-s" && args.Count > 1) { sig = SignalLesen(args[1]) ?? -1; args.RemoveRange(0, 2); }
        else if (args.Count > 0 && args[0].StartsWith('-') && args[0].Length > 1) { sig = SignalLesen(args[0]) ?? -1; args.RemoveAt(0); }
        if (sig < 0) { a.Err.Schreiben("bash: kill: Ungültige Signalangabe\n"); return 1; }
        if (args.Count == 0) { a.Err.Schreiben("kill: Aufruf: kill [-s Signal | -n Signalnummer | -Signal] PID | %Job …\n"); return 2; }
        int st = 0;
        foreach (var x0 in args)
        {
            var x = x0;
            if (x.StartsWith('%'))
            {
                var job = a.M.Prozesse.FirstOrDefault(p => p.Job > 0 && p.Benutzer == a.Wer.Name && (x == "%%" || x == "%+" ? true : x[1..] == p.Job.ToString() || (!char.IsDigit(x.Length > 1 ? x[1] : '0') && p.Befehl.StartsWith(x[1..]))));
                if (job is null) { a.Err.Schreiben($"bash: kill: {x}: Kein solcher Job\n"); st = 1; continue; }
                x = job.Pid.ToString();
            }
            if (!int.TryParse(x, out var pid)) { a.Err.Schreiben($"bash: kill: {x}: Argumente müssen Prozess- oder Job-IDs sein\n"); st = 1; continue; }
            var p = a.M.Prozesse.FirstOrDefault(q => q.Pid == pid);
            if (p is null) { a.Err.Schreiben($"bash: kill: ({pid}) - Kein passender Prozess gefunden\n"); st = 1; continue; }
            if (Senden(a, p, sig) is { } f) { a.Err.Schreiben($"bash: kill: ({pid}) - {f}\n"); st = 1; }
        }
        return st;
    }

    static (int sig, List<string> rest, Dictionary<string, string> opt) SignalUndRest(Aufruf a, string mitWert)
    {
        int sig = 15; var rest = new List<string>(); var opt = new Dictionary<string, string>();
        for (int i = 0; i < a.Args.Count; i++)
        {
            var x = a.Args[i];
            if (x is "-s" or "--signal" && i + 1 < a.Args.Count) { sig = SignalLesen(a.Args[++i]) ?? 15; continue; }
            if (x.Length > 1 && x.StartsWith('-') && mitWert.Contains(x[1]) && x.Length == 2 && i + 1 < a.Args.Count) { opt[x[1..]] = a.Args[++i]; continue; }
            if (x.Length > 1 && x.StartsWith('-') && SignalLesen(x) is { } s && !"lanfxi".Contains(x[1])) { sig = s; continue; }
            if (x.StartsWith('-') && x.Length > 1) { foreach (var c in x[1..]) opt[c.ToString()] = ""; continue; }
            rest.Add(x);
        }
        return (sig, rest, opt);
    }

    static IEnumerable<Prozess> Passende(Aufruf a, string muster, Dictionary<string, string> opt, bool exakt)
    {
        Regex re;
        try { re = new Regex(exakt ? "^" + muster + "$" : muster); } catch (ArgumentException) { re = new Regex(Regex.Escape(muster)); }
        foreach (var p in a.M.Prozesse.OrderBy(p => p.Pid))
        {
            var name = p.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':');
            if (opt.TryGetValue("u", out var u) && p.Benutzer != u) continue;
            if (opt.ContainsKey("f") ? re.IsMatch(p.Befehl) : re.IsMatch(name)) yield return p;
        }
    }

    static int Pgrep(Aufruf a)
    {
        var (_, rest, opt) = SignalUndRest(a, "u");
        if (rest.Count == 0 && !opt.ContainsKey("u")) return a.Fehler("Kein Abgleichkriterium angegeben\nWeitere Informationen finden Sie unter „pgrep --help“.", 2);
        var treffer = Passende(a, rest.FirstOrDefault() ?? ".*", opt, opt.ContainsKey("x")).ToList();
        if (opt.ContainsKey("c")) { a.Zeile(treffer.Count.ToString()); return treffer.Count > 0 ? 0 : 1; }
        foreach (var p in treffer)
            a.Zeile(opt.ContainsKey("a") ? $"{p.Pid} {p.Befehl}" : opt.ContainsKey("l") ? $"{p.Pid} {p.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':')}" : p.Pid.ToString());
        return treffer.Count > 0 ? 0 : 1;
    }

    static int Pkill(Aufruf a)
    {
        var (sig, rest, opt) = SignalUndRest(a, "u");
        if (rest.Count == 0 && !opt.ContainsKey("u")) return a.Fehler("Kein Abgleichkriterium angegeben", 2);
        var treffer = Passende(a, rest.FirstOrDefault() ?? ".*", opt, opt.ContainsKey("x")).ToList();
        int ok = 0;
        foreach (var p in treffer)
        {
            if (Senden(a, p, sig) is { } f) a.Err.Schreiben($"pkill: Abschießen von Prozess-ID {p.Pid} fehlgeschlagen: {f}\n"); else ok++;
        }
        return ok > 0 ? 0 : 1;
    }

    static int Killall(Aufruf a)
    {
        var (sig, rest, opt) = SignalUndRest(a, "u");
        if (rest.Count == 0 && opt.TryGetValue("u", out var nurU))
        {
            foreach (var p in a.M.Prozesse.Where(p => p.Benutzer == nurU).ToList()) Senden(a, p, sig);
            return 0;
        }
        if (rest.Count == 0) { a.Err.Schreiben("Aufruf: killall [-s SIGNAL] NAME …\n"); return 1; }
        int st = 0;
        foreach (var n in rest)
        {
            var treffer = a.M.Prozesse.Where(p => p.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':') == n && (!opt.TryGetValue("u", out var u) || p.Benutzer == u)).ToList();
            if (treffer.Count == 0) { a.Err.Schreiben($"{n}: Kein Prozess gefunden\n"); st = 1; continue; }
            foreach (var p in treffer) if (Senden(a, p, sig) is { } f) { a.Err.Schreiben($"{n}({p.Pid}): {f}\n"); st = 1; }
        }
        return st;
    }

    // ------------------------------------------------------------ Dienste

    static Dienst? DienstFinden(Maschine m, string n) => m.Dienste.GetValueOrDefault(n.EndsWith(".service") ? n[..^8] : n) ?? (n is "sshd" or "sshd.service" ? m.Dienste.GetValueOrDefault("ssh") : null);

    static int Systemctl(Aufruf a)
    {
        var args = a.Args.Where(x => x is not "--no-pager" and not "-l" and not "--now" and not "-q" and not "--quiet").ToList();
        bool jetzt = a.Args.Contains("--now"); bool leise = a.Args.Contains("-q") || a.Args.Contains("--quiet");
        if (args.Count == 0 || args[0] is "list-units" or "--type=service" or "--failed" or "list-unit-files")
        {
            bool nurFehler = a.Args.Contains("--failed") || a.Args.Contains("--state=failed");
            bool nurAktiv = a.Args.Contains("--state=running") || a.Args.Contains("--state=active");
            if (args.Count > 0 && args[0] == "list-unit-files")
            {
                a.Zeile("UNIT FILE                 STATE    PRESET");
                foreach (var d in a.M.Dienste.Values) a.Zeile($"{d.Name + ".service",-25} {(d.Aktiviert ? "enabled" : "disabled"),-8} enabled");
                a.Zeile($"\n{a.M.Dienste.Count} unit files listed.");
                return 0;
            }
            a.Zeile("  UNIT                       LOAD   ACTIVE SUB     DESCRIPTION");
            int n = 0;
            foreach (var d in a.M.Dienste.Values)
            {
                if (nurFehler && !d.Fehlerhaft) continue;
                if (nurAktiv && !d.Aktiv) continue;
                if (!nurFehler && !d.Aktiv && !d.Fehlerhaft && !a.Args.Contains("--all")) continue;
                n++;
                a.Zeile($"{(d.Fehlerhaft ? "●" : " ")} {d.Name + ".service",-26} loaded {(d.Aktiv ? "active" : d.Fehlerhaft ? "failed" : "inactive"),-6} {(d.Aktiv ? "running" : d.Fehlerhaft ? "failed" : "dead"),-7} {d.Beschreibung}");
            }
            a.Zeile($"\n{n} loaded units listed.");
            return 0;
        }
        var cmd = args[0];
        var namen = args.Skip(1).ToList();
        if (cmd is "daemon-reload") return Root(a, "Failed to reload daemon: Access denied\n(Tipp: mit sudo ausführen)") ? 0 : 1;
        if (cmd is "reboot" or "poweroff" or "halt") return Ausschalten(a);
        if (namen.Count == 0) { a.Err.Schreiben($"Too few arguments.\n"); return 1; }
        int st = 0;
        foreach (var n in namen)
        {
            var d = DienstFinden(a.M, n);
            var anzeige = (n.EndsWith(".service") ? n[..^8] : n) + ".service";
            switch (cmd)
            {
                case "status":
                    if (d is null) { a.Err.Schreiben($"Unit {anzeige} could not be found.\n"); st = 4; continue; }
                    Status(a, d);
                    if (!d.Aktiv) st = 3;
                    continue;
                case "is-active":
                    if (!leise) a.Zeile(d is null ? "inactive" : d.Aktiv ? "active" : d.Fehlerhaft ? "failed" : "inactive");
                    if (d is null || !d.Aktiv) st = 3;
                    continue;
                case "is-enabled":
                    if (d is null) { a.Err.Schreiben($"Failed to get unit file state for {anzeige}: No such file or directory\n"); st = 1; continue; }
                    if (!leise) a.Zeile(d.Aktiviert ? "enabled" : "disabled");
                    if (!d.Aktiviert) st = 1;
                    continue;
                case "is-failed":
                    a.Zeile(d is { Fehlerhaft: true } ? "failed" : d is { Aktiv: true } ? "active" : "inactive");
                    if (d is not { Fehlerhaft: true }) st = 1;
                    continue;
            }
            if (cmd is not ("start" or "stop" or "restart" or "reload" or "enable" or "disable" or "try-restart" or "reload-or-restart" or "mask" or "unmask"))
            { a.Err.Schreiben($"Unknown command verb '{cmd}'.\n"); return 1; }
            if (!a.Wer.IstRoot)
            {
                a.Err.Schreiben($"Failed to {cmd} {anzeige}: Interactive authentication required.\nSee system logs and 'systemctl status {anzeige}' for details.\n(LinuxLab-Tipp: Dienste verwaltet nur root – also mit sudo.)\n");
                st = 1; continue;
            }
            if (d is null) { a.Err.Schreiben($"Failed to {cmd} {anzeige}: Unit {anzeige} not found.\n"); st = 5; continue; }
            switch (cmd)
            {
                case "start": st |= Starten(a, d); break;
                case "stop": a.M.DienstStoppen(d); d.Fehlerhaft = false; break;
                case "restart": case "reload-or-restart": case "try-restart":
                    if (cmd == "try-restart" && !d.Aktiv) break;
                    a.M.DienstStoppen(d); d.Fehlerhaft = false; st |= Starten(a, d); break;
                case "reload":
                    if (!d.Aktiv) { a.Err.Schreiben($"Job for {anzeige} failed.\n"); st = 1; break; }
                    d.Protokoll.Add($"Dez 08 09:15:00 {a.M.Hostname} systemd[1]: Reloaded {d.Beschreibung}."); break;
                case "enable":
                    if (!d.Aktiviert) a.Err.Schreiben($"Created symlink /etc/systemd/system/multi-user.target.wants/{anzeige} → /usr/lib/systemd/system/{anzeige}.\n");
                    d.Aktiviert = true; if (jetzt) st |= Starten(a, d); break;
                case "disable":
                    if (d.Aktiviert) a.Err.Schreiben($"Removed \"/etc/systemd/system/multi-user.target.wants/{anzeige}\".\n");
                    d.Aktiviert = false; if (jetzt) a.M.DienstStoppen(d); break;
                case "mask": d.Aktiviert = false; a.M.DienstStoppen(d); a.Err.Schreiben($"Created symlink /etc/systemd/system/{anzeige} → /dev/null.\n"); break;
                case "unmask": a.Err.Schreiben($"Removed \"/etc/systemd/system/{anzeige}\".\n"); break;
            }
        }
        return st;
    }

    static int Starten(Aufruf a, Dienst d)
    {
        if (d.Aktiv) return 0;
        var konflikt = a.M.Dienste.Values.FirstOrDefault(x => x != d && x.Aktiv && x.Port == d.Port && d.Port != 0);
        string? fehler = konflikt is not null ? $"bind() to 0.0.0.0:{d.Port} failed (98: Address already in use)" : KonfigFehler(a.M, d);
        if (fehler is not null)
        {
            d.Fehlerhaft = true;
            d.Protokoll.Add($"Dez 08 09:15:00 {a.M.Hostname} {d.Name}[{a.M.NaechstePid}]: {fehler}");
            d.Protokoll.Add($"Dez 08 09:15:00 {a.M.Hostname} systemd[1]: {d.Name}.service: Failed with result 'exit-code'.");
            d.Protokoll.Add($"Dez 08 09:15:00 {a.M.Hostname} systemd[1]: Failed to start {d.Name}.service - {d.Beschreibung}.");
            a.Err.Schreiben($"Job for {d.Name}.service failed because the control process exited with error code.\nSee \"systemctl status {d.Name}.service\" and \"journalctl -xeu {d.Name}.service\" for details.\n");
            return 1;
        }
        d.Fehlerhaft = false;
        a.M.DienstStarten(d);
        return 0;
    }

    /// <summary>Einfache Konfigurationsprüfung: nginx-Dateien müssen mit „;“ enden und geschweifte Klammern ausgleichen.</summary>
    public static string? KonfigFehler(Maschine m, Dienst d)
    {
        if (d.Name != "nginx") return null;
        foreach (var k in new[] { m.Fs.Finden("/etc/nginx/nginx.conf") }.Concat(m.Fs.Finden("/etc/nginx/sites-enabled")?.Kinder.Values.Select(x => m.Fs.Finden(x.Pfad)) ?? Enumerable.Empty<Knoten?>()))
        {
            if (k is null || !k.IstDatei) continue;
            var z = Werkzeug.Zeilen(k.Inhalt);
            int tiefe = 0;
            for (int i = 0; i < z.Count; i++)
            {
                var t = z[i].Trim();
                if (t.Length == 0 || t.StartsWith('#')) continue;
                tiefe += t.Count(c => c == '{') - t.Count(c => c == '}');
                if (!t.EndsWith(';') && !t.EndsWith('{') && !t.EndsWith('}'))
                    return $"[emerg] invalid parameter \"{t.Split(' ')[0]}\" in {k.Pfad}:{i + 1}";
            }
            if (tiefe != 0) return $"[emerg] unexpected end of file, expecting \"}}\" in {k.Pfad}:{z.Count}";
        }
        return null;
    }

    static int Nginx(Aufruf a)
    {
        if (a.Args.Contains("-t"))
        {
            if (!a.Wer.IstRoot) { a.Err.Schreiben("nginx: [alert] could not open error log file: open() \"/var/log/nginx/error.log\" failed (13: Permission denied)\n"); }
            var f = KonfigFehler(a.M, a.M.Dienste.GetValueOrDefault("nginx") ?? new Dienst { Name = "nginx" });
            if (f is not null) { a.Err.Schreiben("nginx: " + f + "\nnginx: configuration file /etc/nginx/nginx.conf test failed\n"); return 1; }
            a.Err.Schreiben("nginx: the configuration file /etc/nginx/nginx.conf syntax is ok\nnginx: configuration file /etc/nginx/nginx.conf test is successful\n");
            return 0;
        }
        if (a.Args.Contains("-v")) { a.Err.Schreiben("nginx version: nginx/1.24.0 (Ubuntu)\n"); return 0; }
        return a.Fehler("Bitte starte nginx über systemctl.");
    }

    static void Status(Aufruf a, Dienst d)
    {
        var haupt = a.M.Prozesse.FirstOrDefault(p => p.Dienst == d.Name);
        a.Zeile($"{(d.Aktiv ? "●" : d.Fehlerhaft ? "×" : "○")} {d.Name}.service - {d.Beschreibung}");
        a.Zeile($"     Loaded: loaded (/usr/lib/systemd/system/{d.Name}.service; {(d.Aktiviert ? "enabled" : "disabled")}; preset: enabled)");
        a.Zeile($"     Active: {(d.Aktiv ? "active (running) since Tue 2026-12-08 " + (haupt?.Start ?? "08:30") + ":00 CET" : d.Fehlerhaft ? "failed (Result: exit-code) since Tue 2026-12-08 09:15:00 CET" : "inactive (dead)")}");
        if (haupt is not null)
        {
            a.Zeile($"   Main PID: {haupt.Pid} ({haupt.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':')})");
            a.Zeile($"      Tasks: 1 (limit: 4558)");
        }
        a.Zeile("");
        foreach (var z in d.Protokoll.TakeLast(5)) a.Zeile(z);
    }

    static int Service(Aufruf a)
    {
        if (a.Args.Count == 1 && a.Args[0] == "--status-all")
        {
            foreach (var d in a.M.Dienste.Values) a.Zeile($" [ {(d.Aktiv ? "+" : "-")} ]  {d.Name}");
            return 0;
        }
        if (a.Args.Count < 2) { a.Err.Schreiben("Aufruf: service < Option > | --status-all | [ Dienstname [ Befehl | --full-restart ] ]\n"); return 1; }
        return Systemctl(new Aufruf { Sh = a.Sh, Name = "systemctl", Args = new() { a.Args[1], a.Args[0] }, Aus = a.Aus, Err = a.Err, Stdin = a.Stdin });
    }

    static int Journalctl(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "unp", erlaubt: "unpxefbr", langMitWert: new[] { "since", "unit", "priority", "lines" });
        var unit = o.Wert('u') ?? o.Lang.GetValueOrDefault("unit");
        if (!a.Wer.IstRoot && !a.Wer.Gruppen.Contains("adm") && !a.Wer.Gruppen.Contains("systemd-journal"))
            a.Err.Schreiben("Hinweis: Sie sehen keine Meldungen anderer Benutzer und des Systems.\n      Benutzer der Gruppen „adm“, „systemd-journal“ können alle Meldungen sehen.\n");
        var zeilen = new List<string>();
        if (unit is not null)
        {
            var d = DienstFinden(a.M, unit);
            if (d is not null) zeilen.AddRange(d.Protokoll);
        }
        else if (a.Wer.IstRoot || a.Wer.Gruppen.Contains("adm") || a.Wer.Gruppen.Contains("systemd-journal"))
        {
            zeilen.AddRange(Werkzeug.Zeilen(a.M.Fs.Finden("/var/log/syslog")?.Inhalt ?? "").Select(z => z.Replace("Dez  8", "Dez 08")));
            foreach (var d in a.M.Dienste.Values) zeilen.AddRange(d.Protokoll);
        }
        if (o.Wert('p') is { } prio && prio is "err" or "3" or "0..3") zeilen = zeilen.Where(z => Regex.IsMatch(z, "fail|error|emerg|Failed", RegexOptions.IgnoreCase)).ToList();
        if (int.TryParse(o.Wert('n'), out var n)) zeilen = zeilen.TakeLast(n).ToList();
        if (o.Hat('r')) zeilen.Reverse();
        zeilen = zeilen.Distinct().ToList();
        if (zeilen.Count == 0) { a.Zeile("-- No entries --"); return 0; }
        foreach (var z in zeilen) a.Zeile(z);
        return 0;
    }

    // ------------------------------------------------------------ Pakete

    static int Apt(Aufruf a)
    {
        var args = a.Args.Where(x => !x.StartsWith('-')).ToList();
        bool ja = a.Args.Any(x => x is "-y" or "--yes" or "-qy" or "-yq");
        if (args.Count == 0) { a.Zeile("apt 2.7.14 (amd64)\nAufruf: apt [Optionen] Befehl\n\nHäufig genutzte Befehle:\n  list, search, show, install, remove, purge, update, upgrade"); return 0; }
        var cmd = args[0]; var pakete = args.Skip(1).ToList();
        var m = a.M;
        bool schreibt = cmd is "update" or "install" or "remove" or "purge" or "upgrade" or "full-upgrade" or "autoremove" or "dist-upgrade";
        if (schreibt && !a.Wer.IstRoot)
        {
            a.Err.Schreiben($"E: Sperrdatei /var/lib/dpkg/lock-frontend konnte nicht geöffnet werden - open (13: Keine Berechtigung)\nE: Sperre für dpkg-Oberfläche (/var/lib/dpkg/lock-frontend) konnte nicht erlangt werden. Sind Sie Root?\n");
            return 100;
        }
        switch (cmd)
        {
            case "update":
                a.Zeile("OK:1 http://archive.ubuntu.com/ubuntu noble InRelease");
                a.Zeile("Holen:2 http://archive.ubuntu.com/ubuntu noble-updates InRelease [126 kB]");
                a.Zeile("Holen:3 http://security.ubuntu.com/ubuntu noble-security InRelease [126 kB]");
                a.Zeile("Es wurden 252 kB in 1 s geholt (252 kB/s).");
                a.Zeile("Paketlisten werden gelesen… Fertig");
                a.Zeile(m.AptAktualisiert ? "Alle Pakete sind aktuell." : "Aktualisierung für 3 Pakete verfügbar. Führen Sie »apt list --upgradable« aus, um sie anzuzeigen.");
                m.AptAktualisiert = true;
                foreach (var liste in new[] { "archive.ubuntu.com_ubuntu_dists_noble_InRelease", "archive.ubuntu.com_ubuntu_dists_noble-updates_InRelease", "security.ubuntu.com_ubuntu_dists_noble-security_InRelease" })
                    m.Fs.Datei("/var/lib/apt/lists/" + liste, "-----BEGIN PGP SIGNED MESSAGE-----\n", "root", "root", 0b110_100_100);
                m.Fs.Datei("/var/lib/apt/periodic/update-success-stamp", "", "root", "root", 0b110_100_100);
                return 0;
            case "upgrade": case "full-upgrade": case "dist-upgrade":
                a.Zeile("Paketlisten werden gelesen… Fertig\nAbhängigkeitsbaum wird aufgebaut… Fertig");
                a.Zeile(m.AptAktualisiert ? "Die folgenden Pakete werden aktualisiert (Upgrade):\n  libssl3t64 openssl tzdata\n3 aktualisiert, 0 neu installiert, 0 zu entfernen und 0 nicht aktualisiert." : "0 aktualisiert, 0 neu installiert, 0 zu entfernen und 0 nicht aktualisiert.");
                if (m.AptAktualisiert && !m.Installiert.Contains("upgrade-erledigt"))
                {
                    m.Installiert.Add("upgrade-erledigt");
                    var hist = m.Fs.Finden("/var/log/apt/history.log");
                    m.Fs.Datei("/var/log/apt/history.log", (hist?.Inhalt ?? "") + "\nStart-Date: 2026-12-08  09:15:00\nCommandline: apt upgrade\nUpgrade: libssl3t64:amd64, openssl:amd64, tzdata:amd64\nEnd-Date: 2026-12-08  09:15:04\n");
                }
                return 0;
            case "list":
                if (a.Args.Contains("--installed")) { a.Zeile("Auflistung… Fertig"); foreach (var p in m.Installiert.Where(x => Pakete.Suchen(x) is not null || x is "bash" or "coreutils" or "openssh-server" or "cron")) a.Zeile($"{p}/noble,now {(Pakete.Suchen(p)?.Version ?? "1.0")} amd64 [installiert]"); return 0; }
                if (a.Args.Contains("--upgradable")) { a.Zeile("Auflistung… Fertig"); if (m.AptAktualisiert && !m.Installiert.Contains("upgrade-erledigt")) { a.Zeile("libssl3t64/noble-updates 3.0.13-0ubuntu3.4 amd64 [aktualisierbar von: 3.0.13-0ubuntu3.1]"); a.Zeile("openssl/noble-updates 3.0.13-0ubuntu3.4 amd64 [aktualisierbar von: 3.0.13-0ubuntu3.1]"); a.Zeile("tzdata/noble-updates 2024b-0ubuntu0.24.04 all [aktualisierbar von: 2024a-3ubuntu1.1]"); } return 0; }
                a.Zeile("Auflistung… Fertig");
                foreach (var p in Pakete.Katalog) a.Zeile($"{p.Name}/noble {p.Version} amd64{(m.Installiert.Contains(p.Name) ? " [installiert]" : "")}");
                return 0;
            case "search":
                if (pakete.Count == 0) return a.Fehler("E: Sie müssen genau ein Muster angeben.", 100);
                a.Zeile("Sortierung… Fertig\nVolltextsuche… Fertig");
                foreach (var p in Pakete.Katalog.Where(p => p.Name.Contains(pakete[0], StringComparison.OrdinalIgnoreCase) || p.Beschreibung.Contains(pakete[0], StringComparison.OrdinalIgnoreCase)))
                    a.Zeile($"{p.Name}/noble {p.Version} amd64\n  {p.Beschreibung}\n");
                return 0;
            case "show": case "policy":
                foreach (var n in pakete)
                {
                    var p = Pakete.Suchen(n);
                    if (p is null) { a.Err.Schreiben($"N: Paket {n} konnte nicht gefunden werden\nE: Es wurden keine Pakete gefunden\n"); return 100; }
                    a.Zeile($"Package: {p.Name}\nVersion: {p.Version}\nPriority: optional\nSection: utils\nInstalled-Size: {p.GroesseKb} kB\nDescription: {p.Beschreibung}\nStatus: {(m.Installiert.Contains(p.Name) ? "installiert" : "nicht installiert")}\n");
                }
                return 0;
            case "install": case "reinstall":
                {
                    if (pakete.Count == 0) { a.Zeile("0 aktualisiert, 0 neu installiert, 0 zu entfernen und 0 nicht aktualisiert."); return 0; }
                    a.Zeile("Paketlisten werden gelesen… Fertig\nAbhängigkeitsbaum wird aufgebaut… Fertig\nStatusinformationen werden eingelesen… Fertig");
                    var neu = new List<Paket>();
                    foreach (var n in pakete)
                    {
                        var p = Pakete.Suchen(n);
                        if (p is null)
                        {
                            a.Err.Schreiben($"E: Paket {n} kann nicht gefunden werden.\n");
                            if (!m.AptAktualisiert) a.Err.Schreiben("(Tipp: Hast du die Paketlisten mit „sudo apt update“ aktualisiert?)\n");
                            return 100;
                        }
                        if (m.Installiert.Contains(p.Name) && cmd == "install") a.Zeile($"{p.Name} ist schon die neueste Version ({p.Version}).");
                        else neu.Add(p);
                    }
                    if (neu.Count == 0) { a.Zeile("0 aktualisiert, 0 neu installiert, 0 zu entfernen und 0 nicht aktualisiert."); return 0; }
                    a.Zeile("Die folgenden NEUEN Pakete werden installiert:\n  " + string.Join(' ', neu.Select(p => p.Name)));
                    a.Zeile($"0 aktualisiert, {neu.Count} neu installiert, 0 zu entfernen und 0 nicht aktualisiert.");
                    if (!ja && a.Name != "apt-get" || !ja && a.Name == "apt-get")
                    {
                        var antwort = a.Stdin.Trim();
                        if (antwort.Length == 0 && Werkzeug.IstTerminal(a)) a.Zeile("Möchten Sie fortfahren? [J/n] J   (LinuxLab bestätigt automatisch)");
                        else if (antwort.StartsWith('n') || antwort.StartsWith('N')) { a.Zeile("Abbruch."); return 1; }
                    }
                    foreach (var p in neu)
                    {
                        a.Zeile($"Holen:1 http://archive.ubuntu.com/ubuntu noble/main amd64 {p.Name} amd64 {p.Version} [{p.GroesseKb / 3} kB]");
                        a.Zeile($"{p.Name} ({p.Version}) wird eingerichtet …");
                        Pakete.Installieren(m, p);
                        Protokoll.Sys(m, $"apt: installiert {p.Name} {p.Version}");
                        AptLog(m, $"Install: {p.Name}:amd64 ({p.Version})");
                    }
                    return 0;
                }
            case "remove": case "purge":
                {
                    a.Zeile("Paketlisten werden gelesen… Fertig\nAbhängigkeitsbaum wird aufgebaut… Fertig");
                    int n = 0;
                    foreach (var name in pakete)
                    {
                        var p = Pakete.Suchen(name);
                        if (p is null || !m.Installiert.Contains(name)) { a.Zeile($"Paket „{name}“ ist nicht installiert, wird also auch nicht entfernt."); continue; }
                        a.Zeile($"{p.Name} ({p.Version}) wird entfernt …");
                        Pakete.Entfernen(m, p, cmd == "purge" || a.Args.Contains("--purge"));
                        AptLog(m, $"{(cmd == "purge" ? "Purge" : "Remove")}: {p.Name}:amd64 ({p.Version})");
                        n++;
                    }
                    a.Zeile($"0 aktualisiert, 0 neu installiert, {n} zu entfernen und 0 nicht aktualisiert.");
                    return 0;
                }
            case "autoremove": a.Zeile("0 aktualisiert, 0 neu installiert, 0 zu entfernen und 0 nicht aktualisiert."); return 0;
        }
        a.Err.Schreiben($"E: Ungültige Operation {cmd}\n");
        return 100;
    }

    static void AptLog(Maschine m, string text)
    {
        var k = m.Fs.Finden("/var/log/apt/history.log") ?? m.Fs.Datei("/var/log/apt/history.log", "");
        k.Inhalt += $"\nStart-Date: 2026-12-08  09:15:00\nCommandline: apt install\n{text}\nEnd-Date: 2026-12-08  09:15:02\n";
    }

    static int Dpkg(Aufruf a)
    {
        var args = a.Args.ToList();
        if (args.Count == 0) return a.Fehler("Sie müssen eine der Optionen -l, -L oder -s angeben.", 2);
        var m = a.M;
        var basis = new[] { "bash", "coreutils", "cron", "openssh-server", "sudo", "systemd", "tar", "grep" };
        if (args.Count > 0) args[0] = args[0] switch { "--list" => "-l", "--listfiles" => "-L", "--search" => "-S", _ => args[0] };
        bool Inst(string p) => m.Installiert.Contains(p) || basis.Contains(p);
        switch (args[0])
        {
            case "-l":
                a.Zeile("Gewünscht=Unbekannt/Installieren/R=Entfernen/P=Vollständig Löschen/Halten\n| Status=Nicht/Installiert/Config/U=Entpackt/Halb konfiguriert/Halb installiert\n||/ Name           Version          Architektur  Beschreibung\n+++-==============-================-============-=================================");
                foreach (var p in basis.Concat(m.Installiert.Where(x => Pakete.Suchen(x) is not null)).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (args.Count > 1 && !Glob.Passt(args[1], p)) continue;
                    a.Zeile($"ii  {p,-14} {(Pakete.Suchen(p)?.Version ?? "1.0-1ubuntu1"),-16} amd64        {(Pakete.Suchen(p)?.Beschreibung ?? "Basissystem")}");
                }
                return 0;
            case "-s": case "--status":
                if (args.Count < 2) return a.Fehler("--status braucht einen gültigen Paketnamen", 2);
                if (!Inst(args[1])) { a.Err.Schreiben($"dpkg-query: Paket „{args[1]}“ ist nicht installiert und es ist keine Information verfügbar\n"); return 1; }
                a.Zeile($"Package: {args[1]}\nStatus: install ok installed\nVersion: {(Pakete.Suchen(args[1])?.Version ?? "1.0-1ubuntu1")}");
                return 0;
            case "-L":
                if (args.Count < 2) return a.Fehler("--listfiles braucht einen gültigen Paketnamen", 2);
                var pk = Pakete.Suchen(args[1]);
                if (pk is null || !m.Installiert.Contains(args[1])) { a.Err.Schreiben($"dpkg-query: Paket „{args[1]}“ ist nicht installiert\n"); return 1; }
                a.Zeile("/.\n/usr\n/usr/bin");
                foreach (var p in pk.Programme) a.Zeile((p is "nginx" or "apache2" or "sshd" ? "/usr/sbin/" : "/usr/bin/") + p);
                a.Zeile($"/usr/share/doc/{pk.Name}\n/usr/share/doc/{pk.Name}/copyright");
                return 0;
            case "-S":
                if (args.Count < 2) return a.Fehler("--search braucht mindestens ein Dateinamensmuster", 2);
                var name = args[1].Split('/').Last();
                var tr = Pakete.Katalog.FirstOrDefault(p => m.Installiert.Contains(p.Name) && p.Programme.Contains(name));
                if (tr is null) { a.Err.Schreiben($"dpkg-query: kein Pfad gefunden, der auf Muster {args[1]} passt\n"); return 1; }
                a.Zeile($"{tr.Name}: {args[1]}");
                return 0;
        }
        return a.Fehler($"Unbekannte Option {args[0]}", 2);
    }

    // ------------------------------------------------------------ Systeminfo

    static int Uname(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "asnrvmpio");
        var teile = new List<string>();
        bool all = o.Hat('a');
        if (all || o.Hat('s') || o.Flags.Count == 0) teile.Add("Linux");
        if (all || o.Hat('n')) teile.Add(a.M.Hostname);
        if (all || o.Hat('r')) teile.Add((a.M.Fs.Finden("/proc/sys/kernel/osrelease")?.Inhalt ?? "6.8.0-49-generic").Trim());
        if (all || o.Hat('v')) teile.Add("#49-Ubuntu SMP PREEMPT_DYNAMIC Mon Nov  4 02:06:24 UTC 2024");
        if (all || o.Hat('m')) teile.Add("x86_64");
        if (all || o.Hat('o')) teile.Add("GNU/Linux");
        a.Zeile(string.Join(' ', teile));
        return 0;
    }

    static int Hostname(Aufruf a)
    {
        if (a.Args.Count == 0) { a.Zeile(a.M.Hostname); return 0; }
        if (a.Args[0] is "-I" or "--all-ip-addresses") { a.Zeile(a.M.NetzAn ? a.M.Ip + " " : ""); return 0; }
        if (a.Args[0] is "-i") { a.Zeile("127.0.1.1"); return 0; }
        if (a.Args[0] is "-f") { a.Zeile(a.M.Hostname); return 0; }
        if (!a.Wer.IstRoot) return a.Fehler("Sie müssen root sein, um den Rechnernamen zu ändern");
        a.M.Fs.Finden("/etc/hostname")!.Inhalt = a.Args[0] + "\n";
        return 0;
    }

    static int Hostnamectl(Aufruf a)
    {
        if (a.Args.Count >= 2 && a.Args[0] == "set-hostname")
        {
            if (!a.Wer.IstRoot) { a.Err.Schreiben("Could not set static hostname: Access denied\n"); return 1; }
            var neu = a.Args[1];
            if (!Regex.IsMatch(neu, "^[a-zA-Z0-9][a-zA-Z0-9-]{0,62}$")) { a.Err.Schreiben($"Invalid static hostname '{neu}'\n"); return 1; }
            var alt = a.M.Hostname;
            a.M.Fs.Finden("/etc/hostname")!.Inhalt = neu + "\n";
            return 0;
        }
        if (a.Args.Count == 1 && a.Args[0] == "hostname") { a.Zeile(a.M.Hostname); return 0; }
        a.Zeile($" Static hostname: {a.M.Hostname}\n       Icon name: computer-vm\n         Chassis: vm 🖴\n      Machine ID: 4f1c2a9d6b7e4c0f9a3d2b1e8c7f6a5d\n  Virtualization: kvm\nOperating System: Ubuntu 24.04.1 LTS\n          Kernel: Linux 6.8.0-49-generic\n    Architecture: x86-64");
        return 0;
    }

    static int Uptime(Aufruf a)
    {
        if (a.Args.Contains("-p")) a.Zeile("up 45 minutes");
        else if (a.Args.Contains("-s")) a.Zeile("2026-12-08 08:30:00");
        else a.Zeile($" 09:15:00 up 45 min,  1 user,  load average: {(a.M.Prozesse.Any(p => p.Cpu > 50) ? "0,98" : "0,08")}, 0,05, 0,01");
        return 0;
    }

    static int Free(Aufruf a)
    {
        bool h = a.Args.Contains("-h");
        bool mb = a.Args.Contains("-m");
        a.Zeile("               gesamt       benutzt     frei      gemns.  Puffer/Cache verfügbar");
        if (h) { a.Zeile("Speicher:      3,8Gi       812Mi       2,2Gi       1,0Mi       862Mi       3,0Gi"); a.Zeile("Swap:          2,0Gi          0B       2,0Gi"); }
        else if (mb) { a.Zeile("Speicher:       3916         812        2241           1         862        3104"); a.Zeile("Swap:           2047           0        2047"); }
        else { a.Zeile("Speicher:    4010396      831796     2295612        1024      882988     3178600"); a.Zeile("Swap:        2097148           0     2097148"); }
        return 0;
    }

    static int Date(Aufruf a)
    {
        var t = Uhr.Jetzt;
        var fmt = a.Args.FirstOrDefault(x => x.StartsWith('+'));
        if (a.Args.Contains("-I") || a.Args.Contains("--iso-8601")) { a.Zeile(t.ToString("yyyy-MM-dd")); return 0; }
        if (fmt is null) { a.Zeile(Uhr.DateText(t)); return 0; }
        var sb = new StringBuilder();
        var f = fmt[1..];
        string[] tage = { "Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag" };
        string[] monate = { "Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember" };
        for (int i = 0; i < f.Length; i++)
        {
            if (f[i] != '%' || i + 1 >= f.Length) { sb.Append(f[i]); continue; }
            char c = f[++i];
            sb.Append(c switch
            {
                'Y' => t.Year.ToString(), 'y' => t.ToString("yy"), 'm' => t.ToString("MM"), 'd' => t.ToString("dd"), 'e' => t.Day.ToString().PadLeft(2),
                'H' => t.ToString("HH"), 'M' => t.ToString("mm"), 'S' => t.ToString("ss"), 'F' => t.ToString("yyyy-MM-dd"), 'T' => t.ToString("HH:mm:ss"),
                'A' => tage[(int)t.DayOfWeek], 'a' => tage[(int)t.DayOfWeek][..2], 'B' => monate[t.Month - 1], 'b' => monate[t.Month - 1][..3],
                'j' => t.DayOfYear.ToString("000"), 'u' => ((int)t.DayOfWeek == 0 ? 7 : (int)t.DayOfWeek).ToString(), 'Z' => "CET", 'z' => "+0100",
                's' => new DateTimeOffset(t, TimeSpan.FromHours(1)).ToUnixTimeSeconds().ToString(), 'V' => ISOWeek.GetWeekOfYear(t).ToString("00"),
                'n' => "\n", 't' => "\t", '%' => "%", _ => "%" + c,
            });
        }
        a.Zeile(sb.ToString());
        return 0;
    }

    static int Env(Aufruf a)
    {
        if (a.Args.Count > 0)
        {
            var kind = a.Sh.Kind();
            int i = 0;
            while (i < a.Args.Count && a.Args[i].Contains('=') && !a.Args[i].StartsWith('=')) { var t = a.Args[i].Split('=', 2); kind.Vars[t[0]] = t[1]; kind.Exportiert.Add(t[0]); i++; }
            if (i < a.Args.Count) return kind.Starten(a.Args.Skip(i).ToList(), a.Aus, a.Err, a.Stdin, a.StdinVorhanden);
            foreach (var e in kind.Exportiert.OrderBy(x => x, StringComparer.Ordinal)) if (kind.Vars.TryGetValue(e, out var w)) a.Zeile($"{e}={w}");
            return 0;
        }
        foreach (var e in a.Sh.Exportiert.OrderBy(x => x, StringComparer.Ordinal)) if (a.Sh.Vars.TryGetValue(e, out var w)) a.Zeile($"{e}={w}");
        return 0;
    }

    static int Printenv(Aufruf a)
    {
        if (a.Args.Count == 0) return Env(a);
        int st = 0;
        foreach (var n in a.Args) { if (a.Sh.Exportiert.Contains(n) && a.Sh.Vars.TryGetValue(n, out var w)) a.Zeile(w); else st = 1; }
        return st;
    }

    static int Which(Aufruf a)
    {
        int st = 0;
        foreach (var n in a.Args.Where(x => !x.StartsWith('-')))
        {
            if (Shell.Programme_Which(a.Sh, n) is { } p) a.Zeile(p); else st = 1;
        }
        return st;
    }

    static int Whereis(Aufruf a)
    {
        foreach (var n in a.Args)
        {
            var p = Shell.Programme_Which(a.Sh, n);
            a.Zeile($"{n}:{(p is null ? "" : " " + p)}{(Hilfe.Man(n) is not null ? $" /usr/share/man/man1/{n}.1.gz" : "")}");
        }
        return 0;
    }

    static int Man(Aufruf a)
    {
        var args = a.Args.Where(x => !Regex.IsMatch(x, "^[1-8]$")).ToList();
        if (args.Count == 0) { a.Err.Schreiben("Welche Handbuchseite wollen Sie?\nZum Beispiel versuchen Sie »man man«.\n"); return 1; }
        if (args[0] == "-k" && args.Count > 1) { foreach (var z in Hilfe.Apropos(args[1])) a.Zeile(z); return 0; }
        var seite = Hilfe.Man(args[0]);
        if (seite is null) { a.Err.Schreiben($"Kein Handbucheintrag für {args[0]} vorhanden\n"); return 16; }
        a.Text(seite);
        return 0;
    }

    // ------------------------------------------------------------ cron

    public static string CronPfad(string user) => "/var/spool/cron/crontabs/" + user;

    public static string? CronPruefen(string inhalt)
    {
        int nr = 0;
        foreach (var z in inhalt.Split('\n'))
        {
            nr++;
            var t = z.Trim();
            if (t.Length == 0 || t.StartsWith('#')) continue;
            if (Regex.IsMatch(t, @"^[A-Za-z_]+\s*=")) continue;
            if (t.StartsWith('@') && Regex.IsMatch(t, @"^@(reboot|yearly|annually|monthly|weekly|daily|midnight|hourly)\s+\S")) continue;
            var teile = Regex.Split(t, @"\s+");
            if (teile.Length < 6) return $"Zeile {nr}: Es fehlen Felder (5 Zeitfelder + Befehl).";
            string[] namen = { "Minute", "Stunde", "Tag", "Monat", "Wochentag" };
            int[] max = { 59, 23, 31, 12, 7 }; int[] min = { 0, 0, 1, 1, 0 };
            for (int i = 0; i < 5; i++)
            {
                foreach (var teil in teile[i].Split(','))
                {
                    var m = Regex.Match(teil, @"^(\*|(\d+)(?:-(\d+))?)(?:/(\d+))?$");
                    if (!m.Success)
                    {
                        if (i >= 3 && Regex.IsMatch(teil, "^[a-zA-Z]{3}(-[a-zA-Z]{3})?$")) continue;
                        return $"Zeile {nr}: ungültiges Feld „{teile[i]}“ ({namen[i]}).";
                    }
                    foreach (var g in new[] { m.Groups[2], m.Groups[3] })
                        if (g.Success && (int.Parse(g.Value) < min[i] || int.Parse(g.Value) > max[i])) return $"Zeile {nr}: {namen[i]} {g.Value} liegt außerhalb von {min[i]}–{max[i]}.";
                }
            }
        }
        return null;
    }

    static int Crontab(Aufruf a)
    {
        var args = a.Args.ToList();
        var user = a.Wer.Name;
        int ui = args.IndexOf("-u");
        if (ui >= 0 && ui + 1 < args.Count)
        {
            if (!a.Wer.IstRoot) return a.Fehler("-u darf nur von root verwendet werden");
            user = args[ui + 1]; args.RemoveRange(ui, 2);
            if (a.M.Benutzer(user) is null) return a.Fehler($"Benutzer „{user}“ unbekannt");
        }
        var pfad = CronPfad(user);
        var k = a.M.Fs.Finden(pfad);
        if (args.Contains("-l")) { if (k is null) { a.Err.Schreiben($"no crontab for {user}\n"); return 1; } a.Text(k.Inhalt); return 0; }
        if (args.Contains("-r")) { if (k is null) { a.Err.Schreiben($"no crontab for {user}\n"); return 1; } k.Eltern!.Kinder.Remove(k.Name); return 0; }
        if (args.Contains("-e"))
        {
            a.Sh.Wunsch = new Terminalwunsch { Art = Wunsch.Editor, Pfad = pfad, Inhalt = k?.Inhalt ?? "# Crontab von " + user + "\n# m h  dom mon dow   Befehl\n", Titel = "GNU nano (vereinfacht) – crontab von " + user, Sitzung = a.Sh, Zweck = "cron:" + user };
            return 0;
        }
        string inhalt;
        if (args.Count == 0 || args[0] == "-") inhalt = a.Stdin;
        else
        {
            var q = Werkzeug.Holen(a, args[0], out var f);
            if (q is null) return a.Fehler($"{args[0]}: {f}");
            if (!Dateisystem.Darf(q, a.Wer, Zugriff.Lesen)) return a.Fehler($"{args[0]}: Keine Berechtigung");
            inhalt = q.Inhalt;
        }
        return CronInstallieren(a.M, user, inhalt, a.Err);
    }

    public static int CronInstallieren(Maschine m, string user, string inhalt, ISenke err)
    {
        if (CronPruefen(inhalt) is { } fehler)
        {
            err.Schreiben($"\"-\":{fehler}\nFehler in der Crontab-Datei, Installation nicht möglich.\n");
            return 1;
        }
        if (inhalt.Length > 0 && !inhalt.EndsWith('\n')) inhalt += "\n";
        var b = m.Benutzer(user);
        m.Fs.Datei(CronPfad(user), inhalt, user, "crontab", 0b110_000_000, Uhr.Jetzt);
        Protokoll.Sys(m, $"crontab[2650]: ({user}) REPLACE ({user})");
        return 0;
    }

    // ------------------------------------------------------------ Firewall

    public static (bool an, List<string> regeln) UfwLesen(Maschine m)
    {
        bool an = (m.Fs.Finden("/etc/ufw/ufw.conf")?.Inhalt ?? "").Contains("ENABLED=yes");
        var regeln = Werkzeug.Zeilen(m.Fs.Finden("/etc/ufw/user.rules")?.Inhalt ?? "").Where(z => z.Length > 0 && !z.StartsWith('#')).ToList();
        return (an, regeln);
    }

    static int Ufw(Aufruf a)
    {
        var m = a.M;
        if (!m.Installiert.Contains("ufw")) { a.Err.Schreiben("ufw: Befehl nicht gefunden\n"); return 127; }
        if (!a.Wer.IstRoot) { a.Err.Schreiben("FEHLER: Sie müssen diesen Befehl als root ausführen\n"); return 1; }
        var args = a.Args.ToList();
        if (args.Count == 0) { a.Err.Schreiben("FEHLER: Nicht genügend Argumente\n"); return 1; }
        var (an, regeln) = UfwLesen(m);
        void Speichern() { m.Fs.Datei("/etc/ufw/user.rules", "# LinuxLab ufw-Regeln\n" + string.Concat(regeln.Select(r => r + "\n"))); }
        string Normal(IEnumerable<string> t)
        {
            var s = string.Join(' ', t);
            var dienste = new Dictionary<string, string> { ["ssh"] = "22/tcp", ["OpenSSH"] = "22/tcp", ["http"] = "80/tcp", ["https"] = "443/tcp", ["Nginx Full"] = "80,443/tcp", ["Nginx HTTP"] = "80/tcp", ["mysql"] = "3306/tcp" };
            var fm = Regex.Match(s, @"^from (\S+)(?: to any)?(?: port (\d+))?(?: proto (tcp|udp))?$");
            if (fm.Success) return fm.Groups[2].Success ? $"{fm.Groups[2].Value}{(fm.Groups[3].Success ? "/" + fm.Groups[3].Value : "")} from {fm.Groups[1].Value}" : $"Anywhere from {fm.Groups[1].Value}";
            return dienste.GetValueOrDefault(s, s);
        }
        switch (args[0])
        {
            case "status":
                if (!an) { a.Zeile("Status: Inaktiv"); return 0; }
                a.Zeile("Status: Aktiv");
                if (args.Contains("verbose")) a.Zeile("Protokollierung: on (low)\nStandard: deny (eingehend), allow (ausgehend), disabled (geroutet)");
                a.Zeile("");
                if (regeln.Count > 0)
                {
                    bool num = args.Contains("numbered");
                    a.Zeile((num ? "     " : "") + "Zu                         Aktion      Von");
                    a.Zeile((num ? "     " : "") + "--                         ------      ---");
                    int i = 1;
                    foreach (var r in regeln)
                    {
                        var t = r.Split(' ', 2); var ziel = t[1]; var von = "Anywhere";
                        var fm = Regex.Match(ziel, "^(.*) from (.*)$"); if (fm.Success) { ziel = fm.Groups[1].Value; von = fm.Groups[2].Value; }
                        var aktion = t[0] switch { "allow" => "ALLOW", "deny" => "DENY", "reject" => "REJECT", _ => "LIMIT" };
                        a.Zeile((num ? $"[{i,2}] " : "") + $"{ziel,-26} {aktion,-11} {von}");
                        i++;
                    }
                }
                return 0;
            case "enable":
                m.Fs.Datei("/etc/ufw/ufw.conf", "ENABLED=yes\nLOGLEVEL=low\n");
                if (!regeln.Any(r => r.Contains("22"))) a.Zeile("Achtung: Ohne Regel für SSH (Port 22) kann eine Fernverbindung getrennt werden.");
                a.Zeile("Die Firewall ist beim System-Start aktiv und aktiviert");
                return 0;
            case "disable":
                m.Fs.Datei("/etc/ufw/ufw.conf", "ENABLED=no\nLOGLEVEL=low\n");
                a.Zeile("Die Firewall ist beim System-Start gestoppt und deaktiviert");
                return 0;
            case "reload": a.Zeile(an ? "Die Firewall wurde neu geladen" : "Die Firewall ist nicht aktiviert (wird übersprungen)"); return 0;
            case "reset": regeln.Clear(); Speichern(); m.Fs.Datei("/etc/ufw/ufw.conf", "ENABLED=no\nLOGLEVEL=low\n"); a.Zeile("Alle Regeln wurden auf die installierten Standardwerte zurückgesetzt"); return 0;
            case "default": a.Zeile($"Standard-Richtlinie für {(args.ElementAtOrDefault(2) ?? "incoming")} auf „{args.ElementAtOrDefault(1)}“ geändert"); return 0;
            case "allow": case "deny": case "reject": case "limit":
                {
                    if (args.Count < 2) { a.Err.Schreiben("FEHLER: Falsche Regelsyntax\n"); return 1; }
                    var regel = args[0] + " " + Normal(args.Skip(1));
                    if (!Regex.IsMatch(regel.Split(' ', 2)[1], @"^(\d+(,\d+)*(:\d+)?(/(tcp|udp))?|Anywhere)( from \S+)?$")) { a.Err.Schreiben("FEHLER: Unbekannter Dienst oder falsche Regelsyntax\n"); return 1; }
                    if (regeln.Contains(regel)) { a.Zeile("Regel übersprungen"); return 0; }
                    regeln.RemoveAll(r => r.Split(' ', 2)[1] == regel.Split(' ', 2)[1]);
                    regeln.Add(regel); Speichern();
                    a.Zeile("Regel hinzugefügt"); a.Zeile("Regel hinzugefügt (v6)");
                    return 0;
                }
            case "delete":
                {
                    if (args.Count < 2) { a.Err.Schreiben("FEHLER: Falsche Regelsyntax\n"); return 1; }
                    string? weg = int.TryParse(args[1], out var nr) ? regeln.ElementAtOrDefault(nr - 1) : args[1] + " " + Normal(args.Skip(2));
                    if (weg is null || !regeln.Remove(weg)) { a.Err.Schreiben("Nicht existierende Regel kann nicht gelöscht werden\n"); return 1; }
                    Speichern(); a.Zeile("Regel gelöscht");
                    return 0;
                }
        }
        a.Err.Schreiben($"FEHLER: Ungültiges Argument „{args[0]}“\n");
        return 1;
    }

    // ------------------------------------------------------------ Datenträger

    static int Lsblk(Aufruf a)
    {
        a.Zeile("NAME   MAJ:MIN RM  SIZE RO TYPE MOUNTPOINTS\nsda      8:0    0 30,0G  0 disk \n├─sda1   8:1    0  512M  0 part /boot/efi\n└─sda2   8:2    0 29,5G  0 part /\nsdb      8:16   0    8G  0 disk \n└─sdb1   8:17   0    8G  0 part /mnt/daten\nsr0     11:0    1 1024M  0 rom  ");
        return 0;
    }

    static int Mount(Aufruf a)
    {
        if (a.Args.Count > 0) return a.Fehler(a.Wer.IstRoot ? "In LinuxLab sind alle Datenträger bereits eingehängt (siehe lsblk)." : "Nur root darf das tun.", 32);
        a.Zeile("/dev/sda2 on / type ext4 (rw,relatime)\n/dev/sda1 on /boot/efi type vfat (rw,relatime)\n/dev/sdb1 on /mnt/daten type ext4 (rw,relatime)\ntmpfs on /run type tmpfs (rw,nosuid,nodev,noexec,relatime,size=401040k,mode=755)\nproc on /proc type proc (rw,nosuid,nodev,noexec,relatime)");
        return 0;
    }

    static int Lscpu(Aufruf a)
    {
        a.Zeile("Architektur:                     x86_64\nCPU(s):                          2\nModellname:                      Virtual CPU @ 2.40GHz\nThread(s) pro Kern:              1\nVirtualisierung:                 KVM");
        return 0;
    }

    static int Timedatectl(Aufruf a)
    {
        if (a.Args.Count > 0 && a.Args[0] == "set-timezone")
        {
            if (!a.Wer.IstRoot) { a.Err.Schreiben("Failed to set time zone: Access denied\n"); return 1; }
            if (a.Args.Count < 2) return a.Fehler("Zeitzone fehlt");
            a.M.Fs.Datei("/etc/timezone", a.Args[1] + "\n");
            return 0;
        }
        var tz = (a.M.Fs.Finden("/etc/timezone")?.Inhalt ?? "Europe/Berlin").Trim();
        a.Zeile($"               Local time: Di 2026-12-08 09:15:00 CET\n           Universal time: Di 2026-12-08 08:15:00 UTC\n                Time zone: {tz} (CET, +0100)\nSystem clock synchronized: yes\n              NTP service: active");
        return 0;
    }

    static int Ausschalten(Aufruf a)
    {
        if (!a.Wer.IstRoot) { a.Err.Schreiben("Failed to set wall message, ignoring: Access denied\nCall to PowerOff failed: Access denied\n"); return 1; }
        a.Zeile("LinuxLab: Der Rechner bleibt an – Neustarten und Ausschalten werden in der Übung nur simuliert.");
        return 0;
    }

    static int Cowsay(Aufruf a)
    {
        var text = a.Args.Count > 0 ? string.Join(' ', a.Args) : a.Stdin.Trim();
        a.Zeile(" " + new string('_', text.Length + 2));
        a.Zeile($"< {text} >");
        a.Zeile(" " + new string('-', text.Length + 2));
        a.Zeile("        \\   ^__^\n         \\  (oo)\\_______\n            (__)\\       )\\/\\\n                ||----w |\n                ||     ||");
        return 0;
    }

    static int Neofetch(Aufruf a)
    {
        a.Zeile($"{a.Wer.Name}@{a.M.Hostname}\n-----------------\nOS: Ubuntu 24.04.1 LTS x86_64\nHost: LinuxLab VM\nKernel: 6.8.0-49-generic\nUptime: 45 mins\nPackages: {412 + a.M.Installiert.Count} (dpkg)\nShell: bash 5.2.21\nCPU: Virtual CPU (2) @ 2.400GHz\nMemory: 812MiB / 3916MiB");
        return 0;
    }

    static int Mysql(Aufruf a)
    {
        if (!a.M.Dienste.TryGetValue("mariadb", out var d) || !d.Aktiv) { a.Err.Schreiben("ERROR 2002 (HY000): Can't connect to local server through socket '/run/mysqld/mysqld.sock' (2)\n"); return 1; }
        if (!a.Wer.IstRoot) { a.Err.Schreiben($"ERROR 1698 (28000): Access denied for user '{a.Wer.Name}'@'localhost'\n"); return 1; }
        a.Zeile("Welcome to the MariaDB monitor.\nServer version: 10.11.8-MariaDB-0ubuntu0.24.04.1 Ubuntu 24.04\n(LinuxLab: Für SQL gibt es SQLLab – hier endet die Sitzung sofort.)");
        return 0;
    }
}
