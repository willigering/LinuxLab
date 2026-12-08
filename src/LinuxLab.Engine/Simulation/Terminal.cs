namespace LinuxLab.Engine.Simulation;

/// <summary>Haken, damit die App interne Fehler protokollieren kann.</summary>
public static class SimulationsFehler
{
    public static Action<Exception, string>? Melden { get; set; }
}

/// <summary>Ergebnis einer Terminaleingabe.</summary>
public sealed class TerminalAntwort
{
    public List<(string Text, bool Fehler)> Stuecke { get; init; } = new();
    public bool Leeren { get; init; }
    public bool Fortsetzung { get; init; }
    public Terminalwunsch? Editor { get; init; }
    public string Prompt { get; init; } = "";
    public int Status { get; init; }
    public string Text => string.Concat(Stuecke.Select(s => s.Text));
    public string NurNormal => string.Concat(Stuecke.Where(s => !s.Fehler).Select(s => s.Text));
}

/// <summary>
/// Ein Terminal: verwaltet Sitzungen (sudo -i, su, ssh), mehrzeilige Eingaben, den Editor und den Verlauf.
/// Der Verlauf (Eintraege) kann 1:1 auf einer frischen Maschine wiederholt werden – darauf baut der Prüfer auf.
/// </summary>
public sealed class Terminal
{
    public const string EditKennung = "\u0001EDIT ";
    public const string CronKennung = "\u0001CRON ";

    public Maschine Lokal { get; }
    readonly Stack<Shell> sitzungen = new();
    string puffer = "";
    Terminalwunsch? offenerEditor;

    /// <summary>Alle ausgeführten Eingaben in Reihenfolge (inkl. gespeicherter Editor-Inhalte).</summary>
    public List<string> Eintraege { get; } = new();
    /// <summary>Normale Ausgabe (stdout) jeder Eingabe auf oberster Ebene.</summary>
    public List<string> Ausgaben { get; } = new();

    public Terminal(Maschine m, Shell? start = null)
    {
        Lokal = m;
        sitzungen.Push(start ?? Welt.Sitzung(m));
    }

    public Shell Aktuell => sitzungen.Peek();
    public Shell Basis => sitzungen.Last();
    public bool WartetAufFortsetzung => puffer.Length > 0;
    public bool EditorOffen => offenerEditor is not null;
    public string Prompt => puffer.Length > 0 ? "> " : Aktuell.Prompt();

    public TerminalAntwort Eingeben(string zeile)
    {
        if (zeile.StartsWith(EditKennung, StringComparison.Ordinal) || zeile.StartsWith(CronKennung, StringComparison.Ordinal))
            return EditorEintragAnwenden(zeile);
        var quelle = puffer.Length > 0 ? puffer + "\n" + zeile : zeile;
        try { Parser.Parsen(quelle); }
        catch (UnvollstaendigException)
        {
            puffer = quelle;
            return new TerminalAntwort { Fortsetzung = true, Prompt = "> " };
        }
        catch (SyntaxFehler) { }
        puffer = "";
        if (quelle.Trim().Length == 0) return new TerminalAntwort { Prompt = Prompt };
        Eintraege.Add(quelle);
        var basisHist = Basis.Historie;
        basisHist.Add(quelle.Replace("\n", "; ").Replace("do; ", "do ").Replace("then; ", "then "));

        var senke = new TerminalSenke();
        var sh = Aktuell;
        sh.Wunsch = null;
        int st;
        bool leeren = false;
        Terminalwunsch? editor = null;
        try { st = sh.Ausfuehren(quelle, senke.Normal, senke.Fehler); }
        catch (ExitSignal x) { st = x.Code; sh.Wunsch = new Terminalwunsch { Art = Wunsch.Beenden }; }
        catch (ReturnSignal r) { st = r.Code; }
        catch (SchleifenSignal) { st = 0; }
        catch (Exception x) when (x is not OutOfMemoryException)
        {
            st = 1;
            senke.Fehler.Schreiben("LinuxLab: Dieser Befehl konnte in der Simulation nicht ausgeführt werden (" + x.GetType().Name + ").\n");
            SimulationsFehler.Melden?.Invoke(x, quelle);
        }
        sh.Status = st;
        var w = sh.Wunsch;
        sh.Wunsch = null;
        if (w is not null)
        {
            switch (w.Art)
            {
                case Wunsch.Leeren: leeren = true; break;
                case Wunsch.Editor: editor = w; offenerEditor = w; break;
                case Wunsch.NeueSitzung when w.Sitzung is not null:
                    if (sitzungen.Count >= 8) senke.Fehler.Schreiben("LinuxLab: Zu viele verschachtelte Sitzungen.\n");
                    else sitzungen.Push(w.Sitzung);
                    break;
                case Wunsch.Beenden:
                    if (sitzungen.Count > 1)
                    {
                        var alt = sitzungen.Pop();
                        if (alt.M != Aktuell.M) senke.Normal.Schreiben($"Abgemeldet\nVerbindung zu {alt.M.Hostname} geschlossen.\n");
                        else senke.Normal.Schreiben("Abgemeldet\n");
                    }
                    else senke.Normal.Schreiben("LinuxLab: Das ist deine Hauptsitzung – sie bleibt offen.\n");
                    break;
            }
        }
        Ausgaben.Add(senke.NurNormal);
        return new TerminalAntwort { Stuecke = senke.Stuecke, Leeren = leeren, Editor = editor, Prompt = Prompt, Status = st };
    }

