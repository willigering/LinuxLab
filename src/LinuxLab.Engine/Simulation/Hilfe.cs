using System.Text;

namespace LinuxLab.Engine.Simulation;

/// <summary>Deutsche Kurzhilfen (--help) und Handbuchseiten (man) für die simulierten Befehle.</summary>
public static class Hilfe
{
    sealed record Eintrag(string Kurz, string Aufruf, (string opt, string text)[] Optionen, string Beispiel = "");

    static readonly Dictionary<string, Eintrag> Daten = new(StringComparer.Ordinal)
    {
        ["ls"] = new("Verzeichnisinhalte auflisten", "ls [OPTION]… [DATEI]…", new[] { ("-l", "ausführliches Format mit Rechten, Besitzer, Größe, Datum"), ("-a", "auch versteckte Einträge (beginnen mit .) zeigen"), ("-A", "wie -a, aber ohne . und .."), ("-h", "Größen menschenlesbar (mit -l), z. B. 1,5K"), ("-t", "nach Änderungszeit sortieren, neueste zuerst"), ("-S", "nach Größe sortieren, größte zuerst"), ("-r", "Reihenfolge umkehren"), ("-R", "Unterverzeichnisse rekursiv auflisten"), ("-d", "Verzeichnisse selbst statt ihres Inhalts zeigen"), ("-1", "eine Datei pro Zeile"), ("-i", "Inode-Nummer zeigen"), ("-F", "Typkennzeichen anhängen (/ für Ordner, * für ausführbar)") }, "ls -lah /etc"),
        ["cd"] = new("Arbeitsverzeichnis wechseln (Shell-Befehl)", "cd [VERZEICHNIS]", new[] { ("(ohne)", "ins Home-Verzeichnis"), ("-", "ins vorherige Verzeichnis"), ("..", "eine Ebene nach oben") }, "cd /var/log"),
        ["pwd"] = new("Aktuelles Arbeitsverzeichnis ausgeben", "pwd", Array.Empty<(string, string)>()),
        ["cat"] = new("Dateien verketten und ausgeben", "cat [OPTION]… [DATEI]…", new[] { ("-n", "alle Zeilen nummerieren"), ("-A", "unsichtbare Zeichen zeigen") }, "cat /etc/hostname"),
        ["mkdir"] = new("Verzeichnisse anlegen", "mkdir [OPTION]… VERZEICHNIS…", new[] { ("-p", "übergeordnete Verzeichnisse mit anlegen, kein Fehler wenn vorhanden"), ("-m MODUS", "Rechte direkt setzen"), ("-v", "jedes angelegte Verzeichnis melden") }, "mkdir -p projekte/web/css"),
        ["rmdir"] = new("Leere Verzeichnisse entfernen", "rmdir VERZEICHNIS…", new[] { ("-p", "auch leere Elternverzeichnisse entfernen") }),
        ["touch"] = new("Zeitstempel ändern oder leere Datei anlegen", "touch DATEI…", new[] { ("-c", "keine Dateien anlegen") }, "touch notiz.txt"),
        ["cp"] = new("Dateien und Verzeichnisse kopieren", "cp [OPTION]… QUELLE… ZIEL", new[] { ("-r, -R", "Verzeichnisse rekursiv kopieren"), ("-i", "vor dem Überschreiben fragen"), ("-p", "Rechte und Zeiten erhalten"), ("-a", "Archivmodus (rekursiv, alles erhalten)"), ("-v", "ausführlich"), ("-n", "nichts überschreiben") }, "cp -r bilder bilder-backup"),
        ["mv"] = new("Dateien verschieben oder umbenennen", "mv [OPTION]… QUELLE… ZIEL", new[] { ("-i", "vor dem Überschreiben fragen"), ("-n", "nichts überschreiben"), ("-v", "ausführlich") }, "mv alt.txt neu.txt"),
        ["rm"] = new("Dateien oder Verzeichnisse entfernen", "rm [OPTION]… DATEI…", new[] { ("-r", "Verzeichnisse samt Inhalt entfernen"), ("-f", "ohne Nachfrage, fehlende Dateien ignorieren"), ("-i", "vor jedem Löschen fragen"), ("-v", "ausführlich") }, "rm -r alter-ordner"),
        ["ln"] = new("Verknüpfungen (Links) anlegen", "ln [OPTION]… ZIEL LINKNAME", new[] { ("-s", "symbolischen Link statt harten Link anlegen"), ("-f", "vorhandenen Linknamen ersetzen") }, "ln -s /var/log/syslog syslog-link"),
        ["stat"] = new("Status einer Datei anzeigen", "stat [OPTION]… DATEI…", new[] { ("-c FORMAT", "eigenes Format, z. B. %a (Rechte oktal), %U (Besitzer), %s (Größe)") }, "stat -c '%a %U' datei"),
        ["file"] = new("Dateityp bestimmen", "file DATEI…", Array.Empty<(string, string)>()),
        ["tree"] = new("Verzeichnisse als Baum anzeigen (Paket tree)", "tree [OPTION]… [VERZEICHNIS]", new[] { ("-a", "versteckte Dateien zeigen"), ("-d", "nur Verzeichnisse"), ("-L N", "höchstens N Ebenen tief") }),
        ["du"] = new("Speicherbelegung von Dateien schätzen", "du [OPTION]… [DATEI]…", new[] { ("-h", "menschenlesbar"), ("-s", "nur Summe je Argument"), ("-a", "auch Dateien zeigen"), ("--max-depth=N", "nur bis Tiefe N") }, "du -sh /var/log"),
        ["df"] = new("Belegung der Dateisysteme anzeigen", "df [OPTION]… [DATEI]…", new[] { ("-h", "menschenlesbar"), ("-T", "Dateisystemtyp zeigen") }, "df -h"),
        ["head"] = new("Den Anfang von Dateien ausgeben", "head [OPTION]… [DATEI]…", new[] { ("-n N", "die ersten N Zeilen (Standard 10)"), ("-c N", "die ersten N Bytes") }, "head -n 3 datei"),
        ["tail"] = new("Das Ende von Dateien ausgeben", "tail [OPTION]… [DATEI]…", new[] { ("-n N", "die letzten N Zeilen (Standard 10)"), ("-n +N", "ab Zeile N ausgeben"), ("-f", "weiter beobachten (in LinuxLab einmalig)") }, "tail -n 20 /var/log/syslog"),
        ["less"] = new("Dateien seitenweise anzeigen", "less DATEI", new[] { ("q", "beenden"), ("/Muster", "suchen") }),
        ["wc"] = new("Zeilen, Wörter und Bytes zählen", "wc [OPTION]… [DATEI]…", new[] { ("-l", "nur Zeilen"), ("-w", "nur Wörter"), ("-c", "nur Bytes"), ("-m", "nur Zeichen") }, "wc -l /etc/passwd"),
        ["find"] = new("Dateien in einer Verzeichnishierarchie suchen", "find [START…] [AUSDRUCK]", new[] { ("-name MUSTER", "nach Namen (Platzhalter in Anführungszeichen)"), ("-iname MUSTER", "wie -name, ohne Groß-/Kleinschreibung"), ("-type f|d|l", "nur Dateien, Verzeichnisse oder Links"), ("-size +10k", "nach Größe (k, M, G)"), ("-mtime -N", "in den letzten N Tagen geändert"), ("-user NAME", "gehört Benutzer NAME"), ("-perm MODUS", "nach Rechten"), ("-empty", "leere Dateien/Ordner"), ("-maxdepth N", "höchstens N Ebenen tief"), ("-exec BEFEHL {} \\;", "Befehl für jeden Treffer ausführen"), ("-delete", "Treffer löschen") }, "find ~ -name '*.txt'"),
        ["tar"] = new("Archive erstellen und entpacken", "tar [OPTION]… [DATEI]…", new[] { ("-c", "Archiv erstellen"), ("-x", "Archiv entpacken"), ("-t", "Inhalt auflisten"), ("-z", "mit gzip (.tar.gz)"), ("-v", "ausführlich"), ("-f DATEI", "Archivdatei"), ("-C ORDNER", "in ORDNER entpacken") }, "tar -czf backup.tar.gz dokumente"),
        ["gzip"] = new("Dateien komprimieren", "gzip [OPTION]… DATEI…", new[] { ("-d", "dekomprimieren"), ("-k", "Originaldatei behalten") }),
        ["grep"] = new("Zeilen ausgeben, die einem Muster entsprechen", "grep [OPTION]… MUSTER [DATEI]…", new[] { ("-i", "Groß-/Kleinschreibung ignorieren"), ("-v", "nicht passende Zeilen ausgeben"), ("-n", "Zeilennummern zeigen"), ("-c", "nur Anzahl der Treffer"), ("-r", "Verzeichnisse rekursiv durchsuchen"), ("-l", "nur Dateinamen mit Treffern"), ("-w", "nur ganze Wörter"), ("-o", "nur den Treffer selbst"), ("-E", "erweiterte reguläre Ausdrücke"), ("-A/-B/-C N", "N Zeilen Kontext danach/davor/beides") }, "grep -i fehler /var/log/syslog"),
        ["sort"] = new("Zeilen sortieren", "sort [OPTION]… [DATEI]…", new[] { ("-n", "numerisch"), ("-r", "umgekehrt"), ("-u", "Duplikate entfernen"), ("-k N", "nach Feld N"), ("-t ZEICHEN", "Feldtrenner"), ("-h", "menschenlesbare Größen (2K, 1M)") }, "sort -t: -k3 -n /etc/passwd"),
        ["uniq"] = new("Aufeinanderfolgende doppelte Zeilen zusammenfassen", "uniq [OPTION]… [DATEI]", new[] { ("-c", "Anzahl voranstellen"), ("-d", "nur doppelte Zeilen"), ("-u", "nur einmalige Zeilen") }, "sort namen.txt | uniq -c"),
        ["cut"] = new("Teile aus Zeilen ausschneiden", "cut OPTION… [DATEI]…", new[] { ("-d ZEICHEN", "Feldtrenner (Standard: Tab)"), ("-f LISTE", "Felder, z. B. 1,3 oder 2-4"), ("-c LISTE", "Zeichenpositionen") }, "cut -d: -f1 /etc/passwd"),
        ["tr"] = new("Zeichen ersetzen oder löschen", "tr [OPTION]… MENGE1 [MENGE2]", new[] { ("-d", "Zeichen aus MENGE1 löschen"), ("-s", "Wiederholungen zusammenfassen") }, "echo hallo | tr a-z A-Z"),
        ["sed"] = new("Datenstrom-Editor zum Filtern und Ersetzen", "sed [OPTION]… SKRIPT [DATEI]…", new[] { ("s/alt/neu/", "erstes Vorkommen je Zeile ersetzen (g am Ende: alle)"), ("-i", "Datei direkt ändern"), ("-n", "nur mit p ausgegebene Zeilen zeigen"), ("Nd", "Zeile N löschen"), ("-E", "erweiterte reguläre Ausdrücke") }, "sed -i 's/Port 22/Port 2222/' datei"),
        ["awk"] = new("Mustergesteuerte Textverarbeitung", "awk [-F TRENNER] 'PROGRAMM' [DATEI]…", new[] { ("$1, $2 …", "Felder der Zeile, $0 ist die ganze Zeile"), ("NR, NF", "Zeilennummer, Anzahl Felder"), ("-F:", "Feldtrenner festlegen"), ("BEGIN{…} END{…}", "Code vor bzw. nach der Eingabe") }, "awk -F: '{print $1}' /etc/passwd"),
        ["tee"] = new("Von Eingabe lesen, in Datei UND Ausgabe schreiben", "tee [OPTION]… [DATEI]…", new[] { ("-a", "an Datei anhängen statt überschreiben") }, "echo test | sudo tee /etc/datei"),
        ["xargs"] = new("Befehle aus der Standardeingabe zusammenbauen", "xargs [OPTION]… [BEFEHL]", new[] { ("-n N", "höchstens N Argumente pro Aufruf"), ("-I {}", "Platzhalter ersetzen") }),
        ["diff"] = new("Dateien zeilenweise vergleichen", "diff [OPTION]… DATEI1 DATEI2", new[] { ("-q", "nur melden, ob sie sich unterscheiden"), ("-u", "vereinheitlichtes Format") }),
        ["echo"] = new("Text ausgeben (Shell-Befehl)", "echo [-neE] [TEXT]…", new[] { ("-n", "keinen Zeilenumbruch anhängen"), ("-e", "Escape-Sequenzen wie \\n auswerten") }),
        ["chmod"] = new("Zugriffsrechte ändern", "chmod [OPTION]… MODUS DATEI…", new[] { ("MODUS oktal", "z. B. 640 = rw-r-----"), ("MODUS symbolisch", "z. B. u+x, g-w, o=r, a+r"), ("-R", "rekursiv") }, "chmod 750 skript.sh"),
        ["chown"] = new("Besitzer und Gruppe ändern", "chown [OPTION]… BESITZER[:GRUPPE] DATEI…", new[] { ("-R", "rekursiv") }, "sudo chown anna:team bericht.txt"),
        ["chgrp"] = new("Gruppenzugehörigkeit ändern", "chgrp [OPTION]… GRUPPE DATEI…", new[] { ("-R", "rekursiv") }),
        ["umask"] = new("Standardrechte für neue Dateien (Shell-Befehl)", "umask [MASKE]", new[] { ("-S", "symbolisch anzeigen") }),
        ["id"] = new("Benutzer- und Gruppen-IDs ausgeben", "id [OPTION]… [BENUTZER]", new[] { ("-u", "nur UID"), ("-g", "nur primäre GID"), ("-G", "alle Gruppen-IDs"), ("-n", "Namen statt Nummern") }),
        ["whoami"] = new("Aktuellen Benutzernamen ausgeben", "whoami", Array.Empty<(string, string)>()),
        ["groups"] = new("Gruppen eines Benutzers ausgeben", "groups [BENUTZER]…", Array.Empty<(string, string)>()),
        ["sudo"] = new("Befehl als anderer Benutzer (meist root) ausführen", "sudo [-u BENUTZER] BEFEHL", new[] { ("-u NAME", "als Benutzer NAME"), ("-i", "Login-Shell als root öffnen"), ("-l", "erlaubte Befehle zeigen") }, "sudo apt update"),
        ["su"] = new("Benutzer wechseln", "su [-] [BENUTZER]", new[] { ("-", "Login-Shell mit Umgebung des Zielbenutzers") }),
        ["useradd"] = new("Neuen Benutzer anlegen (Low-Level)", "useradd [OPTIONEN] NAME", new[] { ("-m", "Home-Verzeichnis anlegen"), ("-s SHELL", "Login-Shell festlegen"), ("-G GRUPPEN", "zusätzliche Gruppen"), ("-g GRUPPE", "primäre Gruppe"), ("-c TEXT", "Kommentar (z. B. voller Name)"), ("-d PFAD", "Home-Verzeichnis") }, "sudo useradd -m -s /bin/bash anna"),
        ["adduser"] = new("Benutzer komfortabel anlegen (Debian/Ubuntu)", "adduser NAME | adduser NAME GRUPPE", Array.Empty<(string, string)>()),
        ["usermod"] = new("Benutzerkonto ändern", "usermod [OPTIONEN] NAME", new[] { ("-aG GRUPPE", "zu Gruppe hinzufügen (a = anhängen!)"), ("-s SHELL", "Shell ändern"), ("-L", "Konto sperren"), ("-U", "Konto entsperren"), ("-l NEU", "umbenennen") }, "sudo usermod -aG sudo anna"),
        ["userdel"] = new("Benutzer löschen", "userdel [OPTIONEN] NAME", new[] { ("-r", "Home-Verzeichnis und Mail mit löschen") }),
        ["groupadd"] = new("Neue Gruppe anlegen", "groupadd [OPTIONEN] GRUPPE", new[] { ("-g GID", "Gruppen-ID festlegen") }),
        ["groupdel"] = new("Gruppe löschen", "groupdel GRUPPE", Array.Empty<(string, string)>()),
        ["gpasswd"] = new("Gruppenmitglieder verwalten", "gpasswd -a|-d BENUTZER GRUPPE", new[] { ("-a", "hinzufügen"), ("-d", "entfernen") }),
        ["passwd"] = new("Passwort ändern", "passwd [OPTIONEN] [BENUTZER]", new[] { ("-l", "Konto sperren"), ("-u", "entsperren"), ("-S", "Status anzeigen") }),
        ["getent"] = new("Einträge aus Systemdatenbanken holen", "getent DATENBANK [SCHLÜSSEL]…", new[] { ("passwd", "Benutzer"), ("group", "Gruppen"), ("hosts", "Rechnernamen") }, "getent group sudo"),
        ["ps"] = new("Momentaufnahme der laufenden Prozesse", "ps [OPTIONEN]", new[] { ("aux", "alle Prozesse aller Benutzer, ausführlich (BSD-Stil)"), ("-ef", "alle Prozesse, volles Format"), ("-u NAME", "Prozesse eines Benutzers") }, "ps aux | grep nginx"),
        ["top"] = new("Prozesse live nach Last anzeigen", "top [-b -n 1]", new[] { ("q", "beenden"), ("-b -n 1", "einmalige Ausgabe") }),
        ["kill"] = new("Signal an Prozess senden", "kill [-SIGNAL] PID…", new[] { ("-15 / -TERM", "freundlich beenden (Standard)"), ("-9 / -KILL", "sofort erzwingen"), ("-1 / -HUP", "Konfiguration neu laden"), ("-l", "Signale auflisten") }, "kill 2471"),
        ["killall"] = new("Prozesse nach Namen beenden", "killall [-SIGNAL] NAME…", Array.Empty<(string, string)>()),
        ["pkill"] = new("Prozesse nach Muster beenden", "pkill [OPTIONEN] MUSTER", new[] { ("-u NAME", "nur Prozesse von NAME"), ("-f", "ganze Befehlszeile durchsuchen") }),
        ["pgrep"] = new("Prozess-IDs nach Muster suchen", "pgrep [OPTIONEN] MUSTER", new[] { ("-l", "Namen mit ausgeben"), ("-a", "ganze Befehlszeile"), ("-u NAME", "nur von Benutzer NAME") }),
        ["systemctl"] = new("systemd-Dienste steuern", "systemctl BEFEHL [DIENST]…", new[] { ("status", "Zustand anzeigen"), ("start / stop", "starten / stoppen"), ("restart / reload", "neu starten / Konfiguration neu laden"), ("enable / disable", "beim Systemstart (nicht) starten"), ("--now", "mit enable/disable: sofort starten/stoppen"), ("is-active / is-enabled", "Zustand abfragen"), ("list-units --type=service", "aktive Dienste"), ("--failed", "fehlgeschlagene Dienste") }, "sudo systemctl restart nginx"),
        ["journalctl"] = new("Das systemd-Journal lesen", "journalctl [OPTIONEN]", new[] { ("-u DIENST", "nur Meldungen eines Dienstes"), ("-n N", "die letzten N Zeilen"), ("-p err", "nur Fehler"), ("-r", "neueste zuerst"), ("-f", "live verfolgen") }, "journalctl -u ssh -n 20"),
        ["apt"] = new("Pakete verwalten (Debian/Ubuntu)", "apt BEFEHL [PAKET]…", new[] { ("update", "Paketlisten aktualisieren"), ("upgrade", "installierte Pakete aktualisieren"), ("install PAKET", "installieren"), ("remove PAKET", "entfernen (Konfiguration bleibt)"), ("purge PAKET", "entfernen inkl. Konfiguration"), ("search WORT", "Pakete suchen"), ("show PAKET", "Details"), ("list --installed", "installierte Pakete") }, "sudo apt install tree"),
        ["dpkg"] = new("Debian-Paketverwaltung (Low-Level)", "dpkg -l | -L PAKET | -s PAKET | -S DATEI", new[] { ("-l", "Pakete auflisten"), ("-L", "Dateien eines Pakets"), ("-s", "Status eines Pakets"), ("-S", "zu welchem Paket gehört eine Datei?") }),
        ["uname"] = new("Systeminformationen ausgeben", "uname [OPTION]…", new[] { ("-a", "alles"), ("-r", "Kernel-Version"), ("-n", "Rechnername"), ("-m", "Hardware-Architektur") }),
        ["hostname"] = new("Rechnernamen anzeigen oder setzen", "hostname [NAME]", new[] { ("-I", "alle IP-Adressen") }),
        ["hostnamectl"] = new("Rechnernamen dauerhaft verwalten", "hostnamectl [set-hostname NAME]", Array.Empty<(string, string)>()),
        ["uptime"] = new("Laufzeit und Last des Systems", "uptime [-p]", Array.Empty<(string, string)>()),
        ["free"] = new("Freien und belegten Arbeitsspeicher anzeigen", "free [-h|-m]", new[] { ("-h", "menschenlesbar") }),
        ["date"] = new("Datum und Uhrzeit ausgeben", "date [+FORMAT]", new[] { ("+%F", "Datum als JJJJ-MM-TT"), ("+%H:%M", "Uhrzeit"), ("+%A", "Wochentag") }, "date +%F"),
        ["env"] = new("Umgebungsvariablen anzeigen oder Befehl mit Umgebung ausführen", "env [NAME=WERT]… [BEFEHL]", Array.Empty<(string, string)>()),
        ["export"] = new("Variable an Kindprozesse weitergeben (Shell-Befehl)", "export NAME[=WERT]…", Array.Empty<(string, string)>()),
        ["which"] = new("Pfad eines Befehls finden", "which BEFEHL…", Array.Empty<(string, string)>()),
        ["type"] = new("Art eines Befehls anzeigen (Shell-Befehl)", "type NAME…", Array.Empty<(string, string)>()),
        ["man"] = new("Handbuchseiten anzeigen", "man [ABSCHNITT] SEITE", new[] { ("-k WORT", "Handbuch nach Stichwort durchsuchen") }),
        ["crontab"] = new("Zeitgesteuerte Aufträge (cron) verwalten", "crontab [-u BENUTZER] [-l|-e|-r|DATEI]", new[] { ("-l", "Einträge anzeigen"), ("-e", "bearbeiten"), ("-r", "alle Einträge löschen"), ("Format", "Minute Stunde Tag Monat Wochentag Befehl"), ("Beispiel", "30 2 * * 1 /usr/local/bin/backup.sh = montags 02:30") }),
        ["ufw"] = new("Einfache Firewall verwalten", "ufw BEFEHL", new[] { ("status [verbose|numbered]", "Zustand und Regeln"), ("enable / disable", "ein- / ausschalten"), ("allow 22/tcp", "Port freigeben"), ("deny PORT", "Port sperren"), ("allow from IP", "Rechner freigeben"), ("delete REGEL|NR", "Regel löschen") }, "sudo ufw allow ssh"),
        ["lsblk"] = new("Blockgeräte (Datenträger) auflisten", "lsblk", Array.Empty<(string, string)>()),
        ["ip"] = new("Netzwerk anzeigen und konfigurieren", "ip OBJEKT BEFEHL", new[] { ("ip a", "Adressen aller Schnittstellen"), ("ip r", "Routing-Tabelle (Standard-Gateway)"), ("ip link", "Schnittstellen"), ("-br", "kurze Ausgabe") }, "ip -br a"),
        ["ping"] = new("Erreichbarkeit eines Rechners prüfen", "ping [-c ANZAHL] ZIEL", new[] { ("-c N", "nach N Paketen aufhören") }, "ping -c 3 server01"),
        ["ss"] = new("Netzwerkverbindungen und offene Ports anzeigen", "ss [OPTIONEN]", new[] { ("-t", "TCP"), ("-u", "UDP"), ("-l", "nur lauschende Sockets"), ("-n", "Ports als Zahlen"), ("-p", "Prozess anzeigen (root)") }, "sudo ss -tulpn"),
        ["curl"] = new("Daten von URLs abrufen", "curl [OPTIONEN] URL", new[] { ("-I", "nur HTTP-Kopfzeilen"), ("-o DATEI", "in Datei speichern"), ("-O", "unter entferntem Namen speichern"), ("-s", "still") }, "curl -I http://localhost"),
        ["wget"] = new("Dateien aus dem Netz herunterladen", "wget [OPTIONEN] URL", new[] { ("-O DATEI", "Zieldatei"), ("-q", "still") }),
        ["ssh"] = new("Sichere Anmeldung auf entferntem Rechner", "ssh [-p PORT] [BENUTZER@]RECHNER [BEFEHL]", new[] { ("-p PORT", "anderer Port"), ("exit", "Verbindung beenden") }, "ssh admin@server01"),
        ["scp"] = new("Dateien per SSH kopieren", "scp QUELLE BENUTZER@RECHNER:PFAD", Array.Empty<(string, string)>()),
        ["ssh-keygen"] = new("SSH-Schlüsselpaar erzeugen", "ssh-keygen [-t ed25519] [-f DATEI]", Array.Empty<(string, string)>()),
        ["ssh-copy-id"] = new("Öffentlichen Schlüssel auf Server hinterlegen", "ssh-copy-id BENUTZER@RECHNER", Array.Empty<(string, string)>()),
        ["nano"] = new("Einfacher Texteditor", "nano DATEI", new[] { ("Strg+O", "speichern"), ("Strg+X", "beenden") }),
        ["history"] = new("Befehlsverlauf anzeigen (Shell-Befehl)", "history [N]", Array.Empty<(string, string)>()),
        ["alias"] = new("Abkürzungen für Befehle (Shell-Befehl)", "alias [NAME='BEFEHL']", Array.Empty<(string, string)>(), "alias ll='ls -l'"),
        ["seq"] = new("Zahlenfolgen ausgeben", "seq [START [SCHRITT]] ENDE", Array.Empty<(string, string)>()),
        ["test"] = new("Bedingungen prüfen (auch [ … ])", "test AUSDRUCK", new[] { ("-f DATEI", "ist eine Datei"), ("-d DATEI", "ist ein Verzeichnis"), ("-e DATEI", "existiert"), ("-z TEXT", "Text ist leer"), ("A -eq B", "Zahlen gleich"), ("A = B", "Texte gleich") }),
        ["read"] = new("Eine Zeile einlesen (Shell-Befehl)", "read [-p TEXT] NAME…", Array.Empty<(string, string)>()),
    };

