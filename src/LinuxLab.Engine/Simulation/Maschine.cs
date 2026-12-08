using System.Text;
using System.Text.Json;

namespace LinuxLab.Engine.Simulation;

public sealed class Benutzerkontext
{
    public string Name { get; init; } = "user";
    public int Uid { get; init; } = 1000;
    public int Gid { get; init; } = 1000;
    public string Hauptgruppe { get; init; } = "user";
    public HashSet<string> Gruppen { get; init; } = new();
    public string Home { get; init; } = "/home/user";
    public string Shell { get; init; } = "/bin/bash";
    public bool IstRoot => Uid == 0;
}

public sealed class Prozess
{
    public int Pid { get; set; }
    public string Benutzer { get; set; } = "root";
    public string Befehl { get; set; } = "";
    public double Cpu { get; set; }
    public double Speicher { get; set; }
    public string Terminal { get; set; } = "?";
    public string Start { get; set; } = "08:30";
    public string Zustand { get; set; } = "S";
    /// <summary>Reagiert nicht auf SIGTERM (nur kill -9 beendet ihn).</summary>
    public bool Haengt { get; set; }
    public string Dienst { get; set; } = "";
    public int Nice { get; set; }
    public int Job { get; set; }
    public Prozess Klonen() => (Prozess)MemberwiseClone();
}

public sealed class Dienst
{
    public string Name { get; set; } = "";
    public string Beschreibung { get; set; } = "";
    public bool Aktiv { get; set; }
    public bool Aktiviert { get; set; }
    public string Programm { get; set; } = "";
    public int Port { get; set; }
    public string Paket { get; set; } = "";
    public bool Fehlerhaft { get; set; }
    public List<string> Protokoll { get; set; } = new();
    public Dienst Klonen() { var d = (Dienst)MemberwiseClone(); d.Protokoll = new List<string>(Protokoll); return d; }
}

public sealed class Paket
{
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string Beschreibung { get; init; } = "";
    public string[] Programme { get; init; } = Array.Empty<string>();
    public string Dienst { get; init; } = "";
    public int Port { get; init; }
    public int GroesseKb { get; init; } = 512;
}

public sealed class Netzhost
{
    public string Name { get; set; } = "";
    public string Ip { get; set; } = "";
    public bool Erreichbar { get; set; } = true;
    public double Ms { get; set; } = 0.5;
    /// <summary>Optional: Inhalt, den curl/wget von http://name/ bekommt.</summary>
    public string Webseite { get; set; } = "";
    public Netzhost Klonen() => (Netzhost)MemberwiseClone();
}

/// <summary>Ein simulierter Linux-Rechner: Dateisystem, Benutzer, Prozesse, Dienste, Pakete und Netz.</summary>
public sealed class Maschine
{
    public Dateisystem Fs { get; private set; } = new();
    public List<Prozess> Prozesse { get; private set; } = new();
    public SortedDictionary<string, Dienst> Dienste { get; private set; } = new(StringComparer.Ordinal);
    public SortedSet<string> Installiert { get; private set; } = new(StringComparer.Ordinal);
    public List<Netzhost> Hosts { get; private set; } = new();
    public Dictionary<string, Maschine> Fernrechner { get; private set; } = new(StringComparer.Ordinal);
    public string Ip { get; set; } = "192.168.1.20";
    public string Gateway { get; set; } = "192.168.1.1";
    public string Schnittstelle { get; set; } = "enp0s3";
    public bool NetzAn { get; set; } = true;
    public int NaechstePid { get; set; } = 2400;
    /// <summary>Passwörter (nur „gesetzt“ oder nicht), kein Klartext.</summary>
    public HashSet<string> PasswortGesetzt { get; private set; } = new(StringComparer.Ordinal);
    public bool AptAktualisiert { get; set; }
    /// <summary>false beim Prüfen: Ausgaben werden wie in einer Pipe formatiert (eine Zeile pro Eintrag).</summary>
    public bool Interaktiv { get; set; } = true;

