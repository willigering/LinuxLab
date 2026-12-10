# LinuxLab – Der interaktive Linux-Trainer

Teil der DEV Suite von Gering Digital. Windows-App (WPF, .NET 10) mit einem **simulierten Linux**:
Bash, Dateisystem, Benutzer, Rechte, Prozesse, Dienste, Pakete, Cron, Logs und Netzwerk – ohne virtuelle Maschine und ohne WSL.
Nichts davon läuft auf dem echten Windows.

**Version 1.0.2** enthält den Kurs: 30 Lektionen in 6 Stufen, 240 Übungen, 120 Quizfragen, 86 Begriffe, 41 freie Aufgaben und 6 Projekte.

Entwickelt von Willi Gering, Gering Digital. MIT-Lizenz.

## Funktionen

- **Lernpfad** mit 30 Lektionen in 6 Stufen: Grundlagen, Dateien, Text und Suchen, Rechte und Benutzer, System, Netzwerk und Skripte.
  Jede Lektion hat Theorie, ein Quiz und 8 Übungen („Nächste Lektion“ ab 5 gelösten, grün bei 8/8).
- **Übungen nennen nur das Ziel.** Der Prüfer spielt deine Eingaben auf einem frischen System nach und vergleicht Ausgabe und Zustand
  (Dateien, Rechte, Benutzer, Dienste, Pakete, Crontab …) mit der Musterlösung. Zusätzliche Varianten mit anderen Daten erkennen fest eingetippte Ergebnisse.
- **Terminal** mit Prompt `user@linuxlab:~$`, Verlauf, Tab-Ergänzung, `sudo`, `su`, `ssh server01`, `nano` und `crontab -e` als Editor-Ebene.
- **Dateibaum mit Rechte-Tabelle** neben dem Terminal.
- **Freie Aufgaben** (41, drei Schwierigkeitsgrade), **Projekte** (6, z. B. Webserver einrichten, Server härten), **Begriffe** (86), **Erfolge**, **Code-Notizen**.
- **KI-Hilfe** (gestufte Hinweise, dann Lösung) mit `language: "linux"`, **Feedback** mit `app: "LinuxLab"`.
- Hintergrund: **ein** großer, eigener geometrischer Pinguin (kein offizieller Tux), der an seinem Platz erscheint, verblasst und leicht wippt.
- Im Terminal steht nie ein echter Name: Benutzer `user`, Home `/home/user`, Rechner `linuxlab`.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `src/LinuxLab` | WPF-Oberfläche |
| `src/LinuxLab.Engine` | Logik ohne UI: simulierte Bash, Dateisystem, Prüfer, Kursdaten, KI- und Feedback-Anfragen |
| `tests/LinuxLab.Tests` | xUnit-Tests (u. a. jede Übung: Musterlösung, Alternativen und Falschlösungen) |
| `werkzeuge/kurs/` | Kursgenerator → `src/LinuxLab.Engine/Inhalte/Kurs.json` |
| `werkzeuge/LxRun/` | Konsolenwerkzeug zum Prüfen des Kurses |
| `werkzeuge/logo/` | Logo und `app.ico` |
| `installer/` | Portable ZIP und NSIS-Installer |

## Bauen

```bash
dotnet build src/LinuxLab/LinuxLab.csproj -c Release -p:EnableWindowsTargeting=true
dotnet test tests/LinuxLab.Tests/LinuxLab.Tests.csproj
bash installer/release-bauen.sh release       # LinuxLab-Windows.zip + LinuxLab-Setup.exe
```

Kurs neu erzeugen und prüfen:

```bash
cd werkzeuge/kurs && python3 bauen.py
cd ../LxRun && dotnet run -c Release -- --pruefen ../../src/LinuxLab.Engine/Inhalte/Kurs.json
```

Selbsttest mit Bildschirmfotos (Windows): `LinuxLab.exe --bildschirmfotos <Ordner>`

## Lizenz

MIT-Lizenz – Copyright (c) 2026 Willi Gering, Gering Digital. Komponenten Dritter: siehe `THIRD-PARTY-NOTICES.txt`.
Linux® ist eine eingetragene Marke von Linus Torvalds.
