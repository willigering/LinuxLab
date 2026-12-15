using System.Windows;
using System.Windows.Media;
using LinuxLab.Engine;

namespace LinuxLab;

/// <summary>
/// Leiser Sternenhimmel hinter dem Pinguin: Sterne funkeln sehr langsam (sie blenden ein und aus, nichts fällt oder fließt),
/// ab und zu zieht eine Sternschnuppe vorbei. Läuft mit höchstens 30 Bildern pro Sekunde und steht still,
/// wenn er ausgeschaltet, das Fenster minimiert oder inaktiv ist oder Windows Animationen abschaltet.
/// </summary>
public sealed class Sternenhimmel : FrameworkElement
{
    const int MaxSterne = 170;
    const int Stufen = 16;
    const int SchweifTeile = 12;
    const double BildAbstand = 1.0 / 30;

    readonly record struct Stern(double X, double Y, double Radius, double Helligkeit, double Periode, double Phase, bool Warm, bool Glitzer);

    static readonly Color Eis = Color.FromRgb(0xCF, 0xE6, 0xF2);
    static readonly Color Warm = Color.FromRgb(0xF2, 0xB4, 0x6A);

    static readonly Stern[] Sterne = Erzeuge();

    // Vorbereitete, eingefrorene Pinsel in 16 Helligkeitsstufen: im Takt wird nichts neu angelegt.
    static readonly Brush[] EisPinsel = PinselReihe(Eis);
    static readonly Brush[] WarmPinsel = PinselReihe(Warm);
    static readonly Pen[] EisGlitzer = StiftReihe(Eis);
    static readonly Pen[] WarmGlitzer = StiftReihe(Warm);
    static readonly Pen[] Schweif = SchweifStifte();

    readonly SternschnuppenTakt takt = new();
    double staerke = 0.6, tempo = 0.6, zeit;
    bool an = true, laeuft;
    TimeSpan letzte, letztesBild;
    Window fenster;