    public string Hostname => (Fs.Finden("/etc/hostname")?.Inhalt ?? "linuxlab").Trim();

    public Maschine Klonen()
    {
        var m = new Maschine
        {
            Fs = Fs.Klonen(),
            Prozesse = Prozesse.Select(p => p.Klonen()).ToList(),
            Dienste = new SortedDictionary<string, Dienst>(Dienste.ToDictionary(d => d.Key, d => d.Value.Klonen()), StringComparer.Ordinal),
            Installiert = new SortedSet<string>(Installiert, StringComparer.Ordinal),
            Hosts = Hosts.Select(h => h.Klonen()).ToList(),
            Ip = Ip, Gateway = Gateway, Schnittstelle = Schnittstelle, NetzAn = NetzAn, NaechstePid = NaechstePid,
            PasswortGesetzt = new HashSet<string>(PasswortGesetzt, StringComparer.Ordinal),
            AptAktualisiert = AptAktualisiert, Interaktiv = Interaktiv,
        };
        foreach (var (n, r) in Fernrechner) m.Fernrechner[n] = r.Klonen();
        return m;
    }

    // ---------------- Benutzer und Gruppen (Quelle: /etc/passwd und /etc/group) ----------------

    public sealed record PasswdZeile(string Name, int Uid, int Gid, string Info, string Home, string Shell);
    public sealed record GruppenZeile(string Name, int Gid, List<string> Mitglieder);

