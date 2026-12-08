using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LinuxLab;

/// <summary>
/// Hintergrund von LinuxLab: EIN großer, eigener geometrischer Pinguin (Origami-Konturen, kein offizieller Tux).
/// Er erscheint und verblasst an seinem Platz und wippt leicht – er wandert nie nach unten.
/// Steht still, wenn er ausgeschaltet, das Fenster minimiert ist oder Windows Animationen abschaltet.
/// </summary>
public sealed class PinguinHintergrund : Grid
{
    const string Koerper = "M120 6 L156 34 L172 92 L190 176 L182 252 L150 292 L90 292 L58 252 L50 176 L68 92 L84 34 Z";
    const string Bauch = "M120 112 L150 142 L160 212 L150 262 L132 280 L108 280 L90 262 L80 212 L90 142 Z";
    const string Kopf = "M120 6 L156 34 L162 64 L120 82 L78 64 L84 34 Z";
    const string Gesicht = "M120 20 L142 38 L146 60 L120 72 L94 60 L98 38 Z";
    const string FlL = "M66 98 L50 176 L34 236 L56 226 L74 160 Z";
    const string FlR = "M174 98 L190 176 L206 236 L184 226 L166 160 Z";
    const string Schnabel = "M120 50 L134 64 L120 82 L106 64 Z";
    const string FussL = "M96 290 L62 306 L60 316 L112 316 L110 292 Z";
    const string FussR = "M144 290 L178 306 L180 316 L128 316 L130 292 Z";

    readonly Viewbox figur;
    readonly RotateTransform wippen = new();
    readonly Ellipse schein;
    readonly Canvas staub = new();
    double staerke = 0.6, tempo = 0.6, zeit;
    bool an = true, laeuft;
    TimeSpan letzte;

    public PinguinHintergrund()
    {
        ClipToBounds = true;
        schein = new Ellipse
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Fill = new RadialGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x30, 0xF2, 0x8C, 0x28), 0),
                new GradientStop(Color.FromArgb(0x10, 0xF2, 0x8C, 0x28), 0.45),
                new GradientStop(Color.FromArgb(0x00, 0xF2, 0x8C, 0x28), 1),
            }),
        };
        Children.Add(schein);
        Children.Add(staub);

        var c = new Canvas { Width = 240, Height = 322 };
        var akz = Color.FromRgb(0xF2, 0x8C, 0x28);
        var eis = Color.FromRgb(0xCF, 0xE6, 0xF2);
        void Linie(string d, Color farbe, double deckkraft, double dicke = 2.4)
        {
            var b = new SolidColorBrush(farbe) { Opacity = deckkraft }; b.Freeze();
            c.Children.Add(new Path { Data = Geometry.Parse(d), Stroke = b, StrokeThickness = dicke, StrokeLineJoin = PenLineJoin.Miter });
        }
        Linie(Koerper, akz, 1);
        Linie(Bauch, eis, 0.75);
        Linie(Kopf, akz, 0.55);
        Linie(Gesicht, eis, 0.6);
        Linie(FlL, akz, 1); Linie(FlR, akz, 1);
        Linie(FussL, akz, 1); Linie(FussR, akz, 1);
        foreach (var d in new[] { "M120 82 L84 34 M120 82 L156 34", "M68 92 L172 92", "M58 252 L182 252", "M90 142 L78 150 M150 142 L162 150" })
            Linie(d, akz, 0.30, 1.2);
        var schnabel = new SolidColorBrush(akz) { Opacity = 0.9 }; schnabel.Freeze();
        c.Children.Add(new Path { Data = Geometry.Parse(Schnabel), Fill = schnabel });
        var auge = new SolidColorBrush(eis); auge.Freeze();
        var a1 = new Rectangle { Width = 7, Height = 9, Fill = auge }; Canvas.SetLeft(a1, 104); Canvas.SetTop(a1, 44);
        var a2 = new Rectangle { Width = 7, Height = 9, Fill = auge }; Canvas.SetLeft(a2, 129); Canvas.SetTop(a2, 44);
        c.Children.Add(a1); c.Children.Add(a2);

        figur = new Viewbox
        {
            Child = c, Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            RenderTransformOrigin = new Point(0.5, 1.0), RenderTransform = wippen,
        };
        Children.Add(figur);

        SizeChanged += (_, _) => Anordnen();
        Loaded += (_, _) => { Anordnen(); Starten(); };
        Unloaded += (_, _) => Stoppen();
        IsVisibleChanged += (_, _) => { if (IsVisible) Starten(); else Stoppen(); };
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Starten(); };
        Aktualisieren();
    }

    /// <summary>Position: groß, mittig im Inhaltsbereich (rechts von Navigation und Lernpfad).</summary>
    void Anordnen()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double hoehe = h * 0.82, breite = hoehe * 240 / 322;
        double mitteX = w * 0.62, mitteY = h * 0.52;
        figur.Width = breite; figur.Height = hoehe;
        figur.Margin = new Thickness(mitteX - breite / 2, mitteY - hoehe / 2, 0, 0);
        schein.Width = breite * 2.2; schein.Height = hoehe * 1.3;
        schein.Margin = new Thickness((mitteX - w / 2) * 2, (mitteY - h / 2) * 2, 0, 0);

        staub.Children.Clear();
        var r = new Random(7);
        for (int i = 0; i < 46; i++)
        {
            var p = new Rectangle { Width = 2, Height = 2, Fill = i % 3 == 0 ? Ui.Farbe("#55CFE6F2") : Ui.Farbe("#44F28C28") };
            Canvas.SetLeft(p, r.NextDouble() * w); Canvas.SetTop(p, r.NextDouble() * h);
            staub.Children.Add(p);
        }
    }

    public void Einstellen(bool sichtbar, double helligkeit, double geschwindigkeit)
    {
        an = sichtbar; staerke = Math.Clamp(helligkeit, 0, 1); tempo = Math.Clamp(geschwindigkeit, 0.2, 2);
        Visibility = an ? Visibility.Visible : Visibility.Hidden;
        Aktualisieren();
        if (an) Starten(); else Stoppen();
    }

    static bool AnimationErlaubt => SystemParameters.ClientAreaAnimation;

    void Starten()
    {
        if (laeuft || !an || !IsVisible || !AnimationErlaubt) { Aktualisieren(); return; }
        laeuft = true; letzte = TimeSpan.Zero;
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
        {
            var w = Window.GetWindow(this);
            if (w?.WindowState == WindowState.Minimized) { letzte = jetzt; return; }
            zeit += Math.Min(0.1, (jetzt - letzte).TotalSeconds) * tempo;
        }
        letzte = jetzt;
        Aktualisieren();
    }

    /// <summary>Erscheinen/Verblassen (Deckkraft) und leichtes Wippen (Drehung um die Füße). Keine Verschiebung.</summary>
    void Aktualisieren()
    {
        double atmen = 0.5 + 0.5 * Math.Sin(zeit * 0.55);
        figur.Opacity = staerke * (0.35 + 0.5 * atmen);
        schein.Opacity = staerke * (0.6 + 0.4 * atmen);
        staub.Opacity = staerke * 0.8;
        wippen.Angle = laeuft ? 1.6 * Math.Sin(zeit * 0.9) : 0;
    }
}
