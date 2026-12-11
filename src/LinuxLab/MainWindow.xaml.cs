using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LinuxLab.Engine;
using LinuxLab.Engine.Kurs;
using LinuxLab.Engine.Simulation;

namespace LinuxLab;

public partial class MainWindow : Window
{
    readonly Kursinhalt kurs;
    readonly Fortschritt fortschritt;
    readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    HashSet<string> bekannteErfolge;
    string seite = "lernpfad";
    bool hintergrundSync;
    /// <summary>Bildschirmfoto-Modus: Beispielfortschritt nur im Speicher, nichts wird gespeichert.</summary>
    internal static bool NurAnzeige;

    public MainWindow()
    {
        InitializeComponent();
        // In niedrigen Fenstern bleibt das Menü sichtbar: die Hintergrund-Regler gibt es dann nur unter „Design“.
        Wurzel.SizeChanged += (_, _) => HintergrundKarte.Visibility = Wurzel.ActualHeight < 820 ? Visibility.Collapsed : Visibility.Visible;
        DialogService.Host = Wurzel;
        SimulationsFehler.Melden = (ex, befehl) => Fortschritt.Protokoll(ex, "Simulation: " + befehl);
        kurs = KursLader.Laden();
        fortschritt = Fortschritt.Laden();
        Fortschritt.Speicherfehler += ex => Dispatcher.BeginInvoke(() =>
            _ = DialogService.ShowAsync("Speichern fehlgeschlagen", "Dein Lernstand konnte nicht gespeichert werden:\n" + ex.Message, DialogKind.Warnung));
        bekannteErfolge = Erfolge.Erreicht(fortschritt, kurs);
        Farbdesign.Anwenden(fortschritt.Design);
        toastTimer.Tick += (_, _) => ToastAusblenden();

        hintergrundSync = true;
        NavHintergrundAn.IsChecked = fortschritt.Hintergrund;
        NavHintergrundRegler.Value = fortschritt.HintergrundStufe;
        NavHintergrundTempo.Value = fortschritt.HintergrundTempo;
        hintergrundSync = false;
        HintergrundAnwenden();

        lektionIndex = Lernlogik.Weitermachen(kurs, fortschritt.GeloesteAufgaben, fortschritt.AllesFreigeschaltet);
        var letzte = kurs.Lektionen.FindIndex(l => l.Id == fortschritt.LetzteLektion);
        if (letzte >= 0 && Lernlogik.IstFreigeschaltet(kurs, letzte, fortschritt.GeloesteAufgaben, fortschritt.AllesFreigeschaltet)) lektionIndex = letzte;

        LernpfadAufbauen();
        FortschrittAnzeigen();
        foreach (var r in NavListe.Children.OfType<NavReiter>())
            if (r.ToolTip == null) r.ToolTip = r.Content;
        GriffeErzeugen();
        NavKompaktAnwenden(false);
        ZeigeSeite("lernpfad");
        PreviewKeyDown += Fenster_Taste;
        Loaded += async (_, _) =>
        {
            DunklerTitel();

            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "--bildschirmfotos");
            if (i >= 0 && i + 1 < args.Length) { await Selbsttest.Ausfuehren(this, args[i + 1]); return; }
            if (!string.IsNullOrEmpty(Fortschritt.StartHinweis))
                await DialogService.ShowAsync("Lernstand", Fortschritt.StartHinweis, DialogKind.Info);
            UpdateBeimStartEinrichten();
        };
        Closing += (_, _) => Speichern();
    }


    // ===================================================== Fenster

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    void DunklerTitel()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int an = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref an, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref an, sizeof(int));
        }
        catch { }
    }

    internal Kursinhalt Kurs => kurs;
    internal Fortschritt Lernstand => fortschritt;

    internal void Speichern()
    {
        if (!NurAnzeige) fortschritt.Speichern();
    }

    void Fenster_Taste(object sender, KeyEventArgs e)
    {
        if (DialogService.IstOffen) return;
        if (e.Key == Key.F1) { e.Handled = true; NavBegriffe.IsChecked = true; }
    }

    // ===================================================== Navigation

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        string ziel = sender switch
        {
            _ when sender == NavLernpfad => "lernpfad",
            _ when sender == NavUebungen => "uebungen",
            _ when sender == NavFreieAufgaben => "frei",
            _ when sender == NavTerminal => "terminal",
            _ when sender == NavNotizen => "notizen",
            _ when sender == NavProjekte => "projekte",
            _ when sender == NavEinstellungen => "einstellungen",
            _ when sender == NavLinux => "linux",
            _ when sender == NavBegriffe => "begriffe",
            _ when sender == NavFortschritt => "fortschritt",
            _ when sender == NavErfolge => "erfolge",
            _ when sender == NavDesign => "design",
            _ => "lernpfad",
        };
        ElternMarkieren(sender as NavReiter);
        ZeigeSeite(ziel);
    }

    /// <summary>Ein zweiter Klick auf den aktiven Reiter führt zurück zum Lernpfad.</summary>
    void Nav_Geschlossen(object sender, EventArgs e)
    {
        if (sender == NavLernpfad) { NavLernpfad.IsChecked = true; return; }
        NavLernpfad.IsChecked = true;
    }

    internal void NavSetzen(string ziel)
    {
        var reiter = ziel switch
        {
            "uebungen" => NavUebungen, "frei" => NavFreieAufgaben, "terminal" => NavTerminal, "notizen" => NavNotizen,
            "projekte" => NavProjekte, "einstellungen" => NavEinstellungen, "linux" => NavLinux, "begriffe" => NavBegriffe,
            "fortschritt" => NavFortschritt, "erfolge" => NavErfolge, "design" => NavDesign, _ => NavLernpfad,
        };
        if (reiter.IsChecked == true) ZeigeSeite(ziel); else reiter.IsChecked = true;
    }

    internal void ZeigeSeite(string ziel)
    {
        if (seite == "notizen" && ziel != "notizen") NotizEntwurfAbschliessen();
        seite = ziel;
        bool mitLernpfad = ziel is "lernpfad" or "uebungen";
        InhaltSpalte.Visibility = mitLernpfad ? Visibility.Visible : Visibility.Collapsed;
        SeitenSpalte.Visibility = mitLernpfad ? Visibility.Collapsed : Visibility.Visible;
        LernpfadAnwenden(mitLernpfad);
        if (ziel == "lernpfad") { InhaltHost.Content = LernpfadUebersicht(); return; }
        if (ziel == "uebungen") { LektionZeigen(lektionIndex, lektionReiter == "theorie" && !fortschritt.GeleseneLektionen.Contains(kurs.Lektionen[lektionIndex].Id) ? "theorie" : "uebung"); return; }
        BaueSeite(ziel);
    }

    // ===================================================== Lernpfad (Spalte 2)

    void LernpfadAufbauen()
    {
        LernpfadListe.Children.Clear();
        var geloest = fortschritt.GeloesteAufgaben;
        int fertig = Lernlogik.AbgeschlosseneLektionen(kurs, geloest);
        LernpfadUntertitel.Text = $"{fertig} von {kurs.Lektionen.Count} Lektionen abgeschlossen";
        foreach (var stufe in kurs.Stufen)
        {
            var ls = kurs.Lektionen.Where(l => l.Stufe == stufe.Nr).ToList();
            int stufeFertig = ls.Count(l => Lernlogik.IstAbgeschlossen(l, geloest));
            var kopf = new DockPanel { Margin = new Thickness(6, 10, 6, 4) };
            var zahl = Ui.Text($"{stufeFertig}/{ls.Count}", 10.5, stufeFertig == ls.Count ? "Gruen" : "TextGedimmt");
            DockPanel.SetDock(zahl, Dock.Right);
            kopf.Children.Add(zahl);
            kopf.Children.Add(Ui.Text($"⌄  Stufe {stufe.Nr}: {stufe.Titel}", 11.5, "TextHell", FontWeights.SemiBold));
            LernpfadListe.Children.Add(kopf);
            foreach (var l in ls)
            {
                int idx = kurs.Lektionen.IndexOf(l);
                bool frei = Lernlogik.IstFreigeschaltet(kurs, idx, geloest, fortschritt.AllesFreigeschaltet);
                bool ab = Lernlogik.IstAbgeschlossen(l, geloest);
                bool aktuell = idx == lektionIndex;
                int n = Lernlogik.Geloest(l, geloest);
                var zeile = new DockPanel();
                var status = new TextBlock
                {
                    Width = 18, FontSize = ab ? 12 : 11, VerticalAlignment = VerticalAlignment.Center,
                    Text = ab ? "✓" : aktuell && frei ? "\uE768" : frei ? "•" : "\uE72E",
                    FontFamily = ab || (frei && !aktuell) ? Ui.UiSchrift : Ui.Icons,
                    Foreground = Ui.B(ab ? "Gruen" : aktuell ? "Akzent" : frei ? "TextMittel" : "TextGedimmt"),
                };
                DockPanel.SetDock(status, Dock.Left);
                zeile.Children.Add(status);
                var zaehler = Ui.Text(frei ? $"{n}/{l.Uebungen.Count}" : "", 10.5, ab ? "Gruen" : n > 0 ? "Akzent" : "TextGedimmt");
                zaehler.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(zaehler, Dock.Right);
                zeile.Children.Add(zaehler);
                var titel = new TextBlock
                {
                    Text = $"{l.Nr}. {l.Titel}", FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
                    Foreground = Ui.B(aktuell ? "TextHell" : frei ? "TextMittel" : "TextGedimmt"), FontWeight = aktuell ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
                };
                zeile.Children.Add(titel);
                var knopf = new Border
                {
                    Child = zeile, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 1, 0, 1),
                    Background = aktuell ? Ui.B("AkzentHintergrund") : Brushes.Transparent,
                    BorderBrush = aktuell ? Ui.B("AkzentDunkel") : Brushes.Transparent, BorderThickness = new Thickness(1),
                    Cursor = frei ? Cursors.Hand : Cursors.Arrow,
                };
                if (frei) knopf.MouseLeftButtonUp += (_, _) => LektionOeffnen(idx);
                else knopf.ToolTip = $"Gesperrt – löse zuerst {Lernlogik.FreigabeAb} Übungen in Lektion {l.Nr - 1}.";
                LernpfadListe.Children.Add(knopf);
            }
        }
    }

    internal void LektionOeffnen(int idx, string reiter = null)
    {
        lektionIndex = idx;
        fortschritt.LetzteLektion = kurs.Lektionen[idx].Id;
        Speichern();
        var l = kurs.Lektionen[idx];
        reiter ??= fortschritt.GeleseneLektionen.Contains(l.Id) ? "uebung" : "theorie";
        lektionReiter = reiter;
        uebungIndex = Math.Max(0, l.Uebungen.FindIndex(u => !fortschritt.GeloesteAufgaben.Contains(u.Id)));
        if (seite != "uebungen") { seite = "uebungen"; NavSetzenOhneAufbau(NavUebungen); }
        lernpfadOffen = false;
        InhaltSpalte.Visibility = Visibility.Visible;
        SeitenSpalte.Visibility = Visibility.Collapsed;
        LernpfadAnwenden(true);
        LektionZeigen(idx, reiter);
    }

    bool lernpfadOffen;

    /// <summary>Die Lektionsliste ist standardmäßig zu und öffnet nur auf Wunsch; der Inhalt nimmt dann den Platz ein.</summary>
    void LernpfadAnwenden(bool seiteMitLernpfad)
    {
        bool offen = seiteMitLernpfad && lernpfadOffen;
        LernpfadSpalte.Visibility = offen ? Visibility.Visible : Visibility.Collapsed;
        LernpfadSpalteBreite.Width = new GridLength(offen ? 300 : 0);
        Grid.SetColumn(InhaltSpalte, offen ? 2 : 1);
        Grid.SetColumnSpan(InhaltSpalte, offen ? 1 : 2);
        InhaltSpalte.Margin = new Thickness(0);
        GriffeAnwenden(seiteMitLernpfad);
    }

    // ===================================================== Menü einklappen und Dreiecke

    bool navKompakt;
    Button navGriff, lernpfadGriff;

    void NavKompaktAnwenden(bool kompakt)
    {
        navKompakt = kompakt;
        NavSpalteBreite.Width = new GridLength(kompakt ? 76 : 210);
        NavInnen.Margin = kompakt ? new Thickness(6, 16, 6, 10) : new Thickness(14, 16, 14, 10);
        NavKopf.HorizontalAlignment = kompakt ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        NavKopf.Margin = kompakt ? new Thickness(0, 0, 0, 18) : new Thickness(2, 0, 0, 18);
        var sicht = kompakt ? Visibility.Collapsed : Visibility.Visible;
        NavLogoText.Visibility = sicht;
        NavFortschrittTitel.Visibility = sicht;
        FortschrittText.Visibility = sicht;
        FortschrittBalken.Visibility = sicht;
        NavCopyright.Visibility = sicht;
        FortschrittRingRaster.HorizontalAlignment = kompakt ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Grid.SetColumnSpan(FortschrittRingRaster, kompakt ? 2 : 1);
        NavFortschrittKarte.Padding = kompakt ? new Thickness(2, 8, 2, 8) : new Thickness(12, 10, 12, 10);
        NavKompakt.SetAktiv(NavListe, kompakt);
        NavKompakt.SetAktiv(NavFuss, kompakt);
        NavLektionen.Content = "Lektionen";
        GriffeAnwenden(seite is "lernpfad" or "uebungen");
    }

    static Brush Pinsel(string schluessel, Brush ersatz) => Application.Current.TryFindResource(schluessel) as Brush ?? ersatz;

    Button NeuerGriff(double breite, double hoehe, Action klick)
    {
        var vorlage = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='R' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3' Opacity='0.9'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='R' Property='Opacity' Value='1'/><Setter TargetName='R' Property='BorderThickness' Value='2'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        var b = new Button
        {
            Width = breite, Height = hoehe, Padding = new Thickness(0), Cursor = Cursors.Hand, Focusable = false,
            FontSize = 11, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(1), Template = vorlage,
            Background = Pinsel("Panel", Brushes.Black), Foreground = Pinsel("Akzent", Brushes.Orange), BorderBrush = Pinsel("Akzent", Brushes.Orange),
            Visibility = Visibility.Collapsed,
        };
        Panel.SetZIndex(b, 40);
        b.Click += (_, _) => klick();
        HauptRaster.Children.Add(b);
        return b;
    }

    void GriffeErzeugen()
    {
        navGriff = NeuerGriff(18, 48, () => NavKompaktAnwenden(!navKompakt));
        lernpfadGriff = NeuerGriff(18, 48, () => Lektionen_Click(null, null));
    }

    void GriffeAnwenden(bool seiteMitLernpfad)
    {
        if (navGriff == null) return;
        navGriff.Content = navKompakt ? "▶" : "◀";
        navGriff.ToolTip = navKompakt ? "Menü ausklappen (Beschriftungen anzeigen)" : "Menü einklappen (nur Symbole)";
        Grid.SetColumn(navGriff, 0);
        navGriff.HorizontalAlignment = HorizontalAlignment.Right; navGriff.VerticalAlignment = VerticalAlignment.Center;
        navGriff.Margin = new Thickness(0, 0, -9, 0);
        navGriff.Visibility = Visibility.Visible;

        lernpfadGriff.Visibility = seiteMitLernpfad ? Visibility.Visible : Visibility.Collapsed;
        if (!seiteMitLernpfad) return;
        Grid.SetColumn(lernpfadGriff, 1);
        lernpfadGriff.VerticalAlignment = VerticalAlignment.Center;
        if (lernpfadOffen)
        {
            lernpfadGriff.Content = "◀"; lernpfadGriff.ToolTip = "Lektionsliste einklappen";
            lernpfadGriff.HorizontalAlignment = HorizontalAlignment.Right; lernpfadGriff.Margin = new Thickness(0, 0, -9, 0);
        }
        else
        {
            lernpfadGriff.Content = "▶"; lernpfadGriff.ToolTip = "Lektionsliste öffnen";
            lernpfadGriff.HorizontalAlignment = HorizontalAlignment.Left; lernpfadGriff.Margin = new Thickness(0, 64, 0, 0);
        }
    }

    void Lektionen_Click(object sender, RoutedEventArgs e)
    {
        lernpfadOffen = !lernpfadOffen;
        if (seite is "lernpfad" or "uebungen") LernpfadAnwenden(true);
        else { NavSetzen("uebungen"); LernpfadAnwenden(true); }
    }

    void NavHintergrundKnopf_Click(object sender, RoutedEventArgs e) => HintergrundPopup.IsOpen = !HintergrundPopup.IsOpen;

    /// <summary>Ausgeblendete Unterseiten markieren ihren sichtbaren Menüpunkt (Übungen→Lernpfad, Notizen→Terminal, Begriffe→Linux, Erfolge→Fortschritt, Design→Einstellungen).</summary>
    NavReiter Eltern(NavReiter r) => r == NavUebungen ? NavLernpfad : r == NavNotizen ? NavTerminal : r == NavBegriffe ? NavLinux
        : r == NavErfolge ? NavFortschritt : r == NavDesign ? NavEinstellungen : null;

    void ElternMarkieren(NavReiter r)
    {
        var eltern = Eltern(r);
        if (eltern != null) NavSetzenOhneAufbau(eltern);
    }

    void NavSetzenOhneAufbau(NavReiter r)
    {
        r = Eltern(r) ?? r;
        r.Checked -= Nav_Checked;
        r.IsChecked = true;
        r.Checked += Nav_Checked;
    }

    // ===================================================== Lernpfad-Übersicht (Inhalt)

    UIElement LernpfadUebersicht()
    {
        var geloest = fortschritt.GeloesteAufgaben;
        var sp = new StackPanel { Margin = new Thickness(26, 20, 26, 20) };
        // Text oben, Kennzahlen darunter: so bleibt der Text auch im kleinen Fenster lesbar.
        var kopf = new StackPanel();
        var links = new StackPanel { Margin = new Thickness(0, 0, 0, 12), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        links.Children.Add(Ui.Text("Lernpfad", 11, "TextGedimmt"));
        links.Children.Add(Ui.Text("Dein Weg durch Linux", 23.5, "TextHell", FontWeights.Bold, new Thickness(0, 2, 0, 8)));
        links.Children.Add(Ui.Text("In sechs Stufen lernst du Linux im Terminal: von den ersten Befehlen über Dateien, Textsuche und Rechte bis zu System, Netzwerk und eigenen Bash-Skripten. Jede Lektion hat acht Übungen. Ab fünf gelösten Übungen kannst du zur nächsten Lektion weitergehen, bei acht von acht wird der Weg grün.", 12.5, "TextMittel"));
        kopf.Children.Add(links);
        var zahlen = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        int lf = Lernlogik.AbgeschlosseneLektionen(kurs, geloest), ug = Lernlogik.GeloesteUebungen(kurs, geloest), ua = Lernlogik.AlleUebungen(kurs);
        zahlen.Children.Add(Kennzahl($"{lf}/{kurs.Lektionen.Count}", "Lektionen fertig"));
        zahlen.Children.Add(Kennzahl($"{ug}/{ua}", "Übungen gelöst"));
        zahlen.Children.Add(Kennzahl($"{(ua == 0 ? 0 : ug * 100 / ua)} %", "Gesamtfortschritt"));
        kopf.Children.Add(zahlen);
        sp.Children.Add(kopf);

        var weiter = Ui.Knopf("Weitermachen: Lektion " + kurs.Lektionen[lektionIndex].Nr, (_, _) => LektionOeffnen(lektionIndex), akzent: true, icon: "\uE768");
        weiter.HorizontalAlignment = HorizontalAlignment.Left;
        weiter.Margin = new Thickness(0, 14, 0, 14);
        sp.Children.Add(weiter);

        foreach (var stufe in kurs.Stufen)
        {
            var ls = kurs.Lektionen.Where(l => l.Stufe == stufe.Nr).ToList();
            int fertig = ls.Count(l => Lernlogik.IstAbgeschlossen(l, geloest));
            int sg = ls.Sum(l => Lernlogik.Geloest(l, geloest)), sa = ls.Sum(l => l.Uebungen.Count);
            bool aktiv = ls.Any(l => kurs.Lektionen.IndexOf(l) == lektionIndex);
            bool irgendwasFrei = ls.Any(l => Lernlogik.IstFreigeschaltet(kurs, kurs.Lektionen.IndexOf(l), geloest, fortschritt.AllesFreigeschaltet));
            var karte = new StackPanel();
            var zeile = new DockPanel();
            var nr = new Border
            {
                Width = 24, Height = 24, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 10, 0),
                BorderBrush = Ui.B(irgendwasFrei ? "Akzent" : "Rand"),
                Child = new TextBlock { Text = stufe.Nr.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.B(irgendwasFrei ? "Akzent" : "TextGedimmt"), FontWeight = FontWeights.Bold },
            };
            DockPanel.SetDock(nr, Dock.Left);
            zeile.Children.Add(nr);
            var info = Ui.Text($"{fertig}/{ls.Count} Lektionen · {sg}/{sa} Übungen", 11, "TextMittel");
            info.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(info, Dock.Right);
            zeile.Children.Add(info);
            var st = Ui.Text(stufe.Titel, 14, irgendwasFrei ? "TextHell" : "TextGedimmt", FontWeights.Bold);
            st.VerticalAlignment = VerticalAlignment.Center;
            zeile.Children.Add(st);
            karte.Children.Add(zeile);
            karte.Children.Add(new ProgressBar { Minimum = 0, Maximum = Math.Max(1, sa), Value = sg, Height = 3, Margin = new Thickness(0, 8, 0, 8) });
            var chips = new WrapPanel();
            foreach (var l in ls)
            {
                int idx = kurs.Lektionen.IndexOf(l);
                bool frei = Lernlogik.IstFreigeschaltet(kurs, idx, geloest, fortschritt.AllesFreigeschaltet);
                bool ab = Lernlogik.IstAbgeschlossen(l, geloest);
                bool akt = idx == lektionIndex;
                var t = new TextBlock { FontSize = 11, Foreground = Ui.B(akt ? "AkzentText" : ab ? "Gruen" : frei ? "TextMittel" : "TextGedimmt") };
                if (!frei) t.Inlines.Add(new System.Windows.Documents.Run("\uE72E  ") { FontFamily = Ui.Icons, FontSize = 9.5 });
                else if (ab || akt) t.Inlines.Add(new System.Windows.Documents.Run(ab ? "✓  " : "▶  "));
                t.Inlines.Add(new System.Windows.Documents.Run(l.Titel));
                var chip = new Border
                {
                    Child = t, Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(1),
                    BorderBrush = Ui.B(akt ? "Akzent" : ab ? "Gruen" : "Rand"), Background = akt ? Ui.B("Akzent") : ab ? Ui.Farbe("#144CC27A") : Brushes.Transparent,
                    Cursor = frei ? Cursors.Hand : Cursors.Arrow, ToolTip = $"Lektion {l.Nr}: {l.Kurz}",
                };
                if (frei) chip.MouseLeftButtonUp += (_, _) => LektionOeffnen(idx);
                chips.Children.Add(chip);
            }
            karte.Children.Add(chips);
            var rahmen = new Border
            {
                Child = karte, Padding = new Thickness(12, 10, 12, 6), Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1),
                BorderBrush = Ui.B(aktiv ? "Akzent" : "Rand"), Background = Ui.B(aktiv ? "AkzentHintergrund" : "KarteHell"),
                Opacity = irgendwasFrei ? 1 : 0.7,
            };
            sp.Children.Add(rahmen);
        }
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    static Border Kennzahl(string wert, string text) => new()
    {
        BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1), Background = Ui.B("KarteHell"), Padding = new Thickness(12, 8, 14, 8), Margin = new Thickness(10, 0, 0, 8), MinWidth = 120,
        Child = new StackPanel { Children = { Ui.Text(wert, 17, "Akzent", FontWeights.Bold), Ui.Text(text, 10.5, "TextGedimmt") } },
    };

    // ===================================================== Fortschritt (Karte links)

    internal void FortschrittAnzeigen()
    {
        var g = fortschritt.GeloesteAufgaben;
        int ug = Lernlogik.GeloesteUebungen(kurs, g), ua = Math.Max(1, Lernlogik.AlleUebungen(kurs));
        int lf = Lernlogik.AbgeschlosseneLektionen(kurs, g);
        double anteil = (double)ug / ua;
        FortschrittProzent.Text = $"{Math.Round(anteil * 100)}%";
        FortschrittText.Text = $"{lf} von {kurs.Lektionen.Count} Lektionen";
        FortschrittBalken.Value = anteil * 100;
        FortschrittsRing.Data = Ring(anteil, 24);
    }

    static Geometry Ring(double anteil, double r)
    {
        if (anteil <= 0) return Geometry.Empty;
        if (anteil >= 0.999) return new EllipseGeometry(new Point(27, 27), r, r);
        double w = anteil * 2 * Math.PI;
        var start = new Point(27, 27 - r);
        var ende = new Point(27 + r * Math.Sin(w), 27 - r * Math.Cos(w));
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment(ende, new Size(r, r), 0, anteil > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry(new[] { fig });
    }

    internal void UebungGeloest(Uebung u)
    {
        bool neu = fortschritt.GeloesteAufgaben.Add(u.Id);
        Speichern();
        if (neu)
        {
            LernpfadAufbauen();
            FortschrittAnzeigen();
            PruefeErfolge();
        }
    }

    // ===================================================== Hintergrund

    void HintergrundAnwenden()
    {
        Pinguin.Einstellen(fortschritt.Hintergrund, fortschritt.HintergrundStufe, fortschritt.HintergrundTempo);
        NavHintergrundWert.Text = $"{fortschritt.HintergrundStufe * 100:0} %";
        NavHintergrundTempoWert.Text = $"{fortschritt.HintergrundTempo:0.0}×";
        NavHintergrundRegler.IsEnabled = NavHintergrundTempo.IsEnabled = fortschritt.Hintergrund;
        App.SetzeFlaechenDeckkraft(fortschritt.HintergrundStufe, fortschritt.Hintergrund);
    }

    internal void HintergrundSetzen(bool an, double stufe, double tempo)
    {
        fortschritt.Hintergrund = an; fortschritt.HintergrundStufe = stufe; fortschritt.HintergrundTempo = tempo;
        hintergrundSync = true;
        NavHintergrundAn.IsChecked = an; NavHintergrundRegler.Value = stufe; NavHintergrundTempo.Value = tempo;
        hintergrundSync = false;
        HintergrundAnwenden();
        Speichern();
    }

    void NavHintergrundAn_Click(object sender, RoutedEventArgs e) =>
        HintergrundSetzen(NavHintergrundAn.IsChecked == true, fortschritt.HintergrundStufe, fortschritt.HintergrundTempo);

    void NavHintergrundRegler_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (hintergrundSync || !IsInitialized) return;
        HintergrundSetzen(fortschritt.Hintergrund, Math.Round(e.NewValue, 2), fortschritt.HintergrundTempo);
    }

    void NavHintergrundTempo_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (hintergrundSync || !IsInitialized) return;
        HintergrundSetzen(fortschritt.Hintergrund, fortschritt.HintergrundStufe, Math.Round(e.NewValue, 1));
    }

    // ===================================================== Toast & Erfolge

    internal void Toast(string titel, string text, string icon, string farbe)
    {
        ToastTitel.Text = titel;
        ToastText.Text = text;
        ToastIcon.Text = icon;
        ToastIcon.Foreground = Ui.B(farbe);
        ToastRahmen.BeginAnimation(OpacityProperty, null);
        ToastRahmen.Opacity = 0;
        ToastRahmen.Visibility = Visibility.Visible;
        ToastRahmen.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        toastTimer.Stop();
        toastTimer.Start();
    }

    void ToastAusblenden()
    {
        toastTimer.Stop();
        var anim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400));
        anim.Completed += (_, _) => ToastRahmen.Visibility = Visibility.Collapsed;
        ToastRahmen.BeginAnimation(OpacityProperty, anim);
    }

    internal void PruefeErfolge()
    {
        var jetzt = Erfolge.Erreicht(fortschritt, kurs);
        var neu = Erfolge.Alle.Where(e => jetzt.Contains(e.Id) && !bekannteErfolge.Contains(e.Id)).ToList();
        bekannteErfolge = jetzt;
        if (neu.Count == 1) Toast("Erfolg freigeschaltet: " + neu[0].Titel, neu[0].Beschreibung, "\uE734", "Gelb");
        else if (neu.Count > 1) Toast($"{neu.Count} neue Erfolge!", string.Join(", ", neu.Select(e => e.Titel)), "\uE734", "Gelb");
        if (neu.Count > 0 && seite == "erfolge") BaueSeite("erfolge");
    }
}
