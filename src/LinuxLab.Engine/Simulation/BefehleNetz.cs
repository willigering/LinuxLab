using System.Globalization;
using System.Text.RegularExpressions;

namespace LinuxLab.Engine.Simulation;

public static class BefehleNetz
{
    public static void Registrieren(Dictionary<string, Func<Aufruf, int>> d)
    {
        d["ip"] = Ip; d["ping"] = Ping; d["ss"] = Ss; d["netstat"] = Ss; d["curl"] = Curl; d["wget"] = Wget; d["ssh"] = Ssh; d["scp"] = Scp;
        d["host"] = Host; d["nslookup"] = Host; d["dig"] = Host; d["ifconfig"] = Ifconfig; d["route"] = a => { a.Zeile($"Kernel-IP-Routentabelle\nZiel            Router          Genmask         Flags Metric Ref    Use Iface\n0.0.0.0         {a.M.Gateway,-15} 0.0.0.0         UG    100    0        0 {a.M.Schnittstelle}\n192.168.1.0     0.0.0.0         255.255.255.0   U     100    0        0 {a.M.Schnittstelle}"); return 0; };
        d["traceroute"] = Traceroute; d["ssh-keygen"] = SshKeygen; d["ssh-copy-id"] = SshCopyId;
    }

    static int Ip(Aufruf a)
    {
        var args = a.Args.Where(x => x is not "-br" and not "-c" and not "-4").ToList();
        bool kurz = a.Args.Contains("-br");
        var m = a.M;
        string obj = args.FirstOrDefault() ?? "";
        if (obj.Length >= 1)
            foreach (var voll in new[] { "address", "route", "link", "neighbour" })
                if (voll.StartsWith(obj) && obj != voll[..1]) { obj = voll; break; }
        if (obj == "neighbour") obj = "neigh";
        if (obj is "a" or "addr" or "address" || obj == "")
        {
            if (obj == "") { a.Err.Schreiben("Aufruf: ip [ OPTIONEN ] OBJEKT { BEFEHL | help }\n       OBJEKT := { address | link | route | neigh }\n"); return 255; }
            if (kurz) { a.Zeile("lo               UNKNOWN        127.0.0.1/8 ::1/128"); a.Zeile($"{m.Schnittstelle,-16} {(m.NetzAn ? "UP     " : "DOWN   "),-14} {(m.NetzAn ? m.Ip + "/24 fe80::a00:27ff:fe4e:66a1/64" : "")}"); return 0; }
            a.Zeile("1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN group default qlen 1000\n    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00\n    inet 127.0.0.1/8 scope host lo\n       valid_lft forever preferred_lft forever");
            a.Zeile($"2: {m.Schnittstelle}: <BROADCAST,MULTICAST{(m.NetzAn ? ",UP,LOWER_UP" : "")}> mtu 1500 qdisc fq_codel state {(m.NetzAn ? "UP" : "DOWN")} group default qlen 1000\n    link/ether 08:00:27:4e:66:a1 brd ff:ff:ff:ff:ff:ff");
            if (m.NetzAn) a.Zeile($"    inet {m.Ip}/24 brd 192.168.1.255 scope global dynamic {m.Schnittstelle}\n       valid_lft 85314sec preferred_lft 85314sec\n    inet6 fe80::a00:27ff:fe4e:66a1/64 scope link\n       valid_lft forever preferred_lft forever");
            return 0;
        }
        if (obj is "r" or "route")
        {
            if (!m.NetzAn) return 0;
            a.Zeile($"default via {m.Gateway} dev {m.Schnittstelle} proto dhcp src {m.Ip} metric 100\n192.168.1.0/24 dev {m.Schnittstelle} proto kernel scope link src {m.Ip} metric 100");
            return 0;
        }
        if (obj is "l" or "link")
        {
            if (args.Count >= 4 && args[1] == "set")
            {
                if (!a.Wer.IstRoot) { a.Err.Schreiben("RTNETLINK answers: Operation not permitted\n"); return 2; }
                if (args[2] != m.Schnittstelle) { a.Err.Schreiben($"Cannot find device \"{args[2]}\"\n"); return 1; }
                m.NetzAn = args[3] == "up";
                return 0;
            }
            a.Zeile("1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN mode DEFAULT group default qlen 1000\n    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00");
            a.Zeile($"2: {m.Schnittstelle}: <BROADCAST,MULTICAST{(m.NetzAn ? ",UP,LOWER_UP" : "")}> mtu 1500 qdisc fq_codel state {(m.NetzAn ? "UP" : "DOWN")} mode DEFAULT group default qlen 1000\n    link/ether 08:00:27:4e:66:a1 brd ff:ff:ff:ff:ff:ff");
            return 0;
        }
        if (obj is "n" or "neigh") { a.Zeile($"{m.Gateway} dev {m.Schnittstelle} lladdr 52:54:00:12:35:02 REACHABLE"); return 0; }
        a.Err.Schreiben($"Objekt „{obj}“ ist unbekannt, versuchen Sie »ip help«.\n");
        return 1;
    }

