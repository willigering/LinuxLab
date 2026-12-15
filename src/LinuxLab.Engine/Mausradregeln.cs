namespace LinuxLab.Engine;

/// <summary>
/// Regeln für das Mausrad über kleinen, eingebetteten Anzeigen (Code-, Terminal-, Ausgabe-Kästen, Textfelder) in scrollenden Seiten.
/// Ohne Fenster testbar. Die Umsetzung in der Oberfläche steht in Mausrad.cs.
/// </summary>
public static class Mausradregeln
{
    /// <summary>Kleinste Strecke in Pixeln, ab der ein Bereich als „kann scrollen“ gilt.</summary>
    public const double Toleranz = 0.5;

    /// <summary>
    /// Gibt ein Scrollbereich das Mausrad an den äußeren Bereich weiter?
    /// Ja, wenn er ausdrücklich so markiert ist, wenn er gar nicht senkrecht scrollen darf (nur waagerechte Leiste)
    /// oder wenn es nichts zu scrollen gibt. So kann eine kleine Anzeige das Rad nie festhalten.
    /// </summary>
    /// <param name="ausdruecklich">Der Bereich ist mit Mausrad.Durchreichen markiert.</param>
    /// <param name="senkrechtMoeglich">Die senkrechte Leiste ist nicht abgeschaltet.</param>
    /// <param name="scrollbareHoehe">Wie viele Pixel der Inhalt höher ist als der sichtbare Teil.</param>
    public static bool SollDurchreichen(bool ausdruecklich, bool senkrechtMoeglich, double scrollbareHoehe)
        => ausdruecklich || !senkrechtMoeglich || scrollbareHoehe <= Toleranz;

    /// <summary>Umschalt+Mausrad scrollt eine lange Zeile waagerecht, wenn sie breiter ist als der sichtbare Teil.</summary>
    public static bool ScrolltWaagerecht(bool umschalt, double scrollbareBreite) => umschalt && scrollbareBreite > Toleranz;
}