    public List<PasswdZeile> PasswdLesen()
    {
        var l = new List<PasswdZeile>();
        foreach (var z in (Fs.Finden("/etc/passwd")?.Inhalt ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = z.Split(':');
            if (t.Length < 7) continue;
            l.Add(new PasswdZeile(t[0], int.TryParse(t[2], out var u) ? u : 0, int.TryParse(t[3], out var g) ? g : 0, t[4], t[5], t[6]));
        }
        return l;
    }

    public List<GruppenZeile> GruppenLesen()
    {
        var l = new List<GruppenZeile>();
        foreach (var z in (Fs.Finden("/etc/group")?.Inhalt ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = z.Split(':');
            if (t.Length < 4) continue;
            l.Add(new GruppenZeile(t[0], int.TryParse(t[2], out var g) ? g : 0, t[3].Split(',', StringSplitOptions.RemoveEmptyEntries).ToList()));
        }
        return l;
    }

    public void PasswdSchreiben(List<PasswdZeile> l) =>
        Fs.Finden("/etc/passwd")!.Inhalt = string.Concat(l.Select(p => $"{p.Name}:x:{p.Uid}:{p.Gid}:{p.Info}:{p.Home}:{p.Shell}\n"));

    public void GruppenSchreiben(List<GruppenZeile> l) =>
        Fs.Finden("/etc/group")!.Inhalt = string.Concat(l.Select(g => $"{g.Name}:x:{g.Gid}:{string.Join(',', g.Mitglieder)}\n"));

    public Benutzerkontext? Benutzer(string name)
    {
        var p = PasswdLesen().FirstOrDefault(x => x.Name == name);
        if (p is null) return null;
        var gruppen = GruppenLesen();
        var haupt = gruppen.FirstOrDefault(g => g.Gid == p.Gid)?.Name ?? p.Gid.ToString();
        var set = new HashSet<string>(StringComparer.Ordinal) { haupt };
        foreach (var g in gruppen) if (g.Mitglieder.Contains(name)) set.Add(g.Name);
        return new Benutzerkontext { Name = p.Name, Uid = p.Uid, Gid = p.Gid, Hauptgruppe = haupt, Gruppen = set, Home = p.Home, Shell = p.Shell };
    }

    public bool GruppeExistiert(string name) => GruppenLesen().Any(g => g.Name == name);

    // ---------------- Prozesse ----------------

    public Prozess ProzessStarten(string benutzer, string befehl, double cpu = 0.0, double mem = 0.1, string tty = "?", string dienst = "", bool haengt = false)
    {
        var p = new Prozess { Pid = NaechstePid, Benutzer = benutzer, Befehl = befehl, Cpu = cpu, Speicher = mem, Terminal = tty, Dienst = dienst, Haengt = haengt, Start = "09:15" };
        NaechstePid += 7;
        Prozesse.Add(p);
        return p;
    }

    public void DienstStarten(Dienst d)
    {
        if (d.Aktiv) return;
        d.Aktiv = true;
        ProzessStarten("root", d.Programm, 0.0, 0.4, "?", d.Name);
        d.Protokoll.Add($"Dez 08 09:15:00 {Hostname} systemd[1]: Started {d.Beschreibung}.");
    }

    public void DienstStoppen(Dienst d)
    {
        if (!d.Aktiv) return;
        d.Aktiv = false;
        Prozesse.RemoveAll(p => p.Dienst == d.Name);
        d.Protokoll.Add($"Dez 08 09:15:00 {Hostname} systemd[1]: Stopped {d.Beschreibung}.");
    }

    public Netzhost? HostSuchen(string name)
    {
        // /etc/hosts hat Vorrang (wie bei echtem Linux mit „files dns“)
        foreach (var z in (Fs.Finden("/etc/hosts")?.Inhalt ?? "").Split('\n'))
        {
            var t = z.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 2 || t[0].StartsWith('#')) continue;
            if (t.Skip(1).Contains(name))
            {
                var bekannt = Hosts.FirstOrDefault(h => h.Ip == t[0]);
                return new Netzhost { Name = name, Ip = t[0], Erreichbar = bekannt?.Erreichbar ?? (t[0].StartsWith("127.") || t[0] == Ip), Ms = bekannt?.Ms ?? 0.05, Webseite = bekannt?.Webseite ?? "" };
            }
        }
        var h = Hosts.FirstOrDefault(x => x.Name == name || x.Ip == name);
        if (h is not null) return h;
        if (System.Net.IPAddress.TryParse(name, out _) && name.Count(c => c == '.') == 3)
            return new Netzhost { Name = name, Ip = name, Erreichbar = false };
        return null;
    }
}

/// <summary>Einfaches Archivformat für tar in der Simulation (Inhalt bleibt lesbar und testbar).</summary>
public static class Archiv
{
    public const string Kennung = "\u0001LXTAR1\n";

    public sealed record Eintrag(string Pfad, bool Ordner, string Inhalt, int Modus, string Besitzer, string Gruppe);

    public static string Packen(IEnumerable<Eintrag> e, bool gz) =>
        Kennung + (gz ? "gz\n" : "tar\n") + JsonSerializer.Serialize(e.ToList());

    public static (List<Eintrag> eintraege, bool gz)? Entpacken(string inhalt)
    {
        if (!inhalt.StartsWith(Kennung, StringComparison.Ordinal)) return null;
        var rest = inhalt[Kennung.Length..];
        int nl = rest.IndexOf('\n');
        if (nl < 0) return null;
        try { return (JsonSerializer.Deserialize<List<Eintrag>>(rest[(nl + 1)..]) ?? new(), rest[..nl] == "gz"); }
        catch (JsonException) { return null; }
    }

    public static long Groesse(string inhalt)
    {
        var a = Entpacken(inhalt);
        if (a is null) return Encoding.UTF8.GetByteCount(inhalt);
        long roh = 10240 + a.Value.eintraege.Sum(e => 512 + (long)Math.Ceiling(Encoding.UTF8.GetByteCount(e.Inhalt) / 512.0) * 512);
        return a.Value.gz ? Math.Max(120, roh / 9 + a.Value.eintraege.Sum(e => (long)Encoding.UTF8.GetByteCount(e.Inhalt) / 3)) : roh;
    }
}
