using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public static class BefehleBenutzer
{
    public static void Registrieren(Dictionary<string, Func<Aufruf, int>> d)
    {
        d["chmod"] = Chmod; d["chown"] = Chown; d["chgrp"] = Chgrp; d["id"] = Id; d["whoami"] = a => { a.Zeile(a.Wer.Name); return 0; };
        d["groups"] = Groups; d["useradd"] = Useradd; d["adduser"] = Adduser; d["usermod"] = Usermod; d["userdel"] = Userdel; d["deluser"] = Userdel;
        d["groupadd"] = Groupadd; d["addgroup"] = Groupadd; d["groupdel"] = Groupdel; d["delgroup"] = Groupdel; d["gpasswd"] = Gpasswd; d["passwd"] = Passwd;
        d["getent"] = Getent; d["who"] = Who; d["w"] = Who; d["users"] = a => { a.Zeile(a.Wer.Name); return 0; }; d["last"] = Last;
    }

    // ------------------------------------------------------------ Rechte

    /// <summary>Berechnet einen neuen Modus aus „755“, „u+x“, „g-w,o=r“, „a+X“ …</summary>
    public static int? ModusBerechnen(string spec, int alt, bool istOrdner)
    {
        if (Regex.IsMatch(spec, "^[0-7]{1,4}$")) return Convert.ToInt32(spec, 8) | (spec.Length <= 3 ? alt & 0b111_000_000_000 & (istOrdner ? 0b010_000_000_000 : 0) : 0);
        int m = alt;
        foreach (var teil in spec.Split(','))
        {
            var r = Regex.Match(teil, "^([ugoa]*)([-+=])([rwxXst]*|[ugo])$");
            if (!r.Success) return null;
            var wer = r.Groups[1].Value; if (wer == "") wer = "a";
            int maske = 0;
            foreach (var c in wer) maske |= c switch { 'u' => 0b100_111_000_000, 'g' => 0b010_000_111_000, 'o' => 0b001_000_000_111, _ => 0b111_111_111_111 };
            int bits = 0;
            foreach (var c in r.Groups[3].Value)
                bits |= c switch
                {
                    'r' => 0b100_100_100, 'w' => 0b010_010_010, 'x' => 0b001_001_001,
                    'X' => istOrdner || (alt & 0b001_001_001) != 0 ? 0b001_001_001 : 0,
                    's' => 0b110_000_000_000, 't' => 0b001_000_000_000,
                    'u' => ((alt >> 6) & 7) * 0b001_001_001, 'g' => ((alt >> 3) & 7) * 0b001_001_001, 'o' => (alt & 7) * 0b001_001_001,
                    _ => 0,
                };
            bits &= maske;
            m = r.Groups[2].Value switch { "+" => m | bits, "-" => m & ~bits, _ => (m & ~maske) | bits };
        }
        return m & 0b111_111_111_111;
    }

    static IEnumerable<(Knoten k, string pfad)> Ziele(Aufruf a, string pfad, bool rek, List<string> fehler)
    {
        var k = Werkzeug.Holen(a, pfad, out var f);
        if (k is null) { fehler.Add($"Zugriff auf '{pfad}' nicht möglich: {f}"); yield break; }
        yield return (k, pfad);
        if (rek && k.IstVerzeichnis) foreach (var u in a.M.Fs.Alle(k).Where(x => x != k)) yield return (u, u.Pfad);
    }

    static int Chmod(Aufruf a)
    {
        var args = a.Args.ToList();
        bool rek = false, verbose = false;
        while (args.Count > 0 && args[0] is "-R" or "-v" or "-c" or "--recursive" or "-Rv" or "-vR")
        { if (args[0].Contains('R') || args[0] == "--recursive") rek = true; if (args[0].Contains('v') || args[0] == "-c") verbose = true; args.RemoveAt(0); }
        if (args.Count < 2) return a.Fehler(args.Count == 0 ? "Fehlender Operand" : $"Fehlender Operand nach „{args[0]}“");
        var spec = args[0];
        int st = 0;
        foreach (var p in args.Skip(1))
        {
            var fehler = new List<string>();
            foreach (var (k, pf) in Ziele(a, p, rek, fehler))
            {
                if (k.IstLink) continue;
                if (!a.Wer.IstRoot && k.Besitzer != a.Wer.Name) { a.Err.Schreiben($"chmod: Beim Setzen der Zugriffsrechte für '{pf}': Die Operation ist nicht erlaubt\n"); st = 1; continue; }
                var neu = ModusBerechnen(spec, k.Modus, k.IstVerzeichnis);
                if (neu is null) return a.Fehler($"Ungültiger Modus: „{spec}“");
                if (verbose) a.Zeile($"Modus von '{pf}' von {Rechte.Oktal(k.Modus).PadLeft(4, '0')} ({k.RechteText()[1..]}) in {Rechte.Oktal(neu.Value).PadLeft(4, '0')} geändert");
                k.Modus = neu.Value;
            }
            foreach (var f in fehler) { a.Err.Schreiben("chmod: " + f + "\n"); st = 1; }
        }
        return st;
    }

    static int Chown(Aufruf a) => Besitz(a, false);
    static int Chgrp(Aufruf a) => Besitz(a, true);

    static int Besitz(Aufruf a, bool nurGruppe)
    {
        var args = a.Args.ToList();
        bool rek = false;
        while (args.Count > 0 && args[0].StartsWith('-') && args[0].Length > 1) { if (args[0].Contains('R')) rek = true; args.RemoveAt(0); }
        if (args.Count < 2) return a.Fehler("Fehlender Operand");
        string? user = null, gruppe = null;
        if (nurGruppe) gruppe = args[0];
        else
        {
            var t = args[0].Split(':', '.');
            user = t[0] == "" ? null : t[0];
            if (t.Length > 1) gruppe = t[1] == "" && user is not null ? a.M.Benutzer(user)?.Hauptgruppe : t[1];
        }
        if (user is not null && a.M.Benutzer(user) is null) return a.Fehler($"Ungültiger Benutzer: „{args[0]}“");
        if (gruppe is not null && !a.M.GruppeExistiert(gruppe)) return a.Fehler($"Ungültige Gruppe: „{gruppe}“");
        int st = 0;
        foreach (var p in args.Skip(1))
        {
            var fehler = new List<string>();
            foreach (var (k, pf) in Ziele(a, p, rek, fehler))
            {
                bool darf = a.Wer.IstRoot || (user is null || user == k.Besitzer) && k.Besitzer == a.Wer.Name && (gruppe is null || a.Wer.Gruppen.Contains(gruppe));
                if (!darf) { a.Err.Schreiben($"{a.Name}: Ändern der {(user is null ? "Gruppe" : "Eigentümerschaft")} von '{pf}': Die Operation ist nicht erlaubt\n"); st = 1; continue; }
                if (user is not null) k.Besitzer = user;
                if (gruppe is not null) k.Gruppe = gruppe;
            }
            foreach (var f in fehler) { a.Err.Schreiben($"{a.Name}: " + f + "\n"); st = 1; }
        }
        return st;
    }

    // ------------------------------------------------------------ Abfragen

    static int Id(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "ugGn");
        var name = o.Rest.FirstOrDefault();
        var b = name is null ? a.M.Benutzer(a.Wer.Name) ?? a.Wer : a.M.Benutzer(name);
        if (b is null) return a.Fehler($"„{name}“: Kein solcher Benutzer");
        if (name is null) b = new Benutzerkontext { Name = a.Wer.Name, Uid = a.Wer.Uid, Gid = a.Wer.Gid, Hauptgruppe = a.Wer.Hauptgruppe, Gruppen = a.Wer.Gruppen, Home = a.Wer.Home };
        var gr = a.M.GruppenLesen();
        int Gid(string g) => gr.FirstOrDefault(x => x.Name == g)?.Gid ?? 0;
        var alle = new List<string> { b.Hauptgruppe };
        alle.AddRange(b.Gruppen.Where(g => g != b.Hauptgruppe).OrderBy(Gid));
        if (o.Hat('u')) { a.Zeile(o.Hat('n') ? b.Name : b.Uid.ToString()); return 0; }
        if (o.Hat('g')) { a.Zeile(o.Hat('n') ? b.Hauptgruppe : b.Gid.ToString()); return 0; }
        if (o.Hat('G')) { a.Zeile(string.Join(' ', alle.Select(g => o.Hat('n') ? g : Gid(g).ToString()))); return 0; }
        a.Zeile($"uid={b.Uid}({b.Name}) gid={b.Gid}({b.Hauptgruppe}) Gruppen={string.Join(',', alle.Select(g => $"{Gid(g)}({g})"))}");
        return 0;
    }

    static int Groups(Aufruf a)
    {
        if (a.Args.Count == 0)
        {
            var w = a.Wer;
            a.Zeile(string.Join(' ', new[] { w.Hauptgruppe }.Concat(w.Gruppen.Where(g => g != w.Hauptgruppe).OrderBy(g => a.M.GruppenLesen().FirstOrDefault(x => x.Name == g)?.Gid ?? 0))));
            return 0;
        }
        int st = 0;
        foreach (var n in a.Args)
        {
            var b = a.M.Benutzer(n);
            if (b is null) { a.Err.Schreiben($"groups: „{n}“: Kein solcher Benutzer\n"); st = 1; continue; }
            a.Zeile($"{n} : " + string.Join(' ', new[] { b.Hauptgruppe }.Concat(b.Gruppen.Where(g => g != b.Hauptgruppe).OrderBy(g => a.M.GruppenLesen().FirstOrDefault(x => x.Name == g)?.Gid ?? 0))));
        }
        return st;
    }

    static int Getent(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Datenbank fehlt", 1);
        var datei = a.Args[0] switch { "passwd" => "/etc/passwd", "group" => "/etc/group", "hosts" => "/etc/hosts", "services" => "/etc/services", _ => null };
        if (datei is null) { a.Err.Schreiben($"Unbekannte Datenbank: {a.Args[0]}\n"); return 1; }
        var zeilen = Werkzeug.Zeilen(a.M.Fs.Finden(datei)?.Inhalt ?? "").Where(z => z.Length > 0 && !z.StartsWith('#')).ToList();
        if (a.Args.Count == 1) { foreach (var z in zeilen) a.Zeile(z); return 0; }
        int st = 0;
        foreach (var k in a.Args.Skip(1))
        {
            var t = zeilen.FirstOrDefault(z => a.Args[0] == "hosts" ? z.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Contains(k) : z.Split(':')[0] == k || z.Split(':').ElementAtOrDefault(2) == k);
            if (t is null && a.Args[0] == "hosts" && a.M.HostSuchen(k) is { } hs && hs.Ip != hs.Name) t = $"{hs.Ip,-15} {k}";
            if (t is null) { st = 2; continue; }
            a.Zeile(t);
        }
        return st;
    }

    static int Who(Aufruf a)
    {
        if (a.Name == "w")
        {
            a.Zeile(" 09:15:00 up 45 min,  1 user,  load average: 0,08, 0,05, 0,01");
            a.Zeile("USER     TTY      VON              LOGIN@   IDLE   JCPU   PCPU WHAT");
            a.Zeile("user     pts/0    192.168.1.10     08:31    0.00s  0.04s  0.00s w");
            return 0;
        }
        if (a.Args.Contains("-b")) { a.Zeile("         Systemstart  2026-12-08 08:30"); return 0; }
        a.Zeile("user     pts/0        2026-12-08 08:31 (192.168.1.10)");
        return 0;
    }

    static int Last(Aufruf a)
    {
        a.Zeile("user     pts/0        192.168.1.10     Tue Dec  8 08:31   still logged in");
        a.Zeile("reboot   system boot  6.8.0-49-generic Tue Dec  8 08:30   still running");
        a.Zeile("");
        a.Zeile("wtmp beginnt Tue Dec  1 07:58:12 2026");
        return 0;
    }

    // ------------------------------------------------------------ Verwaltung

    static bool NurRoot(Aufruf a, string datei = "/etc/passwd")
    {
        if (a.Wer.IstRoot) return true;
        a.Err.Schreiben($"{a.Name}: Keine Berechtigung.\n{a.Name}: {datei} kann nicht gesperrt werden; versuchen Sie es später erneut.\n");
        return false;
    }

    static int NeueUid(Maschine m) => Math.Max(1000, m.PasswdLesen().Where(p => p.Uid >= 1000 && p.Uid < 60000).Select(p => p.Uid + 1).DefaultIfEmpty(1000).Max());
    static int NeueGid(Maschine m, bool system = false) => system
        ? m.GruppenLesen().Where(g => g.Gid >= 100 && g.Gid < 1000).Select(g => g.Gid + 1).DefaultIfEmpty(100).Max()
        : Math.Max(1000, m.GruppenLesen().Where(g => g.Gid >= 1000 && g.Gid < 60000).Select(g => g.Gid + 1).DefaultIfEmpty(1000).Max());

    static void HomeAnlegen(Maschine m, string home, string user, string gruppe)
    {
        if (m.Fs.Finden(home) is not null) return;
        m.Fs.Ordner(home, user, gruppe, 0b111_101_000);
        var skel = m.Fs.Finden("/etc/skel");
        if (skel is null) return;
        foreach (var k in skel.Kinder.Values)
        {
            var kopie = k.Klonen(null);
            foreach (var x in m.Fs.Alle(kopie)) { x.Besitzer = user; x.Gruppe = gruppe; }
            m.Fs.Einhaengen(m.Fs.Finden(home)!, kopie, k.Name);
        }
    }

    static int Useradd(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "sGgdcuUe", erlaubt: "mMrsGgdcuUN");
        if (o.Rest.Count != 1) { a.Err.Schreiben("Aufruf: useradd [Optionen] BENUTZER\n"); return 2; }
        if (!NurRoot(a)) return 1;
        var name = o.Rest[0];
        if (!Regex.IsMatch(name, "^[a-z_][a-z0-9_-]*$")) { a.Err.Schreiben($"useradd: Ungültiger Benutzername „{name}“\n"); return 3; }
        var m = a.M;
        if (m.Benutzer(name) is not null) { a.Err.Schreiben($"useradd: Benutzer „{name}“ existiert bereits\n"); return 9; }
        var gruppen = m.GruppenLesen();
        foreach (var g in (o.Wert('G') ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (!gruppen.Any(x => x.Name == g)) { a.Err.Schreiben($"useradd: Gruppe „{g}“ existiert nicht\n"); return 6; }
        bool system = o.Hat('r');
        int uid = int.TryParse(o.Wert('u'), out var u) ? u : system ? m.PasswdLesen().Where(p => p.Uid >= 100 && p.Uid < 1000).Select(p => p.Uid + 1).DefaultIfEmpty(100).Max() : NeueUid(m);
        int gid; string haupt;
        if (o.Wert('g') is { } gw)
        {
            var g = gruppen.FirstOrDefault(x => x.Name == gw || x.Gid.ToString() == gw);
            if (g is null) { a.Err.Schreiben($"useradd: Gruppe „{gw}“ existiert nicht\n"); return 6; }
            gid = g.Gid; haupt = g.Name;
        }
        else
        {
            if (gruppen.Any(x => x.Name == name)) { a.Err.Schreiben($"useradd: Gruppe {name} existiert bereits – wenn Sie diesen Benutzer zu dieser Gruppe hinzufügen wollen, verwenden Sie -g.\n"); return 9; }
            gid = gruppen.Any(x => x.Gid == uid) ? NeueGid(m, system) : uid; haupt = name;
            gruppen.Add(new Maschine.GruppenZeile(name, gid, new()));
        }
        foreach (var g in (o.Wert('G') ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var gz = gruppen.First(x => x.Name == g);
            if (!gz.Mitglieder.Contains(name)) gz.Mitglieder.Add(name);
        }
        m.GruppenSchreiben(gruppen);
        var home = o.Wert('d') ?? "/home/" + name;
        var shell = o.Wert('s') ?? "/bin/sh";
        var l = m.PasswdLesen();
        l.Add(new Maschine.PasswdZeile(name, uid, gid, o.Wert('c') ?? "", home, shell));
        m.PasswdSchreiben(l);
        if (o.Hat('m') && !system) HomeAnlegen(m, home, name, haupt);
        Protokoll.Auth(m, $"useradd[2511]: new user: name={name}, UID={uid}, GID={gid}, home={home}, shell={shell}, from=/dev/pts/0");
        return 0;
    }

    static int Adduser(Aufruf a)
    {
        var args = a.Args.Where(x => !x.StartsWith("--")).ToList();
        if (a.Args.Contains("--group") || a.Args.Contains("--system") && args.Count == 1 && a.Name == "addgroup") return Groupadd(a);
        if (args.Count == 2)
        {
            // adduser BENUTZER GRUPPE
            if (!NurRoot(a, "/etc/group")) return 1;
            var b = a.M.Benutzer(args[0]);
            if (b is null) { a.Err.Schreiben($"adduser: Der Benutzer „{args[0]}“ existiert nicht.\n"); return 1; }
            var gruppen = a.M.GruppenLesen();
            var g = gruppen.FirstOrDefault(x => x.Name == args[1]);
            if (g is null) { a.Err.Schreiben($"adduser: Die Gruppe „{args[1]}“ existiert nicht.\n"); return 1; }
            a.Zeile($"Benutzer „{args[0]}“ wird der Gruppe „{args[1]}“ hinzugefügt …");
            if (!g.Mitglieder.Contains(args[0])) g.Mitglieder.Add(args[0]);
            a.M.GruppenSchreiben(gruppen);
            a.Zeile("Fertig.");
            return 0;
        }
        if (args.Count != 1) { a.Err.Schreiben("adduser: Es muss genau ein Name angegeben werden.\n"); return 1; }
        if (!NurRoot(a)) return 1;
        var name = args[0];
        if (a.M.Benutzer(name) is not null) { a.Err.Schreiben($"adduser: Der Benutzer „{name}“ existiert bereits.\n"); return 1; }
        var neu = new Aufruf { Sh = a.Sh, Name = "useradd", Args = new() { "-m", "-s", "/bin/bash", name }, Aus = new Puffer(), Err = a.Err };
        int st = Useradd(neu);
        if (st != 0) return st;
        var p = a.M.PasswdLesen().First(x => x.Name == name);
        a.Zeile($"Benutzer „{name}“ wird hinzugefügt …");
        a.Zeile($"Neue Gruppe „{name}“ ({p.Gid}) wird hinzugefügt …");
        a.Zeile($"Neuer Benutzer „{name}“ ({p.Uid}) mit Gruppe „{name} ({p.Gid})“ wird hinzugefügt …");
        a.Zeile($"Persönlicher Ordner „/home/{name}“ wird erstellt …");
        a.Zeile("Dateien werden von „/etc/skel“ kopiert …");
        a.Zeile("(LinuxLab: Passwort und Zusatzangaben werden übersprungen. Setze das Passwort mit: sudo passwd " + name + ")");
        return 0;
    }

    static int Usermod(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "GgsdlcueU", erlaubt: "aGgsdlcmuLU");
        if (o.Rest.Count != 1) { a.Err.Schreiben("Aufruf: usermod [Optionen] BENUTZER\n"); return 2; }
        if (!NurRoot(a)) return 1;
        var name = o.Rest[0];
        var m = a.M;
        var l = m.PasswdLesen();
        var p = l.FirstOrDefault(x => x.Name == name);
        if (p is null) { a.Err.Schreiben($"usermod: Benutzer „{name}“ existiert nicht\n"); return 6; }
        var gruppen = m.GruppenLesen();
        if (o.Wert('G') is { } gl)
        {
            var neu = gl.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (var g in neu) if (!gruppen.Any(x => x.Name == g)) { a.Err.Schreiben($"usermod: Gruppe „{g}“ existiert nicht\n"); return 6; }
            if (!o.Hat('a')) foreach (var g in gruppen) g.Mitglieder.Remove(name);
            foreach (var g in neu) { var gz = gruppen.First(x => x.Name == g); if (!gz.Mitglieder.Contains(name)) gz.Mitglieder.Add(name); }
        }
        else if (o.Hat('a')) { a.Err.Schreiben("usermod: -a kann nur zusammen mit der Option -G verwendet werden\n"); return 2; }
        int gid = p.Gid;
        if (o.Wert('g') is { } gw)
        {
            var g = gruppen.FirstOrDefault(x => x.Name == gw || x.Gid.ToString() == gw);
            if (g is null) { a.Err.Schreiben($"usermod: Gruppe „{gw}“ existiert nicht\n"); return 6; }
            gid = g.Gid;
        }
        var home = p.Home;
        if (o.Wert('d') is { } d)
        {
            if (o.Hat('m') && m.Fs.Finden(p.Home) is { } alt && m.Fs.Finden(d) is null)
            {
                var (el, nn) = m.Fs.ElternUndName(d, null);
                alt.Eltern!.Kinder.Remove(alt.Name);
                m.Fs.Einhaengen(el, alt, nn);
            }
            home = d;
        }
        var neuName = o.Wert('l') ?? name;
        if (neuName != name)
        {
            if (l.Any(x => x.Name == neuName)) { a.Err.Schreiben($"usermod: Benutzer „{neuName}“ existiert bereits\n"); return 9; }
            foreach (var g in gruppen) { int i = g.Mitglieder.IndexOf(name); if (i >= 0) g.Mitglieder[i] = neuName; }
            foreach (var k in m.Fs.Alle(m.Fs.Wurzel)) if (k.Besitzer == name) k.Besitzer = neuName;
        }
        m.GruppenSchreiben(gruppen);
        var shell = o.Wert('s') ?? p.Shell;
        l[l.IndexOf(p)] = p with { Name = neuName, Gid = gid, Shell = shell, Home = home, Info = o.Wert('c') ?? p.Info };
        m.PasswdSchreiben(l);
        if (o.Hat('L')) SchattenSetzen(m, neuName, sperren: true);
        if (o.Hat('U')) SchattenSetzen(m, neuName, sperren: false);
        return 0;
    }

    /// <summary>Sperrt oder entsperrt ein Konto in /etc/shadow (Ausrufezeichen vor dem Hash).</summary>
    public static void SchattenSetzen(Maschine m, string name, bool? sperren = null, bool passwort = false)
    {
        var k = m.Fs.Finden("/etc/shadow");
        if (k is null) return;
        var zeilen = Werkzeug.Zeilen(k.Inhalt);
        bool gefunden = false;
        for (int i = 0; i < zeilen.Count; i++)
        {
            var t = zeilen[i].Split(':');
            if (t[0] != name || t.Length < 2) continue;
            gefunden = true;
            if (passwort) t[1] = "$y$j9T$" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..22].ToLowerInvariant();
            if (sperren == true && !t[1].StartsWith('!')) t[1] = "!" + t[1];
            if (sperren == false && t[1].StartsWith('!')) t[1] = t[1][1..];
            zeilen[i] = string.Join(':', t);
        }
        if (!gefunden) zeilen.Add($"{name}:{(passwort ? "$y$j9T$" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..22].ToLowerInvariant() : "!")}:20430:0:99999:7:::");
        k.Inhalt = string.Concat(zeilen.Select(z => z + "\n"));
    }

    static int Userdel(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "rf");
        bool entfernen = o.Hat('r') || o.HatLang("remove-home");
        if (o.Rest.Count != 1) { a.Err.Schreiben($"Aufruf: {a.Name} [Optionen] BENUTZER\n"); return 2; }
        if (!NurRoot(a)) return 1;
        var name = o.Rest[0];
        var m = a.M;
        var l = m.PasswdLesen();
        var p = l.FirstOrDefault(x => x.Name == name);
        if (p is null) { a.Err.Schreiben(a.Name == "deluser" ? $"deluser: Der Benutzer „{name}“ existiert nicht.\n" : $"userdel: Benutzer „{name}“ existiert nicht\n"); return 6; }
        if (p.Uid == 0) { a.Err.Schreiben("userdel: root kann nicht gelöscht werden\n"); return 8; }
        if (m.Prozesse.Any(x => x.Benutzer == name) && !o.Hat('f')) { a.Err.Schreiben($"userdel: Benutzer {name} wird gerade von Prozess {m.Prozesse.First(x => x.Benutzer == name).Pid} verwendet\n"); return 8; }
        l.Remove(p);
        m.PasswdSchreiben(l);
        var gruppen = m.GruppenLesen();
        foreach (var g in gruppen) g.Mitglieder.Remove(name);
        gruppen.RemoveAll(g => g.Name == name && g.Gid == p.Gid && g.Mitglieder.Count == 0 && !l.Any(x => x.Gid == g.Gid));
        m.GruppenSchreiben(gruppen);
        if (m.Fs.Finden("/etc/shadow") is { } sh) sh.Inhalt = string.Concat(Werkzeug.Zeilen(sh.Inhalt).Where(z => z.Split(':')[0] != name).Select(z => z + "\n"));
        if (entfernen)
        {
            if (m.Fs.Finden(p.Home) is { } h && h.Eltern is not null) h.Eltern.Kinder.Remove(h.Name);
            if (m.Fs.Finden("/var/mail/" + name) is { } mail) mail.Eltern!.Kinder.Remove(mail.Name);
        }
        if (a.Name == "deluser") { a.Zeile($"Benutzer „{name}“ wird entfernt …"); a.Zeile("Fertig."); }
        Protokoll.Auth(m, $"userdel[2533]: delete user '{name}'");
        return 0;
    }

    static int Groupadd(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args.Where(x => x != "--group" && x != "--system").ToList(), mitWert: "g", erlaubt: "grf");
        if (o.Rest.Count != 1) { a.Err.Schreiben($"Aufruf: {a.Name} [Optionen] GRUPPE\n"); return 2; }
        if (!NurRoot(a, "/etc/group")) return 1;
        var name = o.Rest[0];
        if (!Regex.IsMatch(name, "^[a-z_][a-z0-9_-]*$")) { a.Err.Schreiben($"{a.Name}: „{name}“ ist kein gültiger Gruppenname\n"); return 3; }
        var gruppen = a.M.GruppenLesen();
        if (gruppen.Any(g => g.Name == name)) { if (o.Hat('f')) return 0; a.Err.Schreiben($"{a.Name}: Gruppe „{name}“ existiert bereits.\n"); return 9; }
        int gid = int.TryParse(o.Wert('g'), out var g2) ? g2 : NeueGid(a.M, o.Hat('r') || a.Args.Contains("--system"));
        if (gruppen.Any(g => g.Gid == gid)) { a.Err.Schreiben($"{a.Name}: GID „{gid}“ existiert bereits\n"); return 4; }
        gruppen.Add(new Maschine.GruppenZeile(name, gid, new()));
        a.M.GruppenSchreiben(gruppen);
        if (a.Name == "addgroup") { a.Zeile($"Gruppe „{name}“ (GID {gid}) wird hinzugefügt …"); a.Zeile("Fertig."); }
        return 0;
    }

    static int Groupdel(Aufruf a)
    {
        if (a.Args.Count != 1) { a.Err.Schreiben($"Aufruf: {a.Name} GRUPPE\n"); return 2; }
        if (!NurRoot(a, "/etc/group")) return 1;
        var name = a.Args[0];
        var gruppen = a.M.GruppenLesen();
        var g = gruppen.FirstOrDefault(x => x.Name == name);
        if (g is null) { a.Err.Schreiben($"{a.Name}: Gruppe „{name}“ existiert nicht\n"); return 6; }
        var nutzer = a.M.PasswdLesen().FirstOrDefault(p => p.Gid == g.Gid);
        if (nutzer is not null) { a.Err.Schreiben($"{a.Name}: Die primäre Gruppe des Benutzers „{nutzer.Name}“ kann nicht entfernt werden.\n"); return 8; }
        gruppen.Remove(g);
        a.M.GruppenSchreiben(gruppen);
        return 0;
    }

    static int Gpasswd(Aufruf a)
    {
        if (a.Args.Count != 3 || a.Args[0] is not ("-a" or "-d")) { a.Err.Schreiben("Aufruf: gpasswd [-a BENUTZER | -d BENUTZER] GRUPPE\n"); return 2; }
        if (!NurRoot(a, "/etc/group")) return 1;
        var (op, user, gruppe) = (a.Args[0], a.Args[1], a.Args[2]);
        if (a.M.Benutzer(user) is null) { a.Err.Schreiben($"gpasswd: Benutzer „{user}“ existiert nicht\n"); return 3; }
        var gruppen = a.M.GruppenLesen();
        var g = gruppen.FirstOrDefault(x => x.Name == gruppe);
        if (g is null) { a.Err.Schreiben($"gpasswd: Gruppe „{gruppe}“ existiert nicht in /etc/group\n"); return 3; }
        if (op == "-a") { if (!g.Mitglieder.Contains(user)) g.Mitglieder.Add(user); a.Zeile($"Benutzer {user} wird zur Gruppe {gruppe} hinzugefügt"); }
        else
        {
            if (!g.Mitglieder.Remove(user)) { a.Err.Schreiben($"gpasswd: Benutzer „{user}“ ist kein Mitglied von „{gruppe}“\n"); return 3; }
            a.Zeile($"Benutzer {user} wird aus der Gruppe {gruppe} entfernt");
        }
        a.M.GruppenSchreiben(gruppen);
        return 0;
    }

    static int Passwd(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, erlaubt: "ludSe");
        var name = o.Rest.FirstOrDefault() ?? a.Wer.Name;
        if (name != a.Wer.Name && !a.Wer.IstRoot) { a.Err.Schreiben($"passwd: Sie dürfen das Passwort für „{name}“ nicht anzeigen oder ändern.\n"); return 1; }
        if (a.M.Benutzer(name) is null) { a.Err.Schreiben($"passwd: Benutzer „{name}“ existiert nicht\n"); return 1; }
        var schatten = Werkzeug.Zeilen(a.M.Fs.Finden("/etc/shadow")?.Inhalt ?? "").FirstOrDefault(z => z.Split(':')[0] == name);
        if (o.Hat('S'))
        {
            var hash = schatten?.Split(':').ElementAtOrDefault(1) ?? "!";
            a.Zeile($"{name} {(hash.StartsWith('!') ? "L" : hash is "" or "*" ? "NP" : "P")} 2026-12-08 0 99999 7 -1");
            return 0;
        }
        if ((o.Hat('l') || o.Hat('u') || o.Hat('e') || o.Hat('d')) && !a.Wer.IstRoot) { a.Err.Schreiben("passwd: Keine Berechtigung.\n"); return 1; }
        if (o.Hat('l')) { SchattenSetzen(a.M, name, sperren: true); a.Zeile("passwd: Passwortablauf-Informationen geändert."); return 0; }
        if (o.Hat('u')) { SchattenSetzen(a.M, name, sperren: false); a.Zeile("passwd: Passwortablauf-Informationen geändert."); return 0; }
        if (o.Hat('e')) { a.Zeile("passwd: Passwortablauf-Informationen geändert."); return 0; }
        SchattenSetzen(a.M, name, sperren: false, passwort: true);
        a.M.PasswortGesetzt.Add(name);
        a.Zeile("Neues Passwort: ");
        a.Zeile("Geben Sie das neue Passwort erneut ein: ");
        a.Zeile("passwd: Passwort erfolgreich geändert");
        a.Zeile("(LinuxLab: Die Passworteingabe wird simuliert.)");
        return 0;
    }
}