    /// <summary>Der Editor wurde mit Speichern geschlossen.</summary>
    public TerminalAntwort EditorSpeichern(string inhalt)
    {
        var w = offenerEditor;
        offenerEditor = null;
        if (w is null) return new TerminalAntwort { Prompt = Prompt };
        var wer = w.Sitzung?.Wer.Name ?? Aktuell.Wer.Name;
        string eintrag = w.Zweck.StartsWith("cron:") ? CronKennung + w.Zweck[5..] + "\n" + inhalt : EditKennung + wer + " " + w.Pfad + "\n" + inhalt;
        return EditorEintragAnwenden(eintrag);
    }

    public void EditorVerwerfen() => offenerEditor = null;

    /// <summary>Strg+C: eine angefangene mehrzeilige Eingabe verwerfen.</summary>
    public void Abbrechen() => puffer = "";

    TerminalAntwort EditorEintragAnwenden(string eintrag)
    {
        var senke = new TerminalSenke();
        int nl = eintrag.IndexOf('\n');
        var kopf = nl < 0 ? eintrag : eintrag[..nl];
        var inhalt = nl < 0 ? "" : eintrag[(nl + 1)..];
        var m = Aktuell.M;
        int st = 0;
        if (kopf.StartsWith(CronKennung, StringComparison.Ordinal))
        {
            var user = kopf[CronKennung.Length..].Trim();
            st = BefehleSystem.CronInstallieren(m, user, inhalt, senke.Fehler);
            if (st == 0) senke.Normal.Schreiben("crontab: installing new crontab\n");
        }
        else
        {
            var rest = kopf[EditKennung.Length..];
            int sp = rest.IndexOf(' ');
            var user = rest[..sp]; var pfad = rest[(sp + 1)..];
            var wer = m.Benutzer(user) ?? Aktuell.Wer;
            try
            {
                if (inhalt.Length > 0 && !inhalt.EndsWith('\n')) inhalt += "\n";
                m.Fs.DateiSchreiben(pfad, inhalt, wer, false, Aktuell.Umask);
                senke.Normal.Schreiben($"[ {Werkzeug.Zeilen(inhalt).Count} Zeilen geschrieben: {pfad} ]\n");
            }
            catch (DateiFehler e) { senke.Fehler.Schreiben($"[ Fehler beim Schreiben von {pfad}: {e.Message} ]\n"); st = 1; }
        }
        if (st == 0) Eintraege.Add(eintrag);
        return new TerminalAntwort { Stuecke = senke.Stuecke, Prompt = Prompt, Status = st };
    }

    internal void EditorEintragAnwendenOeffentlich(string e) { puffer = ""; EditorEintragAnwenden(e); offenerEditor = null; }
    internal void EingebenOhneFortsetzung(string e) { puffer = ""; Eingeben(e); puffer = ""; offenerEditor = null; }

    /// <summary>Spielt einen Verlauf auf einer Maschine ab (für den Prüfer).</summary>
    public static Terminal Abspielen(Maschine m, IEnumerable<string> eintraege)
    {
        var t = new Terminal(m);
        foreach (var e in eintraege)
        {
            t.puffer = "";
            if (e.StartsWith(EditKennung, StringComparison.Ordinal) || e.StartsWith(CronKennung, StringComparison.Ordinal)) t.EditorEintragAnwenden(e);
            else t.Eingeben(e);
            t.offenerEditor = null;
        }
        return t;
    }
}
