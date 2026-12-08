namespace LinuxLab.Engine.Simulation;

/// <summary>Paketkatalog der simulierten Ubuntu-Quellen.</summary>
public static class Pakete
{
    public static readonly List<Paket> Katalog = new()
    {
        new() { Name = "tree", Version = "2.1.1-2ubuntu3", Beschreibung = "Zeigt Verzeichnisse als Baum an", Programme = new[] { "tree" }, GroesseKb = 112 },
        new() { Name = "htop", Version = "3.3.0-4build1", Beschreibung = "Interaktive Prozessanzeige", Programme = new[] { "htop" }, GroesseKb = 434 },
        new() { Name = "nginx", Version = "1.24.0-2ubuntu7", Beschreibung = "Kleiner, schneller Webserver", Programme = new[] { "nginx" }, Dienst = "nginx", Port = 80, GroesseKb = 1490 },
        new() { Name = "apache2", Version = "2.4.58-1ubuntu8", Beschreibung = "Apache HTTP-Server", Programme = new[] { "apache2", "apachectl" }, Dienst = "apache2", Port = 80, GroesseKb = 2240 },
        new() { Name = "mariadb-server", Version = "1:10.11.8-0ubuntu0.24.04.1", Beschreibung = "MariaDB-Datenbankserver", Programme = new[] { "mariadb", "mysql" }, Dienst = "mariadb", Port = 3306, GroesseKb = 21500 },
        new() { Name = "net-tools", Version = "2.10-0.1ubuntu4", Beschreibung = "Klassische Netzwerkwerkzeuge (netstat, ifconfig)", Programme = new[] { "netstat", "ifconfig", "route" }, GroesseKb = 812 },
        new() { Name = "git", Version = "1:2.43.0-1ubuntu7", Beschreibung = "Verteilte Versionsverwaltung", Programme = new[] { "git" }, GroesseKb = 23600 },
        new() { Name = "vim", Version = "2:9.1.0016-1ubuntu7", Beschreibung = "Vi IMproved – erweiterter Texteditor", Programme = new[] { "vim" }, GroesseKb = 4020 },
        new() { Name = "curl", Version = "8.5.0-2ubuntu10", Beschreibung = "Werkzeug zum Übertragen von Daten über URLs", Programme = new[] { "curl" }, GroesseKb = 560 },
        new() { Name = "wget", Version = "1.21.4-1ubuntu4", Beschreibung = "Dateien aus dem Netz herunterladen", Programme = new[] { "wget" }, GroesseKb = 1010 },
        new() { Name = "ufw", Version = "0.36.2-6", Beschreibung = "Einfache Firewall", Programme = new[] { "ufw" }, GroesseKb = 880 },
        new() { Name = "openssh-server", Version = "1:9.6p1-3ubuntu13", Beschreibung = "Secure-Shell-Server (sshd)", Programme = new[] { "sshd" }, Dienst = "ssh", Port = 22, GroesseKb = 1820 },
        new() { Name = "cowsay", Version = "3.03+dfsg2-8", Beschreibung = "Eine sprechende Kuh", Programme = new[] { "cowsay" }, GroesseKb = 93 },
        new() { Name = "neofetch", Version = "7.1.0-4", Beschreibung = "Zeigt Systeminformationen hübsch an", Programme = new[] { "neofetch" }, GroesseKb = 360 },
        new() { Name = "zip", Version = "3.0-13build1", Beschreibung = "Archive im ZIP-Format erstellen", Programme = new[] { "zip" }, GroesseKb = 540 },
    };

    static void O(Maschine m, string p, string b = "root", string g = "root", int mo = 0b111_101_101) { if (m.Fs.Finden(p) is null) m.Fs.Ordner(p, b, g, mo); }
    static void D(Maschine m, string p, string inhalt) { if (m.Fs.Finden(p) is null) m.Fs.Datei(p, inhalt); }

    public static Paket? Suchen(string name) => Katalog.FirstOrDefault(p => p.Name == name);

    /// <summary>Welches (nicht installierte) Paket liefert dieses Programm? Für „Befehl nicht gefunden“-Hinweise.</summary>
    public static string? ProgrammAusPaket(string programm) => Katalog.FirstOrDefault(p => p.Programme.Contains(programm))?.Name;

