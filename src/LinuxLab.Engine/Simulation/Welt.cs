namespace LinuxLab.Engine.Simulation;

/// <summary>Baut die Grundwelt: ein Ubuntu-Server „linuxlab“ mit Benutzer „user“, Diensten und Netz.</summary>
public static class Welt
{
    public const string Benutzername = "user";

    static readonly string[] SbinProgramme = { "useradd", "adduser", "usermod", "userdel", "deluser", "groupadd", "addgroup", "groupdel", "delgroup", "ufw", "visudo", "reboot", "shutdown", "poweroff", "sshd" };
    static readonly HashSet<string> NichtInstalliert = new(Pakete.Katalog.Where(p => p.Name is not ("curl" or "wget" or "ufw" or "openssh-server")).SelectMany(p => p.Programme));

    public static Maschine Erstellen()
    {
        var m = new Maschine();
        var fs = m.Fs;
        foreach (var d in new[] { "/etc", "/usr", "/usr/bin", "/usr/sbin", "/usr/local", "/usr/local/bin", "/usr/local/sbin", "/usr/share", "/usr/share/doc", "/usr/lib", "/var", "/var/lib", "/var/cache", "/var/backups", "/opt", "/srv", "/mnt", "/media", "/boot", "/home", "/run", "/dev", "/proc", "/sys" })
            fs.Ordner(d);
        fs.Ordner("/tmp", modus: 0b001_111_111_111);
        fs.Ordner("/var/tmp", modus: 0b001_111_111_111);
        fs.Ordner("/root", modus: 0b111_000_000);
        fs.Link("/bin", "usr/bin"); fs.Link("/sbin", "usr/sbin"); fs.Link("/lib", "usr/lib");

        foreach (var prog in Shell.Programme.Keys.Concat(new[] { "bash", "sh" }).Distinct())
        {
            if (NichtInstalliert.Contains(prog)) continue;
            var ordner = SbinProgramme.Contains(prog) ? "/usr/sbin/" : "/usr/bin/";
            fs.Datei(ordner + prog, Shell.ProgrammKennung + prog + "\n", modus: prog is "passwd" or "sudo" or "su" ? 0b100_111_101_101 : 0b111_101_101);
        }
        foreach (var p in new[] { "bash", "coreutils", "cron", "curl", "wget", "ufw", "openssh-server", "sudo", "systemd", "tar", "grep", "nano", "rsyslog" }) m.Installiert.Add(p);

        // ---- Benutzer und Gruppen
        fs.Datei("/etc/passwd",
            "root:x:0:0:root:/root:/bin/bash\n" +
            "daemon:x:1:1:daemon:/usr/sbin:/usr/sbin/nologin\n" +
            "bin:x:2:2:bin:/bin:/usr/sbin/nologin\n" +
            "sys:x:3:3:sys:/dev:/usr/sbin/nologin\n" +
            "www-data:x:33:33:www-data:/var/www:/usr/sbin/nologin\n" +
            "nobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin\n" +
            "systemd-network:x:998:998:systemd Network Management:/:/usr/sbin/nologin\n" +
            "syslog:x:104:111::/nonexistent:/usr/sbin/nologin\n" +
            "sshd:x:105:65534::/run/sshd:/usr/sbin/nologin\n" +
            "user:x:1000:1000:LinuxLab-Benutzer:/home/user:/bin/bash\n" +
            "anna:x:1001:1001:Anna Becker:/home/anna:/bin/bash\n" +
            "ben:x:1002:1002:Ben Schulz:/home/ben:/bin/bash\n");
        fs.Datei("/etc/group",
            "root:x:0:\n" + "daemon:x:1:\n" + "bin:x:2:\n" + "sys:x:3:\n" + "adm:x:4:syslog\n" + "tty:x:5:\n" + "disk:x:6:\n" +
            "mail:x:8:\n" + "sudo:x:27:user\n" + "www-data:x:33:\n" + "users:x:100:user,anna,ben\n" + "crontab:x:105:\n" + "syslog:x:111:\n" +
            "nogroup:x:65534:\n" + "systemd-network:x:998:\n" + "user:x:1000:\n" + "anna:x:1001:\n" + "ben:x:1002:\n" + "vertrieb:x:1010:anna\n");
        fs.Datei("/etc/shadow",
            "root:*:20430:0:99999:7:::\n" + "daemon:*:20430:0:99999:7:::\n" + "www-data:*:20430:0:99999:7:::\n" + "nobody:*:20430:0:99999:7:::\n" +
            "user:$y$j9T$7c2f0d8e41b5a6c3e9d1f0:20430:0:99999:7:::\n" + "anna:$y$j9T$a1b2c3d4e5f60718293a4b:20430:0:99999:7:::\n" + "ben:$y$j9T$0f1e2d3c4b5a69788796a5:20430:0:99999:7:::\n",
            "root", "shadow", 0b110_100_000);
        fs.Datei("/etc/gshadow", "root:*::\nsudo:*::user\n", "root", "shadow", 0b110_100_000);
        m.PasswortGesetzt.Add("user"); m.PasswortGesetzt.Add("anna"); m.PasswortGesetzt.Add("ben");
        fs.Datei("/etc/sudoers", "Defaults\tenv_reset\nroot\tALL=(ALL:ALL) ALL\n%sudo\tALL=(ALL:ALL) ALL\n@includedir /etc/sudoers.d\n", modus: 0b100_100_000);
        fs.Ordner("/etc/sudoers.d", modus: 0b111_101_000);

        // ---- Systemdateien
        fs.Datei("/etc/hostname", "linuxlab\n");
        fs.Datei("/etc/hosts", "127.0.0.1\tlocalhost\n127.0.1.1\tlinuxlab\n192.168.1.50\tserver01\n\n# IPv6\n::1\tip6-localhost ip6-loopback\n");
        fs.Datei("/etc/os-release", "PRETTY_NAME=\"Ubuntu 24.04.1 LTS\"\nNAME=\"Ubuntu\"\nVERSION_ID=\"24.04\"\nVERSION=\"24.04.1 LTS (Noble Numbat)\"\nID=ubuntu\nID_LIKE=debian\nHOME_URL=\"https://www.ubuntu.com/\"\n");
        fs.Datei("/etc/issue", "Ubuntu 24.04.1 LTS \\n \\l\n\n");
        fs.Datei("/etc/timezone", "Europe/Berlin\n");
        fs.Datei("/etc/resolv.conf", "nameserver 127.0.0.53\noptions edns0 trust-ad\nsearch .\n");
        fs.Datei("/etc/fstab", "# <Dateisystem> <Einhängepunkt> <Typ> <Optionen> <dump> <pass>\nUUID=3f1c9a2e-5b7d-4e0a-9c11-7a2d4e6f8b90 /          ext4 defaults 0 1\nUUID=8A1B-2C3D  /boot/efi  vfat umask=0077 0 1\nUUID=c0ffee00-1234-4abc-9def-0123456789ab /mnt/daten ext4 defaults 0 2\n/swap.img none swap sw 0 0\n");
        fs.Datei("/etc/shells", "/bin/sh\n/bin/bash\n/usr/bin/bash\n/bin/dash\n");
        fs.Datei("/etc/services", "ssh\t\t22/tcp\nsmtp\t\t25/tcp\ndomain\t\t53/udp\nhttp\t\t80/tcp\nhttps\t\t443/tcp\nmysql\t\t3306/tcp\n");
        fs.Datei("/etc/motd", "Willkommen auf linuxlab – deinem Übungsserver.\n");
        fs.Datei("/etc/crontab", "# /etc/crontab: systemweite Crontab\nSHELL=/bin/sh\n# m h dom mon dow user\tcommand\n17 *\t* * *\troot\tcd / && run-parts --report /etc/cron.hourly\n25 6\t* * *\troot\ttest -x /usr/sbin/anacron || run-parts --report /etc/cron.daily\n");
        fs.Ordner("/etc/cron.d"); fs.Ordner("/etc/cron.daily"); fs.Ordner("/etc/cron.hourly");
        fs.Datei("/etc/cron.daily/logrotate", "#!/bin/sh\n/usr/sbin/logrotate /etc/logrotate.conf\n", modus: 0b111_101_101);
        fs.Ordner("/etc/ssh");
        fs.Datei("/etc/ssh/sshd_config", "# LinuxLab sshd_config\nInclude /etc/ssh/sshd_config.d/*.conf\nPort 22\nPermitRootLogin prohibit-password\nPasswordAuthentication yes\nKbdInteractiveAuthentication no\nUsePAM yes\nX11Forwarding yes\nPrintMotd no\nSubsystem\tsftp\t/usr/lib/openssh/sftp-server\n");
        fs.Ordner("/etc/ssh/sshd_config.d");
        fs.Ordner("/etc/ufw"); fs.Datei("/etc/ufw/ufw.conf", "ENABLED=no\nLOGLEVEL=low\n"); fs.Datei("/etc/ufw/user.rules", "# LinuxLab ufw-Regeln\n");
        fs.Datei("/etc/environment", "PATH=\"/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin\"\n");
        fs.Datei("/etc/login.defs", "UID_MIN\t\t1000\nUID_MAX\t\t60000\nPASS_MAX_DAYS\t99999\n");
        fs.Datei("/proc/cpuinfo", "processor\t: 0\nmodel name\t: Virtual CPU @ 2.40GHz\ncpu cores\t: 1\n\nprocessor\t: 1\nmodel name\t: Virtual CPU @ 2.40GHz\ncpu cores\t: 1\n", modus: 0b100_100_100);
        fs.Datei("/proc/meminfo", "MemTotal:        4010396 kB\nMemFree:         2295612 kB\nMemAvailable:    3178600 kB\nSwapTotal:       2097148 kB\n", modus: 0b100_100_100);
        fs.Datei("/proc/version", "Linux version 6.8.0-49-generic (buildd@lcy02-amd64-103) (gcc 13.2.0) #49-Ubuntu SMP\n", modus: 0b100_100_100);
        fs.Datei("/proc/sys/kernel/osrelease", "6.8.0-49-generic\n", modus: 0b100_100_100);
        fs.Datei("/usr/share/dict/words", "Apfel\nBirne\nKirsche\nLinux\nPinguin\nServer\nTerminal\n");

        // ---- Skelett für neue Benutzer
        var bashrc = "# ~/.bashrc: wird von bash für interaktive Shells gelesen\nHISTSIZE=1000\nHISTFILESIZE=2000\nalias ll='ls -alF'\nalias la='ls -A'\n";
        var profile = "# ~/.profile\nif [ -d \"$HOME/bin\" ] ; then\n    PATH=\"$HOME/bin:$PATH\"\nfi\n";
        fs.Ordner("/etc/skel");
        fs.Datei("/etc/skel/.bashrc", bashrc); fs.Datei("/etc/skel/.profile", profile); fs.Datei("/etc/skel/.bash_logout", "# ~/.bash_logout\n");

        // ---- Home von user
        string u = Benutzername;
        fs.Ordner("/home/user", u, u, 0b111_101_000);
        fs.Datei("/home/user/.bashrc", bashrc, u, u); fs.Datei("/home/user/.profile", profile, u, u); fs.Datei("/home/user/.bash_logout", "# ~/.bash_logout\n", u, u);
        fs.Datei("/home/user/.bash_history", "ls\ncd dokumente\ncat plan.txt\n", u, u, 0b110_000_000);
        fs.Datei("/home/user/bericht.txt", "Monatsbericht Dezember\n======================\nServer läuft stabil.\nBackup erfolgreich: 01.12., 02.12., 03.12.\nFehler: Festplatte /mnt/daten zu 61 % belegt.\nNächster Termin: Wartung am 15.12.\n", u, u, zeit: new DateTime(2026, 12, 7, 16, 42, 0));
        fs.Ordner("/home/user/dokumente", u, u, 0b111_101_101);
        fs.Datei("/home/user/dokumente/plan.txt", "Wochenplan\nMontag: Updates einspielen\nDienstag: Benutzer anlegen\nMittwoch: Backups prüfen\nDonnerstag: Firewall testen\nFreitag: Protokolle lesen\n", u, u, zeit: new DateTime(2026, 12, 5, 9, 3, 0));
        fs.Datei("/home/user/dokumente/einkauf.txt", "Milch\nBrot\nÄpfel\nKaffee\nBrot\nKäse\nMilch\nKaffee\nKaffee\n", u, u, zeit: new DateTime(2026, 12, 6, 18, 20, 0));
        fs.Datei("/home/user/dokumente/kontakte.csv", "name;abteilung;ort;telefon\nAnna Becker;Vertrieb;Köln;0221-55501\nBen Schulz;IT;Bonn;0228-55502\nCarla Mayer;Vertrieb;Bonn;0228-55503\nDavid Wolf;Lager;Köln;0221-55504\nEmma Fuchs;IT;Köln;0221-55505\n", u, u, zeit: new DateTime(2026, 12, 2, 11, 0, 0));
        fs.Ordner("/home/user/projekte", u, u, 0b111_101_101);
        fs.Datei("/home/user/projekte/notizen.md", "# Notizen\n\n- Webserver aufsetzen\n- TODO: Firewall-Regeln dokumentieren\n- TODO: Backup-Skript schreiben\n- erledigt: SSH-Schlüssel erzeugt\n", u, u, zeit: new DateTime(2026, 12, 4, 14, 10, 0));
        fs.Ordner("/home/user/projekte/website", u, u, 0b111_101_101);
        fs.Datei("/home/user/projekte/website/index.html", "<!DOCTYPE html>\n<html lang=\"de\">\n<head><title>Meine Seite</title></head>\n<body>\n<h1>Hallo aus LinuxLab</h1>\n</body>\n</html>\n", u, u);
        fs.Datei("/home/user/projekte/website/style.css", "body { font-family: sans-serif; }\nh1 { color: #F28C28; }\n", u, u);
        fs.Ordner("/home/user/bilder", u, u, 0b111_101_101);
        fs.Datei("/home/user/bilder/urlaub-01.jpg", "\u0001BIN JPEG 2048x1536\n" + new string('x', 2400), u, u, zeit: new DateTime(2026, 8, 14, 10, 0, 0));
        fs.Datei("/home/user/bilder/urlaub-02.jpg", "\u0001BIN JPEG 2048x1536\n" + new string('x', 3100), u, u, zeit: new DateTime(2026, 8, 14, 10, 5, 0));
        fs.Datei("/home/user/bilder/logo.png", "\u0001BIN PNG 512x512\n" + new string('x', 900), u, u, zeit: new DateTime(2026, 11, 20, 12, 0, 0));
        fs.Ordner("/home/user/downloads", u, u, 0b111_101_101);
        fs.Datei("/home/user/downloads/setup.log", "Installation gestartet\nWARNUNG: alte Version gefunden\nInstallation abgeschlossen\n", u, u, zeit: new DateTime(2026, 12, 1, 8, 0, 0));

        fs.Ordner("/home/anna", "anna", "anna", 0b111_101_000);
        fs.Datei("/home/anna/.bashrc", bashrc, "anna", "anna");
        fs.Datei("/home/anna/angebot.txt", "Angebot Nr. 2026-117\nKunde: Muster GmbH\nSumme: 4.800 EUR\n", "anna", "anna", 0b110_100_000);
        fs.Ordner("/home/ben", "ben", "ben", 0b111_101_000);
        fs.Datei("/home/ben/.bashrc", bashrc, "ben", "ben");

        fs.Ordner("/srv/projekte", "root", "root", 0b111_101_101);
        fs.Ordner("/mnt/daten", "root", "root", 0b111_101_101);
        fs.Ordner("/mnt/daten/archiv", "root", "root", 0b111_101_101);
        fs.Datei("/mnt/daten/archiv/2025-bilanz.txt", "Bilanz 2025\nUmsatz: 1.2 Mio\n", zeit: new DateTime(2026, 1, 15, 9, 0, 0));
        fs.Ordner("/opt/tools", "root", "root", 0b111_101_101);
        fs.Datei("/opt/tools/aufraeumen.sh", "#!/bin/bash\n# räumt /tmp auf\nfind /tmp -type f -name '*.tmp' -delete\necho \"Aufgeräumt\"\n", modus: 0b111_101_101);
        fs.Datei("/tmp/sitzung-4711.tmp", "temp\n", u, u);
        fs.Datei("/tmp/cache-alt.tmp", "alt\n", u, u, zeit: new DateTime(2026, 11, 2, 7, 0, 0));

        // ---- Protokolle
        fs.Ordner("/var/log", "root", "syslog", 0b111_111_101);
        fs.Datei("/var/log/syslog",
            "Dez  8 08:30:01 linuxlab systemd[1]: Started cron.service - Regular background program processing daemon.\n" +
            "Dez  8 08:30:02 linuxlab systemd[1]: Started ssh.service - OpenBSD Secure Shell server.\n" +
            "Dez  8 08:30:02 linuxlab kernel: [    2.114] EXT4-fs (sdb1): mounted filesystem with ordered data mode.\n" +
            "Dez  8 08:45:10 linuxlab CRON[1802]: (root) CMD (cd / && run-parts --report /etc/cron.hourly)\n" +
            "Dez  8 08:52:33 linuxlab kernel: [ 1342.551] Out of memory: Killed process 1904 (java) total-vm:2048000kB\n" +
            "Dez  8 09:01:12 linuxlab systemd[1]: backup.service: Failed with result 'exit-code'.\n" +
            "Dez  8 09:01:12 linuxlab systemd[1]: Failed to start backup.service - Nächtliches Backup.\n" +
            "Dez  8 09:10:44 linuxlab rsyslogd[612]: imuxsock: Acquired UNIX socket\n",
            "syslog", "adm", 0b110_100_000);
        fs.Datei("/var/log/auth.log",
            "Dez  8 08:31:02 linuxlab sshd[2311]: Accepted password for user from 192.168.1.10 port 51544 ssh2\n" +
            "Dez  8 08:40:17 linuxlab sshd[2350]: Failed password for root from 203.0.113.7 port 40122 ssh2\n" +
            "Dez  8 08:40:19 linuxlab sshd[2350]: Failed password for root from 203.0.113.7 port 40122 ssh2\n" +
            "Dez  8 08:40:22 linuxlab sshd[2352]: Failed password for invalid user admin from 203.0.113.7 port 40130 ssh2\n" +
            "Dez  8 08:41:05 linuxlab sshd[2360]: Failed password for invalid user test from 198.51.100.23 port 52211 ssh2\n" +
            "Dez  8 08:55:40 linuxlab sudo:     user : TTY=pts/0 ; PWD=/home/user ; USER=root ; COMMAND=/usr/bin/apt update\n",
            "syslog", "adm", 0b110_100_000);
        fs.Datei("/var/log/kern.log", "Dez  8 08:30:00 linuxlab kernel: Linux version 6.8.0-49-generic\nDez  8 08:52:33 linuxlab kernel: Out of memory: Killed process 1904 (java)\n", "syslog", "adm", 0b110_100_000);
        fs.Ordner("/var/log/apt");
        fs.Datei("/var/log/apt/history.log", "\nStart-Date: 2026-12-01  10:02:11\nCommandline: apt install curl\nInstall: curl:amd64 (8.5.0-2ubuntu10)\nEnd-Date: 2026-12-01  10:02:14\n");
        fs.Datei("/var/log/dpkg.log", "2026-12-01 10:02:13 install curl:amd64 <keine> 8.5.0-2ubuntu10\n");
        fs.Ordner("/var/www", "root", "root", 0b111_101_101);
        fs.Ordner("/var/spool"); fs.Ordner("/var/spool/cron"); fs.Ordner("/var/spool/cron/crontabs", "root", "crontab", 0b001_111_011_000);
        fs.Ordner("/var/mail", "root", "mail", 0b010_111_111_101);
        fs.Ordner("/var/backups");
        fs.Datei("/var/backups/passwd.bak", fs.Finden("/etc/passwd")!.Inhalt, "root", "root", 0b110_000_000);

        // ---- Dienste und Prozesse
        void Dienst(string name, string beschr, string prog, int port, bool aktiv = true, string paket = "")
        {
            var d = new Dienst { Name = name, Beschreibung = beschr, Programm = prog, Port = port, Aktiviert = true, Paket = paket };
            m.Dienste[name] = d;
            if (aktiv) { d.Aktiv = true; d.Protokoll.Add($"Dez 08 08:30:02 linuxlab systemd[1]: Started {name}.service - {beschr}."); }
        }
        Dienst("ssh", "OpenBSD Secure Shell server", "sshd: /usr/sbin/sshd -D [listener] 0 of 10-100 startups", 22, paket: "openssh-server");
        Dienst("cron", "Regular background program processing daemon", "/usr/sbin/cron -f -P", 0, paket: "cron");
        Dienst("rsyslog", "System Logging Service", "/usr/sbin/rsyslogd -n -iNONE", 0, paket: "rsyslog");
        Dienst("systemd-timesyncd", "Network Time Synchronization", "/usr/lib/systemd/systemd-timesyncd", 0);
        Dienst("backup", "Nächtliches Backup", "/usr/local/bin/backup.sh", 0, aktiv: false);
        m.Dienste["backup"].Fehlerhaft = true;
        m.Dienste["backup"].Protokoll.AddRange(new[] {
            "Dez 08 09:01:11 linuxlab systemd[1]: Starting backup.service - Nächtliches Backup...",
            "Dez 08 09:01:12 linuxlab backup.sh[2210]: tar: /mnt/sicherung: Datei oder Verzeichnis nicht gefunden",
            "Dez 08 09:01:12 linuxlab systemd[1]: backup.service: Main process exited, code=exited, status=2/INVALIDARGUMENT",
            "Dez 08 09:01:12 linuxlab systemd[1]: backup.service: Failed with result 'exit-code'.",
            "Dez 08 09:01:12 linuxlab systemd[1]: Failed to start backup.service - Nächtliches Backup." });
        m.Dienste["ssh"].Protokoll.Add("Dez 08 08:31:02 linuxlab sshd[2311]: Accepted password for user from 192.168.1.10 port 51544 ssh2");
        m.Dienste["ssh"].Protokoll.Add("Dez 08 08:40:17 linuxlab sshd[2350]: Failed password for root from 203.0.113.7 port 40122 ssh2");

        m.Prozesse.AddRange(new[]
        {
            new Prozess { Pid = 1, Benutzer = "root", Befehl = "/sbin/init", Speicher = 0.3, Start = "08:30" },
            new Prozess { Pid = 2, Benutzer = "root", Befehl = "[kthreadd]", Start = "08:30" },
            new Prozess { Pid = 318, Benutzer = "root", Befehl = "/usr/lib/systemd/systemd-journald", Speicher = 0.4, Start = "08:30" },
            new Prozess { Pid = 512, Benutzer = "systemd-resolve", Befehl = "/usr/lib/systemd/systemd-resolved", Speicher = 0.3, Start = "08:30" },
            new Prozess { Pid = 540, Benutzer = "systemd-timesync", Befehl = "/usr/lib/systemd/systemd-timesyncd", Speicher = 0.2, Start = "08:30", Dienst = "systemd-timesyncd" },
            new Prozess { Pid = 612, Benutzer = "syslog", Befehl = "/usr/sbin/rsyslogd -n -iNONE", Speicher = 0.2, Start = "08:30", Dienst = "rsyslog" },
            new Prozess { Pid = 640, Benutzer = "root", Befehl = "/usr/sbin/cron -f -P", Speicher = 0.1, Start = "08:30", Dienst = "cron" },
            new Prozess { Pid = 702, Benutzer = "root", Befehl = "sshd: /usr/sbin/sshd -D [listener] 0 of 10-100 startups", Speicher = 0.3, Start = "08:30", Dienst = "ssh" },
            new Prozess { Pid = 2311, Benutzer = "root", Befehl = "sshd: user [priv]", Speicher = 0.3, Start = "08:31" },
            new Prozess { Pid = 2380, Benutzer = "user", Befehl = "sshd: user@pts/0", Speicher = 0.2, Start = "08:31" },
            new Prozess { Pid = 2381, Benutzer = "user", Befehl = "-bash", Terminal = "pts/0", Speicher = 0.1, Start = "08:31", Zustand = "Ss" },
            new Prozess { Pid = 2417, Benutzer = "user", Befehl = "python3 rechner.py", Cpu = 97.8, Speicher = 1.2, Terminal = "?", Start = "08:58", Zustand = "R" },
            new Prozess { Pid = 2433, Benutzer = "anna", Befehl = "/usr/bin/sleep 3600", Speicher = 0.0, Start = "09:02" },
            new Prozess { Pid = 2452, Benutzer = "user", Befehl = "/usr/bin/bash ./warte.sh", Speicher = 0.1, Start = "09:05", Haengt = true },
        });
        m.NaechstePid = 2471;

        // ---- Netz
        m.Hosts.AddRange(new[]
        {
            new Netzhost { Name = "router", Ip = "192.168.1.1", Ms = 0.42 },
            new Netzhost { Name = "server01", Ip = "192.168.1.50", Ms = 0.61, Webseite = "<html><body><h1>Intranet server01</h1><p>Wartung: 15.12.2026</p></body></html>\n" },
            new Netzhost { Name = "nas", Ip = "192.168.1.60", Erreichbar = false },
            new Netzhost { Name = "example.com", Ip = "93.184.215.14", Ms = 18.4, Webseite = "<!doctype html>\n<html>\n<head><title>Example Domain</title></head>\n<body><h1>Example Domain</h1></body>\n</html>\n" },
            new Netzhost { Name = "ubuntu.com", Ip = "185.125.190.20", Ms = 24.9, Webseite = "<html><head><title>Ubuntu</title></head><body>Enterprise Open Source and Linux</body></html>\n" },
            new Netzhost { Name = "dns.google", Ip = "8.8.8.8", Ms = 12.3 },
        });
        m.Fernrechner["server01"] = Server01();
        return m;
    }

