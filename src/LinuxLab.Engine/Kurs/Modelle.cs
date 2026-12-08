using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinuxLab.Engine.Kurs;

public sealed class Pruefung
{
    [JsonPropertyName("probe")] public string Probe { get; set; } = "";
    [JsonPropertyName("fehler")] public string Fehler { get; set; } = "";
}

public sealed class Uebung
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("titel")] public string Titel { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("ziele")] public List<string> Ziele { get; set; } = new();
    [JsonPropertyName("setup")] public List<string> Setup { get; set; } = new();
    [JsonPropertyName("varianten")] public List<List<string>> Varianten { get; set; } = new();
    [JsonPropertyName("loesung")] public List<string> Loesung { get; set; } = new();
    [JsonPropertyName("alternativen")] public List<List<string>> Alternativen { get; set; } = new();
    [JsonPropertyName("falsch")] public List<List<string>> Falsch { get; set; } = new();
    [JsonPropertyName("pruefungen")] public List<Pruefung> Pruefungen { get; set; } = new();
    /// <summary>"" = keine Ausgabeprüfung, "gleich", "menge" (Zeilen ohne Reihenfolge), "enthaelt".</summary>
    [JsonPropertyName("ausgabe")] public string Ausgabe { get; set; } = "";
    [JsonPropertyName("hinweis")] public string Hinweis { get; set; } = "";
    [JsonPropertyName("schwierigkeit")] public string Schwierigkeit { get; set; } = "";
    [JsonPropertyName("thema")] public string Thema { get; set; } = "";
}

public sealed class TheorieBlock
{
    [JsonPropertyName("h")] public string? Ueberschrift { get; set; }
    [JsonPropertyName("p")] public string? Absatz { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("tipp")] public string? Tipp { get; set; }
    [JsonPropertyName("liste")] public List<string>? Liste { get; set; }
}

public sealed class Quizfrage
{
    [JsonPropertyName("frage")] public string Frage { get; set; } = "";
    [JsonPropertyName("antworten")] public List<string> Antworten { get; set; } = new();
    [JsonPropertyName("richtig")] public int Richtig { get; set; }
    [JsonPropertyName("erklaerung")] public string Erklaerung { get; set; } = "";
}

public sealed class Lektion
{
    [JsonPropertyName("nr")] public int Nr { get; set; }
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("stufe")] public int Stufe { get; set; }
    [JsonPropertyName("titel")] public string Titel { get; set; } = "";
    [JsonPropertyName("kurz")] public string Kurz { get; set; } = "";
    [JsonPropertyName("theorie")] public List<TheorieBlock> Theorie { get; set; } = new();
    [JsonPropertyName("quiz")] public List<Quizfrage> Quiz { get; set; } = new();
    [JsonPropertyName("uebungen")] public List<Uebung> Uebungen { get; set; } = new();
}

public sealed class Stufe
{
    [JsonPropertyName("nr")] public int Nr { get; set; }
    [JsonPropertyName("titel")] public string Titel { get; set; } = "";
    [JsonPropertyName("beschreibung")] public string Beschreibung { get; set; } = "";
}

public sealed class Begriff
{
    [JsonPropertyName("begriff")] public string Name { get; set; } = "";
    [JsonPropertyName("erklaerung")] public string Erklaerung { get; set; } = "";
    [JsonPropertyName("beispiel")] public string Beispiel { get; set; } = "";
    [JsonPropertyName("kategorie")] public string Kategorie { get; set; } = "";
}

public sealed class Projekt
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("titel")] public string Titel { get; set; } = "";
    [JsonPropertyName("beschreibung")] public string Beschreibung { get; set; } = "";
    [JsonPropertyName("schritte")] public List<Uebung> Schritte { get; set; } = new();
}

public sealed class Kursinhalt
{
    [JsonPropertyName("stufen")] public List<Stufe> Stufen { get; set; } = new();
    [JsonPropertyName("lektionen")] public List<Lektion> Lektionen { get; set; } = new();
    [JsonPropertyName("freie")] public List<Uebung> FreieAufgaben { get; set; } = new();
    [JsonPropertyName("projekte")] public List<Projekt> Projekte { get; set; } = new();
    [JsonPropertyName("begriffe")] public List<Begriff> Begriffe { get; set; } = new();

    public IEnumerable<Uebung> AlleUebungen() =>
        Lektionen.SelectMany(l => l.Uebungen).Concat(FreieAufgaben).Concat(Projekte.SelectMany(p => p.Schritte));
}

public static class KursLader
{
    static Kursinhalt? cache;

    public static Kursinhalt Laden()
    {
        if (cache is not null) return cache;
        var asm = typeof(KursLader).Assembly;
        using var s = asm.GetManifestResourceStream("LinuxLab.Inhalte.Kurs.json") ?? throw new InvalidOperationException("Kursdaten fehlen.");
        cache = JsonSerializer.Deserialize<Kursinhalt>(s) ?? throw new InvalidOperationException("Kursdaten ungültig.");
        return cache;
    }

    public static Kursinhalt LadenAus(string json) => JsonSerializer.Deserialize<Kursinhalt>(json)!;
}
