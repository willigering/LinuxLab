using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinuxLab.Engine;

/// <summary>Was an die KI-Hilfe gesendet wird: Aufgabe, Code des Nutzers, erwartete und tatsächliche Ausgabe, Meldung der Prüfung.</summary>
public sealed record KiAnfrage(string Aufgabe, string Code, string Erwartet, string Ausgabe, string Meldung, bool MitLoesung, string AppVersion, int Stufe = 1, string Bisher = "", string? Modus = null, string Frage = "");

public sealed record KiErgebnis(bool Erfolg, string Text, IReadOnlyList<int>? Zeilen = null);

/// <summary>
/// KI-Hilfe bei falschen Antworten. Die App spricht nie direkt mit OpenAI: Der Key liegt nur auf dem Server
/// (sharplab/ki.php im Website-Repo, Feld „language“ = python), die App ruft dieses Skript auf. Ohne Oberfläche, damit testbar.
/// </summary>
public static class KiHilfe
{
    public const string Endpunkt = Produkt.KiEndpunkt;
    public const int MaxCode = 8000;
    public const int MaxText = 3000;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(45);

    /// <summary>Kürzt auf höchstens <paramref name="max"/> Zeichen (nicht mitten in einem Sonderzeichen).</summary>
    public static string Kuerzen(string? text, int max)
    {
        string t = (text ?? "").Trim();
        if (t.Length <= max) return t;
        int ende = max;
        if (char.IsHighSurrogate(t[ende - 1])) ende--;
        return t[..ende] + "\n[… gekürzt]";
    }

    /// <summary>Text der Hinweisstufe. Das simulierte Dateisystem wird nicht mitgeschickt.</summary>
    public static string Stufentext(int stufe) => Math.Clamp(stufe, 1, 5) switch
    {
        1 => "Hinweisstufe 1: Gib nur einen kurzen Denkanstoß. Nenne keine Lösung und keinen fertigen Befehl.",
        2 => "Hinweisstufe 2: Nenne das passende Linux-Thema. Schreibe noch keinen fertigen Befehl.",
        3 => "Hinweisstufe 3: Beschreibe die nötigen Teile in Worten, ohne die vollständige Lösung.",
        4 => "Hinweisstufe 4: Zeige ein kurzes Muster mit anderen Datei- und Ordnernamen, nicht die Lösung dieser Aufgabe.",
        _ => "Hinweisstufe 5: Zeige die Struktur der Lösung und ersetze konkrete Werte durch Platzhalter.",
    };

    /// <summary>JSON wie vom Server erwartet: task, code, expected, actual, message, mode ("hint", "solution", "explain" oder "ask"), question (Nachfrage), level (Nummer des Hinweises), previous (bisherige Hinweise), appVersion, website (Honeypot, leer). Kein Dateisysteminhalt.</summary>
    public static string Json(KiAnfrage a)
    {
        string modus = a.Modus ?? (a.MitLoesung ? "solution" : "hint");
        string kopf = "Programmiersprache: " + Produkt.Sprache + "\n";
        if (modus == "hint") kopf += Stufentext(a.Stufe) + "\n";
        return new JsonObject
        {
        ["task"] = Kuerzen(kopf + a.Aufgabe, MaxText),
        ["code"] = Kuerzen(a.Code, MaxCode),
        ["expected"] = Kuerzen(a.Erwartet, MaxText),
        ["actual"] = Kuerzen(a.Ausgabe, MaxText),
        ["message"] = Kuerzen(a.Meldung, MaxText),
        ["mode"] = a.Modus ?? (a.MitLoesung ? "solution" : "hint"),
        ["question"] = Kuerzen(a.Frage, 500),
        ["level"] = Math.Clamp(a.Stufe, 1, 5),
        ["previous"] = Kuerzen(a.Bisher, MaxText),
        ["appVersion"] = a.AppVersion,
        ["website"] = "",
        ["language"] = Produkt.SprachKennung,
        ["app"] = Produkt.Name,
        }.ToJsonString();
    }

    public static HttpRequestMessage Anfrage(KiAnfrage a, string url = Endpunkt)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(Json(a), Encoding.UTF8, "application/json") };
        r.Headers.Add(Produkt.ClientHeader, "1");
        r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        r.Headers.UserAgent.Add(new ProductInfoHeaderValue(Produkt.Name, a.AppVersion));
        return r;
    }

    /// <summary>Wertet die Serverantwort aus ({"ok":true,"text":"…","lines":[3,4]} bzw. {"ok":false,"error":"…"}).</summary>
    public static KiErgebnis AntwortAuswerten(int status, string? body)
    {
        try
        {
            if (JsonNode.Parse(body ?? "") is JsonObject o)
            {
                bool ok = o["ok"] is JsonValue v && v.TryGetValue<bool>(out bool b) && b;
                string? text = o["text"] is JsonValue t && t.TryGetValue<string>(out string? s) ? s : null;
                if (ok && !string.IsNullOrWhiteSpace(text))
                {
                    var zeilen = o["lines"] is JsonArray a
                        ? a.Select(z => z is JsonValue v2 && v2.TryGetValue<int>(out int n) ? n : 0).Where(n => n > 0).Distinct().Take(60).ToList()
                        : null;
                    return new(true, text.Trim(), zeilen is { Count: > 0 } ? zeilen : null);
                }
                if (o["error"] is JsonValue e && e.TryGetValue<string>(out string? fehler) && !string.IsNullOrWhiteSpace(fehler))
                    return new(false, fehler);
            }
        }
        catch (JsonException) { }
        if (status == 404) return new(false, "Die KI-Hilfe ist noch nicht eingerichtet.");
        if (status == 429) return new(false, "Du hast die KI schon oft gefragt. Versuch es später noch einmal.");
        if (status is >= 200 and < 300) return new(false, "Die Antwort der KI war nicht lesbar.");
        return new(false, $"Der Server hat mit {status} geantwortet.");
    }

    /// <summary>Fragt die KI (Timeout 45 s). Wirft nicht – Fehler stehen im Ergebnis.</summary>
    public static async Task<KiErgebnis> FragenAsync(HttpClient client, KiAnfrage a, CancellationToken ct = default, string url = Endpunkt)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);
        try
        {
            using var req = Anfrage(a, url);
            using var resp = await client.SendAsync(req, cts.Token).ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return AntwortAuswerten((int)resp.StatusCode, body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(false, "Zeitüberschreitung – die KI hat nicht rechtzeitig geantwortet."); }
        catch (HttpRequestException ex) { return new(false, "Keine Verbindung zum Server (" + ex.Message + ")."); }
    }
}