    static Maschine Server01()
    {
        var s = new Maschine { Ip = "192.168.1.50" };
        var fs = s.Fs;
        foreach (var d in new[] { "/etc", "/usr/bin", "/usr/sbin", "/var/log", "/home", "/srv", "/opt" }) fs.Ordner(d);
        fs.Ordner("/tmp", modus: 0b001_111_111_111); fs.Ordner("/root", modus: 0b111_000_000);
        fs.Link("/bin", "usr/bin"); fs.Link("/sbin", "usr/sbin");
        foreach (var prog in Shell.Programme.Keys.Concat(new[] { "bash", "sh" }).Distinct())
            if (!NichtInstalliert.Contains(prog)) fs.Datei((SbinProgramme.Contains(prog) ? "/usr/sbin/" : "/usr/bin/") + prog, Shell.ProgrammKennung + prog + "\n", modus: 0b111_101_101);
        fs.Datei("/etc/hostname", "server01\n");
        fs.Datei("/etc/hosts", "127.0.0.1\tlocalhost\n127.0.1.1\tserver01\n");
        fs.Datei("/etc/passwd", "root:x:0:0:root:/root:/bin/bash\nadmin:x:1000:1000:Server-Admin:/home/admin:/bin/bash\nuser:x:1001:1001:LinuxLab-Benutzer:/home/user:/bin/bash\n");
        fs.Datei("/etc/group", "root:x:0:\nadm:x:4:admin\nsudo:x:27:admin\nadmin:x:1000:\nuser:x:1001:\n");
        fs.Datei("/etc/shadow", "root:*:20430:0:99999:7:::\nadmin:$y$j9T$serveradmin0000000000:20430:0:99999:7:::\nuser:!:20430:0:99999:7:::\n", "root", "shadow", 0b110_100_000);
        s.PasswortGesetzt.Add("admin");
        fs.Ordner("/home/admin", "admin", "admin", 0b111_101_000);
        fs.Datei("/home/admin/wartung.txt", "Wartungsfenster: 15.12.2026, 22:00 Uhr\nZuständig: IT-Team\n", "admin", "admin");
        fs.Ordner("/home/admin/backups", "admin", "admin", 0b111_101_101);
        fs.Ordner("/home/user", "user", "user", 0b111_101_000);
        fs.Datei("/var/log/auth.log", "", "root", "adm", 0b110_100_000);
        fs.Datei("/var/log/syslog", "Dez  8 08:00:00 server01 systemd[1]: Started ssh.service.\n", "root", "adm", 0b110_100_000);
        fs.Ordner("/srv/www"); fs.Datei("/srv/www/index.html", "<h1>Intranet server01</h1>\n");
        s.Dienste["ssh"] = new Dienst { Name = "ssh", Beschreibung = "OpenBSD Secure Shell server", Programm = "sshd: /usr/sbin/sshd -D", Port = 22, Aktiv = true, Aktiviert = true };
        s.Dienste["nginx"] = new Dienst { Name = "nginx", Beschreibung = "A high performance web server and a reverse proxy server", Programm = "nginx: master process /usr/sbin/nginx", Port = 80, Aktiv = true, Aktiviert = true };
        s.Prozesse.Add(new Prozess { Pid = 1, Benutzer = "root", Befehl = "/sbin/init" });
        s.Prozesse.Add(new Prozess { Pid = 811, Benutzer = "root", Befehl = "sshd: /usr/sbin/sshd -D", Dienst = "ssh" });
        s.Prozesse.Add(new Prozess { Pid = 903, Benutzer = "root", Befehl = "nginx: master process /usr/sbin/nginx", Dienst = "nginx" });
        s.Installiert.Add("nginx"); s.Installiert.Add("openssh-server");
        s.Hosts.Add(new Netzhost { Name = "linuxlab", Ip = "192.168.1.20", Ms = 0.6 });
        return s;
    }

    /// <summary>Neue Shell für den Übungsbenutzer.</summary>
    public static Shell Sitzung(Maschine m) => new(m, m.Benutzer(Benutzername)!, "/home/user");
}