    static int Ifconfig(Aufruf a)
    {
        var m = a.M;
        a.Zeile($"{m.Schnittstelle}: flags=4163<UP,BROADCAST,RUNNING,MULTICAST>  mtu 1500\n        inet {m.Ip}  netmask 255.255.255.0  broadcast 192.168.1.255\n        ether 08:00:27:4e:66:a1  txqueuelen 1000  (Ethernet)\n\nlo: flags=73<UP,LOOPBACK,RUNNING>  mtu 65536\n        inet 127.0.0.1  netmask 255.0.0.0\n        loop  txqueuelen 1000  (Lokale Schleife)");
        return 0;
    }

    static bool Lokal(Maschine m, string ip) => ip.StartsWith("127.") || ip == m.Ip || ip == "::1";

    static int Ping(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "cWiw", erlaubt: "cWiwq4");
        if (o.Rest.Count == 0) { a.Err.Schreiben("ping: Ziel-IP-Adresse erforderlich\n"); return 2; }
        var ziel = o.Rest[0];
        int n = int.TryParse(o.Wert('c'), out var c) ? Math.Clamp(c, 1, 20) : 4;
        var m = a.M;
        var h = ziel is "localhost" ? new Netzhost { Name = "localhost", Ip = "127.0.0.1", Ms = 0.03 } : m.HostSuchen(ziel);
        if (h is null) { a.Err.Schreiben($"ping: {ziel}: Temporärer Fehler bei der Namensauflösung\n"); return 2; }
        bool lok = Lokal(m, h.Ip);
        if (!m.NetzAn && !lok) { a.Err.Schreiben("ping: connect: Das Netzwerk ist nicht erreichbar\n"); return 2; }
        bool erreichbar = lok || h.Erreichbar;
        a.Zeile($"PING {h.Name} ({h.Ip}) 56(84) bytes of data.");
        if (!o.Hat('q'))
            for (int i = 1; i <= n; i++)
            {
                if (!erreichbar) continue;
                var ms = (h.Ms * (1 + (i % 3) * 0.07)).ToString("0.###", CultureInfo.InvariantCulture);
                a.Zeile($"64 bytes from {(h.Name == h.Ip ? h.Ip : h.Name + " (" + h.Ip + ")")}: icmp_seq={i} ttl={(lok ? 64 : 63)} time={ms} ms");
            }
        a.Zeile("");
        a.Zeile($"--- {h.Name} ping statistics ---");
        a.Zeile($"{n} packets transmitted, {(erreichbar ? n : 0)} received, {(erreichbar ? "0%" : "100%")} packet loss, time {(n - 1) * 1001}ms");
        if (erreichbar) a.Zeile($"rtt min/avg/max/mdev = {h.Ms.ToString("0.000", CultureInfo.InvariantCulture)}/{(h.Ms * 1.07).ToString("0.000", CultureInfo.InvariantCulture)}/{(h.Ms * 1.14).ToString("0.000", CultureInfo.InvariantCulture)}/0.021 ms");
        return erreichbar ? 0 : 1;
    }

    static int Traceroute(Aufruf a)
    {
        if (a.Args.Count == 0) return a.Fehler("Ziel fehlt", 2);
        var h = a.M.HostSuchen(a.Args[^1]);
        if (h is null) { a.Err.Schreiben($"{a.Args[^1]}: Name oder Dienst nicht bekannt\n"); return 2; }
        a.Zeile($"traceroute to {h.Name} ({h.Ip}), 30 hops max, 60 byte packets");
        a.Zeile($" 1  _gateway ({a.M.Gateway})  0.412 ms  0.388 ms  0.371 ms");
        a.Zeile(h.Erreichbar ? $" 2  {h.Name} ({h.Ip})  {h.Ms.ToString("0.000", CultureInfo.InvariantCulture)} ms" : " 2  * * *");
        return 0;
    }

    public static IEnumerable<(string proto, string adresse, int port, string prozess)> Lauscher(Maschine m)
    {
        foreach (var d in m.Dienste.Values.Where(d => d.Aktiv && d.Port > 0).OrderBy(d => d.Port))
        {
            var p = m.Prozesse.FirstOrDefault(x => x.Dienst == d.Name);
            string adr = d.Name == "mariadb" ? "127.0.0.1" : "0.0.0.0";
            yield return ("tcp", adr, d.Port, $"users:((\"{(p?.Befehl.Split(' ')[0].Split('/').Last().TrimEnd(':') ?? d.Name)}\",pid={p?.Pid ?? 0},fd=3))");
        }
        yield return ("udp", "127.0.0.53%lo", 53, "users:((\"systemd-resolve\",pid=512,fd=13))");
    }

    static int Ss(Aufruf a)
    {
        if (a.Name == "netstat" && !a.M.Installiert.Contains("net-tools")) { a.Err.Schreiben("netstat: Befehl nicht gefunden\n"); return 127; }
        var flags = string.Concat(a.Args.Where(x => x.StartsWith('-')).Select(x => x.TrimStart('-')));
        bool tcp = flags.Contains('t') || !flags.Contains('u'), udp = flags.Contains('u') || !flags.Contains('t');
        bool numerisch = flags.Contains('n'), prozesse = flags.Contains('p');
        string Port(int p) => numerisch ? p.ToString() : p switch { 22 => "ssh", 80 => "http", 443 => "https", 3306 => "mysql", 53 => "domain", _ => p.ToString() };
        if (a.Name == "netstat")
        {
            a.Zeile("Aktive Internetverbindungen (Nur Server)\nProto Recv-Q Send-Q Local Address           Foreign Address         State       PID/Program name");
            foreach (var l in Lauscher(a.M).Where(l => l.proto == "tcp" ? tcp : udp))
            {
                var pm = Regex.Match(l.prozess, "\"(.+?)\",pid=(\\d+)");
                a.Zeile($"{l.proto,-5} {0,6} {0,6} {(l.adresse.Split('%')[0] + ":" + Port(l.port)),-23} {(l.proto == "tcp" ? "0.0.0.0:*" : "0.0.0.0:*"),-23} {(l.proto == "tcp" ? "LISTEN" : ""),-11} {(prozesse && a.Wer.IstRoot ? pm.Groups[2].Value + "/" + pm.Groups[1].Value : "-")}");
            }
            return 0;
        }
        a.Zeile("Netid State  Recv-Q Send-Q Local Address:Port  Peer Address:Port Process");
        foreach (var l in Lauscher(a.M).Where(l => l.proto == "tcp" ? tcp : udp))
            a.Zeile($"{l.proto,-5} {(l.proto == "tcp" ? "LISTEN" : "UNCONN"),-6} 0      {(l.proto == "tcp" ? 511 : 0),-6} {(l.adresse + ":" + Port(l.port)),-19} {"0.0.0.0:*",-17} {(prozesse && a.Wer.IstRoot ? l.prozess : "")}");
        if (prozesse && !a.Wer.IstRoot) a.Err.Schreiben("(Prozessnamen sieht nur root – mit sudo ausführen)\n");
        return 0;
    }

    /// <summary>Liefert die Antwort eines Webservers oder null mit Fehlermeldung.</summary>
    static (int code, string body)? Abrufen(Aufruf a, string url, out string fehler, out int fehlerCode)
    {
        fehler = ""; fehlerCode = 0;
        var mu = Regex.Match(url, @"^(?:(https?)://)?([^/:]+)(?::(\d+))?(/.*)?$");
        if (!mu.Success) { fehler = "URL rejected: Malformed input to a URL function"; fehlerCode = 3; return null; }
        var host = mu.Groups[2].Value; int port = mu.Groups[3].Success ? int.Parse(mu.Groups[3].Value) : mu.Groups[1].Value == "https" ? 443 : 80;
        var pfad = mu.Groups[4].Success ? mu.Groups[4].Value : "/";
        var m = a.M;
        var h = host == "localhost" ? new Netzhost { Name = "localhost", Ip = "127.0.0.1" } : m.HostSuchen(host);
        if (h is null) { fehler = $"Could not resolve host: {host}"; fehlerCode = 6; return null; }
        if (Lokal(m, h.Ip))
        {
            var d = m.Dienste.Values.FirstOrDefault(x => x.Aktiv && x.Port == port);
            if (d is null || d.Name is "ssh" or "mariadb") { fehler = $"Failed to connect to {host} port {port} after 0 ms: Couldn't connect to server"; fehlerCode = 7; return null; }
            if (pfad == "/") pfad = "/index.html";
            var datei = m.Fs.Finden("/var/www/html" + pfad);
            if (datei is null && pfad == "/index.html") datei = m.Fs.Finden(d.Name == "nginx" ? "/var/www/html/index.nginx-debian.html" : "/var/www/html/index.html");
            if (datei is null || !datei.IstDatei) return (404, $"<html>\n<head><title>404 Not Found</title></head>\n<body>\n<center><h1>404 Not Found</h1></center>\n<hr><center>{(d.Name == "nginx" ? "nginx/1.24.0 (Ubuntu)" : "Apache/2.4.58 (Ubuntu)")}</center>\n</body>\n</html>\n");
            var www = new Benutzerkontext { Name = "www-data", Uid = 33, Gid = 33, Hauptgruppe = "www-data", Gruppen = new() { "www-data" } };
            if (!Dateisystem.Darf(datei, www, Zugriff.Lesen)) return (403, "<html>\n<head><title>403 Forbidden</title></head>\n<body>\n<center><h1>403 Forbidden</h1></center>\n</body>\n</html>\n");
            return (200, datei.Inhalt);
        }
        if (!m.NetzAn) { fehler = $"Could not resolve host: {host}"; fehlerCode = 6; return null; }
        if (!h.Erreichbar || h.Webseite == "") { fehler = $"Failed to connect to {host} port {port} after 3002 ms: Couldn't connect to server"; fehlerCode = 7; return null; }
        return (200, h.Webseite);
    }

    static int Curl(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "oXHdw", erlaubt: "oOIisSLfvkXHdw");
        if (o.HatLang("head")) o.Flags.Add('I');
        if (o.HatLang("silent")) o.Flags.Add('s');
        if (o.HatLang("location")) o.Flags.Add('L');
        if (o.HatLang("include")) o.Flags.Add('i');
        if (o.HatLang("fail")) o.Flags.Add('f');
        var url = o.Rest.FirstOrDefault();
        if (url is null) { a.Err.Schreiben("curl: try 'curl --help' or 'curl --manual' for more information\n"); return 2; }
        var r = Abrufen(a, url, out var fehler, out var code);
        if (r is null) { if (!o.Hat('s') || o.Hat('S')) a.Err.Schreiben($"curl: ({code}) {fehler}\n"); return code; }
        var (status, body) = r.Value;
        string kopf = $"HTTP/1.1 {status} {(status == 200 ? "OK" : status == 404 ? "Not Found" : "Forbidden")}\nServer: {(url.Contains("localhost") || url.Contains("127.0.0.1") ? (a.M.Dienste.Values.FirstOrDefault(d => d.Aktiv && d.Port == 80)?.Name == "nginx" ? "nginx/1.24.0 (Ubuntu)" : "Apache/2.4.58 (Ubuntu)") : "nginx")}\nDate: Tue, 08 Dec 2026 08:15:00 GMT\nContent-Type: text/html\nContent-Length: {System.Text.Encoding.UTF8.GetByteCount(body)}\n\n";
        if (o.Hat('I')) { a.Text(kopf); return 0; }
        if (o.Hat('f') && status >= 400) { if (!o.Hat('s')) a.Err.Schreiben($"curl: (22) The requested URL returned error: {status}\n"); return 22; }
        var inhalt = (o.Hat('i') ? kopf : "") + body;
        string? ziel = o.Wert('o') ?? (o.Hat('O') ? (url.TrimEnd('/').Split('/').Last() is { } n && n.Contains('.') ? n : "index.html") : null);
        if (ziel is not null)
        {
            try { a.M.Fs.DateiSchreiben(a.Pfad(ziel), body, a.Wer, false, a.Sh.Umask); }
            catch (DateiFehler e) { a.Err.Schreiben($"curl: (23) Failure writing output to destination: {ziel}: {e.Message}\n"); return 23; }
            if (!o.Hat('s')) a.Err.Schreiben($"  % Total    % Received % Xferd  Average Speed   Time\n100  {body.Length,5}  100  {body.Length,5}    0     0   512k      0 --:--:--\n");
        }
        else a.Text(inhalt);
        if (o.Wert('w') is { } w) a.Text(w.Replace("%{http_code}", status.ToString()).Replace("\\n", "\n"));
        return 0;
    }

    static int Wget(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "O", erlaubt: "qO");
        var url = o.Rest.FirstOrDefault();
        if (url is null) { a.Err.Schreiben("wget: URL fehlt\n"); return 1; }
        var r = Abrufen(a, url, out var fehler, out var code);
        if (r is null) { a.Err.Schreiben($"wget: {(code == 6 ? "Rechnername nicht auflösbar" : "Verbindung fehlgeschlagen")} – {fehler}\n"); return 4; }
        var (status, body) = r.Value;
        if (status >= 400) { a.Err.Schreiben($"FEHLER {status}: {(status == 404 ? "Not Found" : "Forbidden")}.\n"); return 8; }
        var ziel = o.Wert('O') ?? (url.TrimEnd('/').Split('/').Last() is { } n && n.Contains('.') && !n.Contains(':') && url.Count(c => c == '/') > 2 ? n : "index.html");
        if (ziel == "-") { a.Text(body); return 0; }
        if (a.M.Fs.Finden(a.Pfad(ziel)) is not null && o.Wert('O') is null) { int i = 1; while (a.M.Fs.Finden(a.Pfad(ziel + "." + i)) is not null) i++; ziel += "." + i; }
        try { a.M.Fs.DateiSchreiben(a.Pfad(ziel), body, a.Wer, false, a.Sh.Umask); }
        catch (DateiFehler e) { a.Err.Schreiben($"{ziel}: {e.Message}\n"); return 3; }
        if (!o.Hat('q')) a.Err.Schreiben($"--2026-12-08 09:15:00--  {url}\nHTTP-Anforderung gesendet, auf Antwort wird gewartet … 200 OK\nLänge: {body.Length} [text/html]\nWird in »{ziel}« gespeichert.\n\n»{ziel}« gespeichert [{body.Length}/{body.Length}]\n");
        return 0;
    }

    static int Host(Aufruf a)
    {
        var name = a.Args.FirstOrDefault(x => !x.StartsWith('-') && !x.StartsWith('+'));
        if (name is null) return a.Fehler("Name fehlt", 1);
        var h = a.M.HostSuchen(name);
        if (h is null || h.Name == h.Ip && !a.M.Hosts.Any(x => x.Ip == name)) { a.Err.Schreiben(a.Name == "host" ? $"Host {name} not found: 3(NXDOMAIN)\n" : $"** server can't find {name}: NXDOMAIN\n"); return 1; }
        if (a.Name == "host") a.Zeile($"{name} has address {h.Ip}");
        else if (a.Name == "dig") { if (a.Args.Contains("+short")) a.Zeile(h.Ip); else a.Zeile($";; ANSWER SECTION:\n{name}.\t\t300\tIN\tA\t{h.Ip}"); }
        else a.Zeile($"Server:\t\t127.0.0.53\nAddress:\t127.0.0.53#53\n\nNon-authoritative answer:\nName:\t{name}\nAddress: {h.Ip}");
        return 0;
    }

    // ------------------------------------------------------------ SSH

    static (Maschine? m, string ip) Fern(Aufruf a, string host)
    {
        var h = a.M.HostSuchen(host);
        if (h is null) return (null, "");
        var m = a.M.Fernrechner.Values.FirstOrDefault(x => x.Ip == h.Ip);
        return (m, h.Ip);
    }

    static int Ssh(Aufruf a)
    {
        var args = a.Args.ToList();
        int port = 22;
        string? user = null;
        while (args.Count > 0 && args[0].StartsWith('-'))
        {
            if (args[0] == "-p" && args.Count > 1) { port = int.TryParse(args[1], out var p) ? p : 22; args.RemoveRange(0, 2); continue; }
            if (args[0] == "-l" && args.Count > 1) { user = args[1]; args.RemoveRange(0, 2); continue; }
            args.RemoveAt(0);
        }
        if (args.Count == 0) { a.Err.Schreiben("usage: ssh [-l login_name] [-p port] destination [command]\n"); return 255; }
        var ziel = args[0];
        if (ziel.Contains('@')) { user = ziel.Split('@')[0]; ziel = ziel.Split('@')[1]; }
        user ??= a.Wer.Name;
        var (fm, ip) = Fern(a, ziel);
        if (ip == "") { a.Err.Schreiben($"ssh: Could not resolve hostname {ziel}: Name or service not known\n"); return 255; }
        if (Lokal(a.M, ip)) { a.Err.Schreiben("(LinuxLab: Eine SSH-Verbindung zum eigenen Rechner wird nicht simuliert.)\n"); return 255; }
        if (fm is null || !a.M.NetzAn) { a.Err.Schreiben($"ssh: connect to host {ziel} port {port}: Connection timed out\n"); return 255; }
        if (!fm.Dienste.TryGetValue("ssh", out var sd) || !sd.Aktiv || port != 22) { a.Err.Schreiben($"ssh: connect to host {ziel} port {port}: Connection refused\n"); return 255; }
        var b = fm.Benutzer(user);
        var schluessel = a.M.Fs.Finden(a.Wer.Home + "/.ssh/id_ed25519.pub")?.Inhalt.Trim();
        bool perSchluessel = b is not null && schluessel is { Length: > 0 } && (fm.Fs.Finden(b.Home + "/.ssh/authorized_keys")?.Inhalt ?? "").Contains(schluessel);
        if (b is null || !perSchluessel && !fm.PasswortGesetzt.Contains(user))
        {
            a.Err.Schreiben($"{user}@{ziel}: Permission denied (publickey,password).\n");
            return 255;
        }
        Protokoll.Auth(fm, $"sshd[3101]: Accepted {(perSchluessel ? "publickey" : "password")} for {user} from {a.M.Ip} port 50122 ssh2");
        var bekannt = a.M.Fs.Finden(a.Wer.Home + "/.ssh/known_hosts");
        if (bekannt is null || !bekannt.Inhalt.Contains(ip))
        {
            try
            {
                if (a.M.Fs.Finden(a.Wer.Home + "/.ssh") is null) a.M.Fs.VerzeichnisAnlegen(a.Wer.Home + "/.ssh", a.Wer, 0b000_111_111);
                a.M.Fs.DateiSchreiben(a.Wer.Home + "/.ssh/known_hosts", $"{ip} ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIGxpbnV4bGFi{ip.Replace(".", "")}\n", a.Wer, true, 0b000_111_111);
                a.Err.Schreiben($"Warning: Permanently added '{ziel}' (ED25519) to the list of known hosts.\n");
            }
            catch (DateiFehler) { }
        }
        var sitzung = new Shell(fm, b, b.Home) { Elternsitzung = a.Sh.Elternsitzung ?? a.Sh };
        if (args.Count > 1)
        {
            try { return sitzung.Ausfuehren(string.Join(' ', args.Skip(1)), a.Aus, a.Err, a.Stdin); }
            catch (ExitSignal x) { return x.Code; }
        }
        if (!perSchluessel) a.Zeile($"{user}@{ziel}'s password: (LinuxLab: Passwort wird simuliert)");
        a.Zeile($"Welcome to Ubuntu 24.04.1 LTS (GNU/Linux 6.8.0-49-generic x86_64)\n\nLast login: Mon Dec  7 17:02:11 2026 from {a.M.Ip}");
        a.Sh.Wunsch = new Terminalwunsch { Art = Wunsch.NeueSitzung, Sitzung = sitzung };
        return 0;
    }

    static int Scp(Aufruf a)
    {
        var args = a.Args.Where(x => !x.StartsWith('-')).ToList();
        if (args.Count != 2) { a.Err.Schreiben("usage: scp quelle ziel\n"); return 1; }
        var (quelle, ziel) = (args[0], args[1]);
        if (quelle.Contains(':') && !ziel.Contains(':')) return ScpHolen(a, quelle, ziel);
        if (quelle.Contains(':') || !ziel.Contains(':')) { a.Err.Schreiben("(LinuxLab: scp kopiert zwischen diesem Rechner und einem Server: scp datei benutzer@server:pfad oder scp benutzer@server:pfad ziel)\n"); return 1; }
        var k = Werkzeug.Holen(a, quelle, out var f);
        if (k is null) { a.Err.Schreiben($"scp: {quelle}: {f}\n"); return 1; }
        if (!k.IstDatei || !Dateisystem.Darf(k, a.Wer, Zugriff.Lesen)) { a.Err.Schreiben($"scp: {quelle}: {(k.IstDatei ? "Keine Berechtigung" : "not a regular file")}\n"); return 1; }
        var t = ziel.Split(':', 2); var hostTeil = t[0]; var pfad = t[1];
        string user = a.Wer.Name;
        if (hostTeil.Contains('@')) { user = hostTeil.Split('@')[0]; hostTeil = hostTeil.Split('@')[1]; }
        var (fm, ip) = Fern(a, hostTeil);
        if (ip == "") { a.Err.Schreiben($"ssh: Could not resolve hostname {hostTeil}: Name or service not known\nscp: Connection closed\n"); return 255; }
        if (fm is null || !fm.Dienste.TryGetValue("ssh", out var sd) || !sd.Aktiv) { a.Err.Schreiben($"ssh: connect to host {hostTeil} port 22: Connection refused\nscp: Connection closed\n"); return 255; }
        var b = fm.Benutzer(user);
        var schluessel = a.M.Fs.Finden(a.Wer.Home + "/.ssh/id_ed25519.pub")?.Inhalt.Trim();
        bool perSchluessel = b is not null && schluessel is { Length: > 0 } && (fm.Fs.Finden(b.Home + "/.ssh/authorized_keys")?.Inhalt ?? "").Contains(schluessel);
        if (b is null || !perSchluessel && !fm.PasswortGesetzt.Contains(user)) { a.Err.Schreiben($"{user}@{hostTeil}: Permission denied (publickey,password).\nscp: Connection closed\n"); return 255; }
        var abs = Dateisystem.Normalisieren(pfad == "" ? "." : pfad, b.Home);
        var zk = fm.Fs.Finden(abs);
        if (zk is { IstVerzeichnis: true }) abs = abs.TrimEnd('/') + "/" + k.Name;
        try { fm.Fs.DateiSchreiben(abs, k.Inhalt, b, false, 0b000_000_010); }
        catch (DateiFehler e) { a.Err.Schreiben($"scp: {pfad}: {e.Message}\n"); return 1; }
        a.Zeile($"{k.Name,-40} 100%  {k.Groesse,5}     1.2MB/s   00:00");
        return 0;
    }

    static int ScpHolen(Aufruf a, string quelle, string ziel)
    {
        var t = quelle.Split(':', 2); var hostTeil = t[0]; var pfad = t[1];
        string user = a.Wer.Name;
        if (hostTeil.Contains('@')) { user = hostTeil.Split('@')[0]; hostTeil = hostTeil.Split('@')[1]; }
        var (fm, ip) = Fern(a, hostTeil);
        if (ip == "") { a.Err.Schreiben($"ssh: Could not resolve hostname {hostTeil}: Name or service not known\nscp: Connection closed\n"); return 255; }
        if (fm is null || !fm.Dienste.TryGetValue("ssh", out var sd) || !sd.Aktiv) { a.Err.Schreiben($"ssh: connect to host {hostTeil} port 22: Connection refused\nscp: Connection closed\n"); return 255; }
        var b = fm.Benutzer(user);
        var schluessel = a.M.Fs.Finden(a.Wer.Home + "/.ssh/id_ed25519.pub")?.Inhalt.Trim();
        bool perSchluessel = b is not null && schluessel is { Length: > 0 } && (fm.Fs.Finden(b.Home + "/.ssh/authorized_keys")?.Inhalt ?? "").Contains(schluessel);
        if (b is null || !perSchluessel && !fm.PasswortGesetzt.Contains(user)) { a.Err.Schreiben($"{user}@{hostTeil}: Permission denied (publickey,password).\nscp: Connection closed\n"); return 255; }
        var abs = Dateisystem.Normalisieren(pfad == "" ? "." : pfad, b.Home);
        Knoten? k;
        try { k = fm.Fs.Finden(abs, true, b); } catch (DateiFehler e) { a.Err.Schreiben($"scp: {pfad}: {e.Message}\n"); return 1; }
        if (k is null) { a.Err.Schreiben($"scp: {pfad}: No such file or directory\n"); return 1; }
        if (!k.IstDatei || !Dateisystem.Darf(k, b, Zugriff.Lesen)) { a.Err.Schreiben($"scp: {pfad}: {(k.IstDatei ? "Permission denied" : "not a regular file")}\n"); return 1; }
        var zielAbs = a.Pfad(ziel);
        var zk = a.M.Fs.Finden(zielAbs);
        if (zk is { IstVerzeichnis: true }) zielAbs = zielAbs.TrimEnd('/') + "/" + k.Name;
        try { a.M.Fs.DateiSchreiben(zielAbs, k.Inhalt, a.Wer, false, a.Sh.Umask); }
        catch (DateiFehler e) { a.Err.Schreiben($"scp: {ziel}: {e.Message}\n"); return 1; }
        a.Zeile($"{k.Name,-40} 100%  {k.Groesse,5}     1.2MB/s   00:00");
        return 0;
    }

    static int SshKeygen(Aufruf a)
    {
        var o = Optionen.Lesen(a.Args, mitWert: "tbfNC", erlaubt: "tbfNCq");
        var typ = o.Wert('t') ?? "ed25519";
        if (typ is not ("ed25519" or "rsa")) return a.Fehler($"unknown key type {typ}");
        var datei = o.Wert('f') ?? a.Wer.Home + "/.ssh/id_" + typ;
        var abs = a.Pfad(datei);
        try
        {
            var ordner = abs[..abs.LastIndexOf('/')];
            if (a.M.Fs.Finden(ordner) is null) { a.M.Fs.VerzeichnisAnlegen(ordner, a.Wer, 0b000_111_111); a.Zeile($"Created directory '{ordner}'."); }
            if (a.M.Fs.Finden(abs) is not null) { a.Zeile($"{abs} already exists.\nOverwrite (y/n)? n (LinuxLab überschreibt keine Schlüssel)"); return 1; }
            var kennung = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(a.Wer.Name + "@" + a.M.Hostname + abs)))[..32];
            a.M.Fs.DateiSchreiben(abs, $"-----BEGIN OPENSSH PRIVATE KEY-----\n(LinuxLab-Simulation {kennung})\n-----END OPENSSH PRIVATE KEY-----\n", a.Wer, false, 0b000_111_111);
            a.M.Fs.DateiSchreiben(abs + ".pub", $"ssh-{typ} AAAAC3NzaC1lZDI1NTE5{kennung} {o.Wert('C') ?? a.Wer.Name + "@" + a.M.Hostname}\n", a.Wer, false, 0b000_010_010);
            a.Zeile($"Generating public/private {typ} key pair.\nYour identification has been saved in {abs}\nYour public key has been saved in {abs}.pub\nThe key fingerprint is:\nSHA256:{kennung[..20]} {a.Wer.Name}@{a.M.Hostname}");
            return 0;
        }
        catch (DateiFehler e) { return a.Fehler($"{datei}: {e.Message}"); }
    }

    static int SshCopyId(Aufruf a)
    {
        var args = a.Args.Where(x => !x.StartsWith('-')).ToList();
        if (args.Count == 0) { a.Err.Schreiben("Aufruf: ssh-copy-id [-i datei] benutzer@server\n"); return 1; }
        var ziel = args[^1];
        string user = a.Wer.Name, host = ziel;
        if (ziel.Contains('@')) { user = ziel.Split('@')[0]; host = ziel.Split('@')[1]; }
        var pub = a.M.Fs.Finden(a.Wer.Home + "/.ssh/id_ed25519.pub") ?? a.M.Fs.Finden(a.Wer.Home + "/.ssh/id_rsa.pub");
        if (pub is null) { a.Err.Schreiben("/usr/bin/ssh-copy-id: ERROR: No identities found\n"); return 1; }
        var (fm, ip) = Fern(a, host);
        if (ip == "" || fm is null) { a.Err.Schreiben($"ssh: Could not resolve hostname {host}: Name or service not known\n"); return 1; }
        var b = fm.Benutzer(user);
        if (b is null || !fm.PasswortGesetzt.Contains(user)) { a.Err.Schreiben($"{user}@{host}: Permission denied (publickey,password).\n"); return 1; }
        var ak = b.Home + "/.ssh/authorized_keys";
        if (fm.Fs.Finden(b.Home + "/.ssh") is null) fm.Fs.Ordner(b.Home + "/.ssh", b.Name, b.Hauptgruppe, 0b111_000_000);
        var vorhanden = fm.Fs.Finden(ak);
        if (vorhanden is not null && vorhanden.Inhalt.Contains(pub.Inhalt.Trim())) { a.Zeile("/usr/bin/ssh-copy-id: WARNING: All keys were skipped because they already exist on the remote system."); return 0; }
        if (vorhanden is null) fm.Fs.Datei(ak, pub.Inhalt, b.Name, b.Hauptgruppe, 0b110_000_000, Uhr.Jetzt);
        else vorhanden.Inhalt += pub.Inhalt;
        a.Zeile($"{user}@{host}'s password: (LinuxLab: Passwort wird simuliert)\n\nNumber of key(s) added: 1\n\nNow try logging into the machine, with:   \"ssh '{user}@{host}'\"");
        return 0;
    }
}
