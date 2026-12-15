namespace LinuxLab.Engine;

/// <summary>Rechenregeln für den Sternenhimmel im Hintergrund. Ohne Fenster testbar.</summary>
public static class Sternenmathe
{
    /// <summary>Langsames Funkeln: weiche Welle von 0 (Stern kaum zu sehen) bis 1 (hell). <paramref name="periode"/> in Sekunden.</summary>
    public static double Funkeln(double zeit, double phase, double periode)
    {
        if (periode <= 0 || double.IsNaN(zeit) || double.IsInfinity(zeit)) return 0.5;
        double welle = 0.5 + 0.5 * Math.Sin(2 * Math.PI * zeit / periode + phase);
        return welle * welle * (3 - 2 * welle);   // sanfter Anstieg und Abfall, verweilt etwas länger bei dunkel und hell
    }

    /// <summary>Wie stark die Sternschnuppe zu sehen ist: blendet am Anfang ein und am Ende aus (0 bis 1).</summary>
    public static double SchnuppenSicht(double fortschritt) => Math.Sin(Math.Clamp(fortschritt, 0, 1) * Math.PI);
}

/// <summary>Eine Sternschnuppe im Lauf. Start und Richtung sind Anteile (0 bis 1) der Fensterfläche.</summary>
public readonly record struct Sternschnuppe(double Fortschritt, double StartX, double StartY, bool NachRechts);

/// <summary>
/// Plant die seltenen Sternschnuppen: erste nach wenigen Sekunden, danach mit langer, zufälliger Pause.
/// Es ist nie mehr als eine gleichzeitig zu sehen. Der Zufall ist austauschbar.
/// </summary>
public sealed class SternschnuppenTakt
{
    public const double ErsteMin = 4, ErsteMax = 10;
    public const double PauseMin = 14, PauseMax = 32;
    public const double Dauer = 1.4;

    readonly Func<double> zufall;
    double beginn;
    double x, y;
    bool nachRechts;

    public SternschnuppenTakt(Func<double>? zufall = null)
    {
        this.zufall = zufall ?? Random.Shared.NextDouble;
        Planen(0, ErsteMin, ErsteMax);
    }

    /// <summary>Zeitpunkt (in Sekunden), zu dem die nächste Sternschnuppe startet.</summary>
    public double NaechsterBeginn => beginn;

    void Planen(double ab, double min, double max)
    {
        beginn = ab + min + Math.Clamp(zufall(), 0, 1) * (max - min);
        x = 0.1 + 0.7 * Math.Clamp(zufall(), 0, 1);
        y = 0.04 + 0.34 * Math.Clamp(zufall(), 0, 1);
        nachRechts = zufall() < 0.65;
    }

    /// <summary>Die gerade sichtbare Sternschnuppe oder null. <paramref name="zeit"/> wächst nur (Sekunden, vom Tempo abhängig).</summary>
    public Sternschnuppe? Aktuell(double zeit)
    {
        if (zeit < beginn) return null;
        double f = (zeit - beginn) / Dauer;
        if (f >= 1)
        {
            Planen(zeit, PauseMin, PauseMax);
            return null;
        }
        return new Sternschnuppe(f, x, y, nachRechts);
    }
}
