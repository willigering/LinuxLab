namespace LinuxLab.Engine;

/// <summary>
/// Zählt richtige Prüfungen in Folge (Übungen, freie Aufgaben, Quiz) und entscheidet, ob "Du bist ein Genie!" erscheint.
/// Ab der sechsten richtigen Antwort in Folge, also nach <see cref="Schwelle"/> Treffern, kommt der Spruch mit
/// <see cref="Wahrscheinlichkeit"/> bei jeder weiteren richtigen Antwort. Eine falsche Antwort setzt die Serie auf 0.
/// Der Zufall ist austauschbar, damit die Regel ohne Fenster testbar bleibt.
/// </summary>
public sealed class GenieSerie
{
    /// <summary>So viele richtige Antworten in Folge braucht es, bevor der Spruch überhaupt möglich ist.</summary>
    public const int Schwelle = 5;

    /// <summary>Chance auf den Spruch bei jeder weiteren richtigen Antwort.</summary>
    public const double Wahrscheinlichkeit = 0.20;

    /// <summary>Der Text, der in der Auswertung erscheint.</summary>
    public const string Spruch = "Du bist ein Genie!";

    readonly Func<double> zufall;

    /// <param name="zufall">Liefert Zahlen von 0 (einschließlich) bis 1 (ausschließlich). Ohne Angabe: echter Zufall.</param>
    public GenieSerie(Func<double>? zufall = null) => this.zufall = zufall ?? Random.Shared.NextDouble;

    /// <summary>Richtige Antworten in Folge, seit dem letzten Fehler.</summary>
    public int Serie { get; private set; }

    /// <summary>
    /// Meldet das Ergebnis einer Prüfung. Gibt true zurück, wenn bei dieser richtigen Antwort der Spruch erscheinen soll.
    /// Der Zufall wird nur gefragt, wenn die Schwelle überschritten ist.
    /// </summary>
    public bool Melde(bool richtig)
    {
        if (!richtig)
        {
            Serie = 0;
            return false;
        }
        if (Serie < int.MaxValue) Serie++;
        return Serie > Schwelle && zufall() < Wahrscheinlichkeit;
    }

    /// <summary>Setzt die Serie auf 0 (z. B. beim Wechsel des Lernstands).</summary>
    public void Zuruecksetzen() => Serie = 0;
}
