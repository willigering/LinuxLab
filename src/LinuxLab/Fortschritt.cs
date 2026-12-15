#nullable disable
using System.IO;
using DevSuite.Speicherung;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinuxLab;

/// <summary>Alles, was sich LinuxLab merkt. Lernstand → fortschritt.json am gewählten Speicherort (Standard %AppData%\LinuxLab),
/// lokale Einstellungen → %AppData%\LinuxLab\einstellungen.json. Ohne WPF, damit die Tests es mitkompilieren können.</summary>
public sealed class Fortschritt
{
    public HashSet<string> GeloesteAufgaben { get; set; } = new();
    /// <summary>Erledigte freie Aufgaben – getrennt vom Lektionsfortschritt.</summary>
    public HashSet<string> ErledigteFreieAufgaben { get; set; } = new();
    public string LetzteFreieAufgabe { get; set; }
    /// <summary>Gelöste Projektschritte (Id des Schritts).</summary>
    public HashSet<string> ErledigteProjektschritte { get; set; } = new();
    /// <summary>Beste Anzahl richtiger Quiz-Antworten je Lektion.</summary>
    public Dictionary<string, int> QuizPunkte { get; set; } = new();
    public HashSet<string> GeleseneLektionen { get; set; } = new();
    public string LetzteLektion { get; set; }
    /// <summary>Im Terminal ausgeführte Befehle (alle Seiten zusammen).</summary>
    public int Befehle { get; set; }
    /// <summary>Befehle im freien Terminal.</summary>
    public int TerminalBefehle { get; set; }
    public int Pruefungen { get; set; }
    public bool TippGenutzt { get; set; }
    public bool RootGewesen { get; set; }
    public bool AllesFreigeschaltet { get; set; }
    public double Schriftgroesse { get; set; } = 14;
    public string Design { get; set; } = "linux";
    public bool Hintergrund { get; set; } = true;
    public double HintergrundStufe { get; set; } = 0.6;
    public double HintergrundTempo { get; set; } = 0.6;
    /// <summary>Animierter Sternenhimmel hinter dem Pinguin (Helligkeit und Tempo teilt er sich mit dem Pinguin).</summary>
    public bool Sternenhimmel { get; set; } = true;
    public bool UpdateBeimStart { get; set; } = true;
    public string UpdateUebersprungen { get; set; }
    public DateTime ErsterStart { get; set; } = DateTime.Now;

    public static string Ordner => Speicherort.StandardOrdner;
    public static string LernstandOrdner { get; set; }
    public static string Datei => Speicherort.LernstandDatei(LernstandOrdner ?? Ordner);
    public static string EinstellungenDatei => Path.Combine(Ordner, "einstellungen.json");
    internal static bool GlobalVerwaltet { get; private set; }
    public static string StartHinweis { get; set; }
    public static event Action<Exception> Speicherfehler;
    static bool speicherfehlerGemeldet;

    /// <summary>Diese Werte bleiben auf jedem Rechner lokal, nur der Rest wandert mit dem Lernstand.</summary>
    public static readonly string[] EinstellungsFelder =
        { nameof(Schriftgroesse), nameof(Design), nameof(Hintergrund), nameof(HintergrundStufe), nameof(HintergrundTempo), nameof(Sternenhimmel),
          nameof(AllesFreigeschaltet), nameof(UpdateBeimStart), nameof(UpdateUebersprungen) };

    static readonly JsonSerializerOptions Optionen = new() { WriteIndented = true };

    public static void Protokoll(Exception ex, string quelle) =>
        LinuxLab.Engine.FehlerProtokoll.Schreiben(Path.Combine(Ordner, "fehler.log"), ex, quelle);

    public static Fortschritt Laden()
    {
        StartHinweis = null;
        string basis = Speicherort.LeseBasis();
        string ordner = Speicherort.LernstandOrdner(basis);
        string lokal = Speicherort.LernstandDatei(Speicherort.StandardOrdner);
        var startort = GlobalerLernstand.Ermitteln(Speicherort.Unterordner, Speicherort.LernstandDatei(ordner), lokal);
        GlobalVerwaltet = startort.Global;
        if (GlobalVerwaltet)
        {
            ordner = Path.GetDirectoryName(startort.Datei);
            StartHinweis = startort.Hinweis;
        }
        else if (basis != null && !Speicherort.IstBeschreibbar(ordner, out var fehler))
        {
            Protokoll(new IOException($"Lernstand-Ordner nicht erreichbar: {ordner} – {fehler}"), "Speicherort beim Start");
            StartHinweis = $"Der Ordner für deinen Lernstand ist gerade nicht erreichbar:\n{ordner}\n\nLinuxLab benutzt deshalb wieder den Standard-Ordner. In den Einstellungen kannst du den Ordner neu wählen.";
            try { Speicherort.SchreibeBasis(null); } catch { }
            ordner = Speicherort.StandardOrdner;
        }
        LernstandOrdner = ordner;

        Fortschritt f = LadeDatei(Datei) ?? new Fortschritt();
        Fortschritt e = LadeDatei(EinstellungenDatei);
        if (e != null) f.UebernimmEinstellungen(e);
        f.Bereinigen();
        return f;
    }