    public static string? Kurz(string name)
    {
        if (!Daten.TryGetValue(name, out var e)) return null;
        var sb = new StringBuilder();
        sb.Append("Aufruf: ").Append(e.Aufruf).Append('\n').Append(e.Kurz).Append(".\n");
        if (e.Optionen.Length > 0) sb.Append('\n');
        foreach (var (o, t) in e.Optionen) sb.Append("  ").Append(o.PadRight(24)).Append(' ').Append(t).Append('\n');
        if (e.Beispiel != "") sb.Append("\nBeispiel: ").Append(e.Beispiel).Append('\n');
        return sb.ToString();
    }

    public static string? Man(string name)
    {
        if (!Daten.TryGetValue(name, out var e)) return null;
        var kopf = $"{name.ToUpperInvariant()}(1)";
        var sb = new StringBuilder();
        sb.Append(kopf.PadRight(30)).Append("LinuxLab-Handbuch").Append(kopf.PadLeft(30)).Append("\n\n");
        sb.Append("BEZEICHNUNG\n       ").Append(name).Append(" - ").Append(e.Kurz).Append("\n\n");
        sb.Append("ÜBERSICHT\n       ").Append(e.Aufruf).Append("\n\n");
        if (e.Optionen.Length > 0)
        {
            sb.Append("OPTIONEN\n");
            foreach (var (o, t) in e.Optionen) sb.Append("       ").Append(o).Append("\n              ").Append(t).Append("\n\n");
        }
        if (e.Beispiel != "") sb.Append("BEISPIEL\n       ").Append(e.Beispiel).Append("\n\n");
        sb.Append("SIEHE AUCH\n       ").Append(name).Append(" --help, man -k STICHWORT\n");
        return sb.ToString();
    }

    public static IEnumerable<string> Apropos(string wort) =>
        Daten.Where(d => d.Key.Contains(wort, StringComparison.OrdinalIgnoreCase) || d.Value.Kurz.Contains(wort, StringComparison.OrdinalIgnoreCase))
             .OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => $"{d.Key} (1)".PadRight(20) + "- " + d.Value.Kurz);

    public static int HelpBefehl(Aufruf a)
    {
        if (a.Args.Count > 0)
        {
            if (Kurz(a.Args[0]) is { } k) { a.Text(k); return 0; }
            a.Err.Schreiben($"bash: help: Keine Hilfethemen passen zu „{a.Args[0]}“. Versuchen Sie »man {a.Args[0]}«.\n");
            return 1;
        }
        a.Zeile("GNU bash, Version 5.2.21(1)-release (x86_64-pc-linux-gnu) – LinuxLab-Simulation");
        a.Zeile("Eingebaute Shell-Befehle: cd pwd echo printf export unset alias source exit read test [ [[ type history umask");
        a.Zeile("Steuerung: if … then … fi, for … do … done, while, case … esac, Funktionen name() { … }");
        a.Zeile("Mehr zu einem Befehl: help NAME, NAME --help oder man NAME.");
        return 0;
    }
}
