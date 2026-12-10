#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace GeringDigital.Chiquita;

/// <summary>Was die KI bei jeder Frage zu sehen bekommt – wird frisch aus dem Programm gelesen.</summary>
public sealed record ChiquitaKontext(string Programm, string Code, string Konsole, string Zusatz = "");

public sealed record ChiquitaNachricht(bool VomNutzer, string Text);

public sealed record ChiquitaAntwort(bool Erfolg, string Text);

/// <summary>
/// Fragt über das Skript auf geringdigital.de (sharplab/ki.php, Modus "chat"). Der API-Key liegt nur dort,
/// die App kennt ihn nicht. Ohne Oberfläche.
/// </summary>
public static class ChiquitaKi
{
    public const string Endpunkt = "https://geringdigital.de/sharplab/ki.php";
    const int MaxCode = 12_000, MaxKonsole = 6000, MaxZusatz = 6000, MaxVerlauf = 6000, MaxFrage = 2000;

    static readonly JsonSerializerOptions Lesbar = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static string Sprache(string programm) => programm switch
    {
        "C#Lab" => "csharp",
        "PythonLab" => "python",
        "JSLab" => "javascript",
        "SQLLab" => "sql",
        "LinuxLab" => "linux",
        "NetLab" => "netzwerk",
        _ => "",
    };

    /// <summary>Bei Konsole und Gespräch bleibt das Ende (das Neueste), sonst der Anfang.</summary>
    static string Kuerzen(string? text, int max, bool ende = false)
    {
        string t = (text ?? "").Trim();
        if (t.Length <= max) return t;
        return ende ? "[…]\n" + t[^(max - 10)..] : t[..(max - 10)] + "\n[…]";
    }

    public static string Json(ChiquitaKontext k, IReadOnlyList<ChiquitaNachricht> verlauf, string frage) => new JsonObject
    {
        ["mode"] = "chat",
        ["language"] = Sprache(k.Programm),
        ["app"] = k.Programm,
        ["code"] = Kuerzen(k.Code, MaxCode),
        ["actual"] = Kuerzen(k.Konsole, MaxKonsole, ende: true),
        ["task"] = Kuerzen(k.Zusatz, MaxZusatz),
        ["previous"] = Kuerzen(string.Join("\n\n", verlauf.Select(n => (n.VomNutzer ? "Nutzer: " : "KI: ") + n.Text)), MaxVerlauf, ende: true),
        ["question"] = Kuerzen(frage, MaxFrage),
        ["website"] = "",
    }.ToJsonString(Lesbar);

    public static HttpRequestMessage Anfrage(ChiquitaKontext k, IReadOnlyList<ChiquitaNachricht> verlauf, string frage)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, Endpunkt) { Content = new StringContent(Json(k, verlauf, frage), Encoding.UTF8, "application/json") };
        r.Headers.Add("X-SharpLab-Client", "1");
        return r;
    }

    /// <summary>Serverantwort: {"ok":true,"text":"…"} bzw. {"ok":false,"error":"…"}.</summary>
    public static ChiquitaAntwort Auswerten(int status, string? body)
    {
        try
        {
            if (JsonNode.Parse(body ?? "") is JsonObject o)
            {
                string text = o["text"]?.ToString() ?? "";
                if (o["ok"]?.ToString() == "true" && text.Trim().Length > 0) return new(true, text.Trim());
                if (o["error"]?.ToString() is { Length: > 0 } fehler) return new(false, fehler);
            }
        }
        catch (JsonException) { }
        return new(false, status == 404 ? "Die KI-Hilfe ist noch nicht eingerichtet." : "Der Server hat mit " + status + " geantwortet.");
    }

    public static async Task<ChiquitaAntwort> FragenAsync(HttpClient client, ChiquitaKontext kontext,
        IReadOnlyList<ChiquitaNachricht> verlauf, string frage, CancellationToken ct)
    {
        try
        {
            using var anfrage = Anfrage(kontext, verlauf, frage);
            using var antwort = await client.SendAsync(anfrage, ct).ConfigureAwait(false);
            return Auswerten((int)antwort.StatusCode, await antwort.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(false, "Zeitüberschreitung – die KI hat nicht rechtzeitig geantwortet."); }
        catch (HttpRequestException ex) { return new(false, "Keine Verbindung zum Server (" + ex.Message + ")."); }
    }

    /// <summary>Zerlegt eine Antwort in Text- und Codeteile (```).</summary>
    public static List<(bool IstCode, string Text)> Teile(string antwort)
    {
        var teile = new List<(bool, string)>();
        var puffer = new StringBuilder();
        bool code = false;
        void Abschliessen()
        {
            string t = puffer.ToString().Trim('\n');
            if (t.Trim().Length > 0) teile.Add((code, t));
            puffer.Clear();
        }
        foreach (var zeile in antwort.Replace("\r\n", "\n").Split('\n'))
        {
            if (zeile.TrimStart().StartsWith("```", StringComparison.Ordinal)) { Abschliessen(); code = !code; }
            else puffer.Append(zeile).Append('\n');
        }
        Abschliessen();
        return teile;
    }
}