    public static Fortschritt LadeDatei(string datei)
    {
        try
        {
            if (File.Exists(datei)) return AusJson(File.ReadAllText(datei));
        }
        catch (Exception ex)
        {
            Protokoll(ex, "Laden " + datei);
            try { File.Copy(datei, datei + ".kaputt", true); } catch { }
        }
        return null;
    }

    public void UebernimmEinstellungen(Fortschritt q)
    {
        foreach (var name in EinstellungsFelder)
        {
            var p = typeof(Fortschritt).GetProperty(name);
            p.SetValue(this, p.GetValue(q));
        }
    }

    public void UebernimmLernstand(Fortschritt q)
    {
        foreach (var p in typeof(Fortschritt).GetProperties().Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && !EinstellungsFelder.Contains(p.Name)))
            p.SetValue(this, p.GetValue(q));
        Bereinigen();
    }

    public string LernstandJson()
    {
        var obj = JsonSerializer.SerializeToNode(this, Optionen).AsObject();
        foreach (var name in EinstellungsFelder) obj.Remove(name);
        return obj.ToJsonString(Optionen);
    }

    public string EinstellungenJson()
    {
        var alles = JsonSerializer.SerializeToNode(this, Optionen).AsObject();
        var obj = new JsonObject();
        foreach (var name in EinstellungsFelder) obj[name] = alles[name]?.DeepClone();
        return obj.ToJsonString(Optionen);
    }

    public static Fortschritt AusJson(string json)
    {
        var f = JsonSerializer.Deserialize<Fortschritt>(json) ?? new Fortschritt();
        f.Bereinigen();
        return f;
    }

    public void Bereinigen()
    {
        GeloesteAufgaben = Ohne(GeloesteAufgaben);
        GeleseneLektionen = Ohne(GeleseneLektionen);
        ErledigteFreieAufgaben = Ohne(ErledigteFreieAufgaben);
        ErledigteProjektschritte = Ohne(ErledigteProjektschritte);
        if (string.IsNullOrWhiteSpace(LetzteFreieAufgabe)) LetzteFreieAufgabe = null;
        if (string.IsNullOrWhiteSpace(LetzteLektion)) LetzteLektion = null;
        QuizPunkte = QuizPunkte == null ? new() : QuizPunkte.Where(kv => !string.IsNullOrWhiteSpace(kv.Key)).ToDictionary(kv => kv.Key, kv => Math.Max(0, kv.Value));
        Schriftgroesse = Zahl(Schriftgroesse, 10, 24, 14);
        if (Design is not ("linux" or "eisblau" or "schnee")) Design = "linux";
        HintergrundStufe = Zahl(HintergrundStufe, 0, 1, 0.6);
        HintergrundTempo = Zahl(HintergrundTempo, 0.2, 2.0, 0.6);
        if (ErsterStart == default || ErsterStart > DateTime.Now.AddDays(1)) ErsterStart = DateTime.Now;
        Befehle = Math.Max(0, Befehle);
        TerminalBefehle = Math.Max(0, TerminalBefehle);
        Pruefungen = Math.Max(0, Pruefungen);
    }

    static HashSet<string> Ohne(HashSet<string> menge) =>
        menge == null ? new() : new HashSet<string>(menge.Where(s => !string.IsNullOrWhiteSpace(s)));

    static double Zahl(double wert, double min, double max, double standard) =>
        double.IsNaN(wert) || double.IsInfinity(wert) || wert < min || wert > max ? standard : wert;

    public void Speichern()
    {
        try { Speicherort.AtomarSchreiben(EinstellungenDatei, EinstellungenJson()); }
        catch (Exception ex) { Protokoll(ex, "Einstellungen speichern"); }
        try { Speicherort.AtomarSchreiben(Datei, LernstandJson()); }
        catch (Exception ex)
        {
            Protokoll(ex, "Lernstand speichern");
            if (!speicherfehlerGemeldet) { speicherfehlerGemeldet = true; try { Speicherfehler?.Invoke(ex); } catch { } }
        }
    }
}