    public Sternenhimmel()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        Loaded += (_, _) => { Verbinden(); Pruefen(); };
        Unloaded += (_, _) => { Trennen(); Stoppen(); };
        IsVisibleChanged += (_, _) => Pruefen();
        SystemParameters.StaticPropertyChanged += Systemwert;
    }

    static Stern[] Erzeuge()
    {
        var r = new Random(11);
        var liste = new Stern[MaxSterne];
        for (int i = 0; i < liste.Length; i++)
        {
            bool hell = i % 9 == 0;
            liste[i] = new Stern(
                r.NextDouble(), r.NextDouble(),
                hell ? 1.7 + r.NextDouble() * 0.6 : 0.8 + r.NextDouble() * 0.8,
                hell ? 0.9 : 0.35 + r.NextDouble() * 0.4,
                5 + r.NextDouble() * 9,                       // 5 bis 14 Sekunden pro Funkeln
                r.NextDouble() * Math.Tau,
                i % 6 == 0,
                hell);
        }
        return liste;
    }

    static Brush[] PinselReihe(Color c)
    {
        var reihe = new Brush[Stufen];
        for (int i = 0; i < Stufen; i++)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * (i + 1) / Stufen), c.R, c.G, c.B));
            b.Freeze();
            reihe[i] = b;
        }
        return reihe;
    }

    static Pen[] StiftReihe(Color c)
    {
        var reihe = new Pen[Stufen];
        for (int i = 0; i < Stufen; i++)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * (i + 1) / Stufen), c.R, c.G, c.B));
            b.Freeze();
            var p = new Pen(b, 0.8);
            p.Freeze();
            reihe[i] = p;
        }
        return reihe;
    }

    static Pen[] SchweifStifte()
    {
        var reihe = new Pen[SchweifTeile];
        for (int i = 0; i < SchweifTeile; i++)
        {
            double t = (double)i / SchweifTeile;                 // 0 = Kopf, 1 = Ende des Schweifs
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Pow(1 - t, 1.6)), Eis.R, Eis.G, Eis.B));
            b.Freeze();
            var p = new Pen(b, 1.9 - 1.2 * t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            reihe[i] = p;
        }
        return reihe;
    }

    static bool AnimationErlaubt => SystemParameters.ClientAreaAnimation;

    void Systemwert(object s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Dispatcher.BeginInvoke(Pruefen);
    }

    void Verbinden()
    {
        Trennen();
        fenster = Window.GetWindow(this);
        if (fenster == null) return;
        fenster.StateChanged += FensterGeaendert;
        fenster.Activated += FensterGeaendert;
        fenster.Deactivated += FensterGeaendert;
    }

    void Trennen()
    {
        if (fenster == null) return;
        fenster.StateChanged -= FensterGeaendert;
        fenster.Activated -= FensterGeaendert;
        fenster.Deactivated -= FensterGeaendert;
        fenster = null;
    }

    void FensterGeaendert(object s, EventArgs e) => Pruefen();

    public void Einstellen(bool sichtbar, double helligkeit, double geschwindigkeit)
    {
        an = sichtbar;
        staerke = Math.Clamp(helligkeit, 0, 1);
        tempo = Math.Clamp(geschwindigkeit, 0.2, 2);
        Visibility = an ? Visibility.Visible : Visibility.Collapsed;
        Pruefen();
        InvalidateVisual();
    }

    /// <summary>Läuft nur, wenn alles passt; sonst steht der Himmel still (und bleibt als ruhiges Bild stehen).</summary>
    void Pruefen()
    {
        bool soll = an && IsVisible && AnimationErlaubt && fenster is { IsActive: true, WindowState: not WindowState.Minimized };
        if (soll) Starten(); else Stoppen();
    }

    void Starten()
    {
        if (laeuft) return;
        laeuft = true; letzte = TimeSpan.Zero; letztesBild = TimeSpan.Zero;
        CompositionTarget.Rendering += Bild;
    }

    void Stoppen()
    {
        if (!laeuft) return;
        laeuft = false;
        CompositionTarget.Rendering -= Bild;
    }

    void Bild(object sender, EventArgs e)
    {
        var jetzt = ((RenderingEventArgs)e).RenderingTime;
        if (letzte != TimeSpan.Zero)
            zeit += Math.Min(0.1, (jetzt - letzte).TotalSeconds) * tempo;
        letzte = jetzt;
        // Höchstens 30 Bilder pro Sekunde.
        if (letztesBild != TimeSpan.Zero && (jetzt - letztesBild).TotalSeconds < BildAbstand) return;
        letztesBild = jetzt;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!an) return;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Je größer das Fenster, desto mehr Sterne – aber nie mehr als MaxSterne.
        int anzahl = (int)Math.Clamp(w * h / 11000, 50, MaxSterne);
        double zeitpunkt = laeuft ? zeit : 0;
        for (int i = 0; i < anzahl; i++)
        {
            var s = Sterne[i];
            double f = laeuft ? Sternenmathe.Funkeln(zeitpunkt, s.Phase, s.Periode) : 0.55;
            double alpha = Math.Clamp(s.Helligkeit * (0.12 + 0.88 * f) * (0.45 + 0.55 * staerke), 0, 1);
            int stufe = Math.Clamp((int)(alpha * Stufen), 0, Stufen - 1);
            var mitte = new Point(s.X * w, s.Y * h);
            dc.DrawEllipse((s.Warm ? WarmPinsel : EisPinsel)[stufe], null, mitte, s.Radius, s.Radius);
            if (s.Glitzer && f > 0.8)
            {
                double l = 3 + 4 * (f - 0.8) / 0.2;
                var stift = (s.Warm ? WarmGlitzer : EisGlitzer)[Math.Clamp(stufe - 4, 0, Stufen - 1)];
                dc.DrawLine(stift, new Point(mitte.X - l, mitte.Y), new Point(mitte.X + l, mitte.Y));
                dc.DrawLine(stift, new Point(mitte.X, mitte.Y - l), new Point(mitte.X, mitte.Y + l));
            }
        }

        if (!laeuft) return;
        if (takt.Aktuell(zeitpunkt) is { } sch)
        {
            double sicht = Sternenmathe.SchnuppenSicht(sch.Fortschritt) * (0.3 + 0.7 * staerke) * 0.85;
            double richtung = sch.NachRechts ? 1 : -1;
            double weg = w * 0.22 * (1 - Math.Pow(1 - sch.Fortschritt, 2));      // bremst sanft ab
            var kopf = new Point(sch.StartX * w + richtung * weg, sch.StartY * h + weg * 0.42);
            var rueck = new Vector(-richtung, -0.42);
            rueck.Normalize();
            dc.PushOpacity(sicht);
            double laenge = 120;
            for (int i = 0; i < SchweifTeile; i++)
            {
                var von = kopf + rueck * (laenge * i / SchweifTeile);
                var bis = kopf + rueck * (laenge * (i + 1) / SchweifTeile);
                dc.DrawLine(Schweif[i], von, bis);
            }
            dc.DrawEllipse(EisPinsel[Stufen - 1], null, kopf, 1.6, 1.6);
            dc.Pop();
        }
    }
}