    public static void Installieren(Maschine m, Paket p)
    {
        m.Installiert.Add(p.Name);
        foreach (var prog in p.Programme)
            m.Fs.Datei((prog is "nginx" or "apache2" or "sshd" ? "/usr/sbin/" : "/usr/bin/") + prog, Shell.ProgrammKennung + prog + "\n", modus: 0b111_101_101);
        O(m, "/usr/share/doc/" + p.Name);
        m.Fs.Datei("/usr/share/doc/" + p.Name + "/copyright", $"Paket: {p.Name}\n");
        switch (p.Name)
        {
            case "nginx":
                O(m, "/etc/nginx"); O(m, "/etc/nginx/sites-available"); O(m, "/etc/nginx/sites-enabled");
                m.Fs.Datei("/etc/nginx/nginx.conf", "user www-data;\nworker_processes auto;\npid /run/nginx.pid;\n\nevents {\n\tworker_connections 768;\n}\n\nhttp {\n\tsendfile on;\n\tinclude /etc/nginx/mime.types;\n\taccess_log /var/log/nginx/access.log;\n\terror_log /var/log/nginx/error.log;\n\tinclude /etc/nginx/sites-enabled/*;\n}\n");
                m.Fs.Datei("/etc/nginx/sites-available/default", "server {\n\tlisten 80 default_server;\n\troot /var/www/html;\n\tindex index.html index.htm index.nginx-debian.html;\n\tserver_name _;\n}\n");
                m.Fs.Link("/etc/nginx/sites-enabled/default", "/etc/nginx/sites-available/default");
                O(m, "/var/www"); O(m, "/var/www/html");
                m.Fs.Datei("/var/www/html/index.nginx-debian.html", "<!DOCTYPE html>\n<html>\n<head><title>Welcome to nginx!</title></head>\n<body>\n<h1>Welcome to nginx!</h1>\n</body>\n</html>\n");
                O(m, "/var/log/nginx", "root", "adm");
                m.Fs.Datei("/var/log/nginx/access.log", "", "www-data", "adm", 0b110_100_000);
                m.Fs.Datei("/var/log/nginx/error.log", "", "www-data", "adm", 0b110_100_000);
                break;
            case "apache2":
                O(m, "/etc/apache2"); O(m, "/etc/apache2/sites-available"); O(m, "/etc/apache2/sites-enabled");
                m.Fs.Datei("/etc/apache2/apache2.conf", "ServerRoot \"/etc/apache2\"\nTimeout 300\nKeepAlive On\nIncludeOptional sites-enabled/*.conf\n");
                m.Fs.Datei("/etc/apache2/sites-available/000-default.conf", "<VirtualHost *:80>\n\tDocumentRoot /var/www/html\n</VirtualHost>\n");
                O(m, "/var/www"); O(m, "/var/www/html");
                D(m, "/var/www/html/index.html", "<html><body><h1>Apache2 Ubuntu Default Page</h1><p>It works!</p></body></html>\n");
                O(m, "/var/log/apache2", "root", "adm");
                break;
            case "mariadb-server":
                O(m, "/etc/mysql"); m.Fs.Datei("/etc/mysql/my.cnf", "[mysqld]\nbind-address = 127.0.0.1\n");
                O(m, "/var/lib/mysql", "mysql", "mysql", 0b111_000_000);
                break;
            case "ufw":
                O(m, "/etc/ufw"); m.Fs.Datei("/etc/ufw/ufw.conf", "ENABLED=no\nLOGLEVEL=low\n");
                break;
        }
        if (p.Dienst != "")
        {
            if (!m.Dienste.TryGetValue(p.Dienst, out var d))
            {
                d = new Dienst { Name = p.Dienst, Beschreibung = p.Name switch { "nginx" => "A high performance web server and a reverse proxy server", "apache2" => "The Apache HTTP Server", "mariadb-server" => "MariaDB 10.11.8 database server", _ => "OpenBSD Secure Shell server" }, Programm = p.Dienst switch { "nginx" => "nginx: master process /usr/sbin/nginx", "apache2" => "/usr/sbin/apache2 -k start", "mariadb" => "/usr/sbin/mariadbd", _ => "sshd: /usr/sbin/sshd -D" }, Port = p.Port, Paket = p.Name, Aktiviert = true };
                m.Dienste[p.Dienst] = d;
            }
            // Debian/Ubuntu startet Dienste nach der Installation automatisch – sofern der Port frei ist
            bool portBelegt = m.Dienste.Values.Any(x => x != d && x.Aktiv && x.Port == d.Port && d.Port != 0);
            if (portBelegt) { d.Fehlerhaft = true; d.Protokoll.Add($"Dez 08 09:15:00 {m.Hostname} {p.Dienst}[2601]: bind() to 0.0.0.0:{d.Port} failed (98: Address already in use)"); }
            else m.DienstStarten(d);
        }
    }

    public static void Entfernen(Maschine m, Paket p, bool purge)
    {
        m.Installiert.Remove(p.Name);
        foreach (var prog in p.Programme)
            foreach (var dir in new[] { "/usr/bin/", "/usr/sbin/" })
                if (m.Fs.Finden(dir + prog) is { } k) k.Eltern!.Kinder.Remove(k.Name);
        if (m.Fs.Finden("/usr/share/doc/" + p.Name) is { } doc) doc.Eltern!.Kinder.Remove(doc.Name);
        if (p.Dienst != "" && m.Dienste.TryGetValue(p.Dienst, out var d)) { m.DienstStoppen(d); m.Dienste.Remove(p.Dienst); }
        if (purge)
        {
            var conf = p.Name switch { "nginx" => "/etc/nginx", "apache2" => "/etc/apache2", "mariadb-server" => "/etc/mysql", "ufw" => "/etc/ufw", _ => null };
            if (conf is not null && m.Fs.Finden(conf) is { } c) c.Eltern!.Kinder.Remove(c.Name);
        }
    }
}
