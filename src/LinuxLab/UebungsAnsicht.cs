using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LinuxLab.Engine;
using LinuxLab.Engine.Kurs;
using LinuxLab.Engine.Simulation;

namespace LinuxLab;

/// <summary>
/// Eine Übung zum Mitmachen: Aufgabenkarte (nur das Ziel, nie der Befehl), Terminal, Dateibaum mit Rechten,
/// Prüfen (F6), Tipp, Zurücksetzen und – nach einer nicht bestandenen Prüfung – KI-Hilfe.
/// Wird für Lektionen, freie Aufgaben und Projektschritte benutzt.
/// </summary>
public sealed class UebungsAnsicht : Grid
{
    static readonly HttpClient KiClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    readonly Fortschritt fortschritt;
    readonly TerminalAnsicht term = new();
    readonly StackPanel aufgabe = new();
    readonly StackPanel ergebnis = new();
    readonly StackPanel dateien = new();
    readonly StackPanel rechte = new();
    readonly TextBlock dateienKopf = Ui.Text("Dateisystem", 12, "TextHell", FontWeights.SemiBold);
    readonly Button tippKnopf;
    Uebung u;
    string auswahlPfad;
    int kiStufe;

    public event Action<Uebung> Geloest;

    /// <summary>Springt zur nächsten Aufgabe. Ist sie gesetzt, erscheint nach bestandener Prüfung der Knopf „Nächste Aufgabe“ und bekommt den Fokus (Enter).</summary>
    public Action Weiter { get; set; }
    public event Action Befehl;
    public TerminalAnsicht Terminal => term;
    public Uebung Aktuell => u;

    public UebungsAnsicht(Fortschritt f)
    {
        fortschritt = f;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 200 });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var karte = new Border { Padding = new Thickness(22, 14, 22, 14), BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(0, 0, 0, 1), Child = aufgabe };
        Children.Add(karte);

        var mitte = new Grid();
        mitte.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        mitte.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        term.BorderThickness = new Thickness(0, 0, 1, 0);
        mitte.Children.Add(term);
        var rechts = new DockPanel { Margin = new Thickness(12, 10, 12, 10) };
        var kopf = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var virtuell = new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2), Child = Ui.Text("virtuell", 10.5, "TextGedimmt") };
        DockPanel.SetDock(virtuell, Dock.Right);
        kopf.Children.Add(virtuell); kopf.Children.Add(dateienKopf);
        DockPanel.SetDock(kopf, Dock.Top);
        rechts.Children.Add(kopf);
        DockPanel.SetDock(rechte, Dock.Bottom);
        rechts.Children.Add(rechte);
        rechts.Children.Add(new ScrollViewer { Content = dateien, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Grid.SetColumn(rechts, 1);
        mitte.Children.Add(rechts);
        Grid.SetRow(mitte, 1);
        Children.Add(new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(0, 0, 0, 1), Child = mitte });
        Grid.SetRow(Children[^1], 1);

        var leiste = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        var pruefen = Ui.Knopf("Prüfen (F6)", (_, _) => Pruefen(), akzent: true, icon: "\uE73E");
        pruefen.Margin = new Thickness(0, 0, 8, 0);
        tippKnopf = Ui.Knopf("Tipp", (_, _) => TippZeigen());
        tippKnopf.Margin = new Thickness(0, 0, 8, 0);
        var zurueck = Ui.Knopf("Zurücksetzen", async (_, _) =>
        {
            var a = await DialogService.ShowAsync("Übung zurücksetzen?", "Das Terminal und alle Dateien dieser Übung beginnen wieder beim Start. Gelöste Übungen bleiben gelöst.", DialogKind.Frage, "Zurücksetzen", cancelText: "Abbrechen");
            if (a == DialogAntwort.Primaer) Neustart();
        });
        var knoepfe = new StackPanel { Orientation = Orientation.Horizontal };
        knoepfe.Children.Add(pruefen); knoepfe.Children.Add(tippKnopf); knoepfe.Children.Add(zurueck);
        DockPanel.SetDock(knoepfe, Dock.Left);
        leiste.Children.Add(knoepfe);
        var hinweis = Ui.Text("Simulation · nichts am echten System", 10.5, "TextGedimmt");
        hinweis.HorizontalAlignment = HorizontalAlignment.Right; hinweis.VerticalAlignment = VerticalAlignment.Center;
        leiste.Children.Add(hinweis);
        Grid.SetRow(leiste, 2);
        Children.Add(leiste);

        var ergebnisScroll = new ScrollViewer { Content = ergebnis, MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(14, 0, 14, 10) };
        Grid.SetRow(ergebnisScroll, 3);
        Children.Add(ergebnisScroll);

        term.Ausgefuehrt += (_, _) => { fortschritt.Befehle++; DateienZeigen(); Befehl?.Invoke(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F6) { e.Handled = true; Pruefen(); } };
    }

    public void Zeigen(Uebung uebung, string titel, bool schonGeloest)
    {
        u = uebung;
        kiStufe = 0;
        aufgabe.Children.Clear();
        ergebnis.Children.Clear();
        var kopf = new WrapPanel();
        kopf.Children.Add(Ui.Text(titel, 14, "TextHell", FontWeights.Bold, new Thickness(0, 0, 10, 4)));
        if (schonGeloest) kopf.Children.Add(Abzeichen("✓ gelöst", "Gruen"));
        if (!string.IsNullOrEmpty(u.Schwierigkeit)) kopf.Children.Add(Abzeichen(u.Schwierigkeit, "Akzent"));
        aufgabe.Children.Add(kopf);

        var raster = new Grid();
        raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel"), LineHeight = 19, Margin = new Thickness(0, 0, 18, 0) };
        Ui.InlinesAusMarkdown(text.Inlines, u.Text);
        raster.Children.Add(text);
        var ziele = new StackPanel();
        foreach (var z in u.Ziele)
        {
            var zeile = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var punkt = Ui.Text("•", 12.5, "Akzent", rand: new Thickness(0, 0, 8, 0));
            DockPanel.SetDock(punkt, Dock.Left);
            zeile.Children.Add(punkt);
            var zt = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.B("TextHell") };
            Ui.InlinesAusMarkdown(zt.Inlines, z);
            zeile.Children.Add(zt);
            ziele.Children.Add(zeile);
        }
        Grid.SetColumn(ziele, 1);
        raster.Children.Add(ziele);
        aufgabe.Children.Add(raster);
        aufgabe.Children.Add(Ui.Text("Arbeite im Terminal unten. Mit „Prüfen“ (F6) kontrolliert LinuxLab deine Eingaben und den Zustand des Dateisystems.", 11.5, "TextGedimmt", rand: new Thickness(0, 10, 0, 0)));
        tippKnopf.IsEnabled = !string.IsNullOrWhiteSpace(u.Hinweis);
        Neustart();
    }

    /// <summary>Serie richtiger Prüfungen in Folge (pro Sitzung): gemeinsam für Lektionsübungen, freie Aufgaben, Projekte und Quiz.</summary>
    internal static readonly GenieSerie Genie = new();

    /// <summary>Hervorgehobene Zeile im Ergebnis, wenn die Serie "Du bist ein Genie!" auslöst.</summary>
    internal static Border GenieKasten() => new()
    {
        Background = Ui.Farbe("#2A2410"),
        BorderBrush = Ui.B("Gelb"),
        BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(12, 7, 12, 8),
        Margin = new Thickness(0, 4, 8, 6),
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock
        {
            Text = "✨ " + GenieSerie.Spruch + " ✨",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = Ui.B("Gelb"),
            TextWrapping = TextWrapping.Wrap,
        },
    };

    static Border Abzeichen(string text, string farbe) => new()
    {
        BorderBrush = Ui.B(farbe), BorderThickness = new Thickness(1), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(0, 0, 6, 4), VerticalAlignment = VerticalAlignment.Center,
        Child = Ui.Text(text, 10.5, farbe),
    };

    public void Neustart()
    {
        if (u == null) return;
        Terminal t;
        try { t = Pruefer.NeuesTerminal(u); }
        catch (Exception ex) { Fortschritt.Protokoll(ex, "Übung starten " + u.Id); t = new Terminal(Welt.Erstellen()); }
        term.Anzeigen(t);
        ergebnis.Children.Clear();
        auswahlPfad = null;
        DateienZeigen();
        Dispatcher.BeginInvoke(() => term.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    void TippZeigen()
    {
        if (u == null || string.IsNullOrWhiteSpace(u.Hinweis)) return;
        fortschritt.TippGenutzt = true;
        ErgebnisKarte("Tipp", u.Hinweis, "\uE82F", "Gelb", oben: true);
    }

    public void Pruefen()
    {
        if (u == null || term.Terminal == null) return;
        fortschritt.Pruefungen++;
        Pruefergebnis r;
        try { r = Pruefer.Pruefen(u, term.Terminal.Eintraege.ToList()); }
        catch (Exception ex)
        {
            Fortschritt.Protokoll(ex, "Prüfen " + u.Id);
            r = new Pruefergebnis { Bestanden = false, Meldungen = { "Die Prüfung ist an einem internen Fehler gescheitert. Versuch es bitte noch einmal." } };
        }
        var genieJetzt = Genie.Melde(r.Bestanden);
        ergebnis.Children.Clear();
        var kopf = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        kopf.Children.Add(Ui.Text("Prüfung", 12, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 10, 0)));
        kopf.Children.Add(Ui.Text(r.Gesamt > 0 ? $"{r.Erfuellt} von {r.Gesamt} Punkten erfüllt" : "", 11, "TextGedimmt"));
        ergebnis.Children.Add(kopf);
        var raster = new UniformGrid2();
        if (r.Bestanden)
        {
            foreach (var z in u.Ziele) raster.Add(Punkt(true, z));
            ergebnis.Children.Add(raster);
            ErgebnisKarte("Richtig gelöst!", "Stark – alle Prüfpunkte stimmen. Weiter geht's mit der nächsten Aufgabe.", "\uE73E", "Gruen");
            if (genieJetzt) ergebnis.Children.Add(GenieKasten());
            WeiterKnopfZeigen();
            Geloest?.Invoke(u);
        }
        else
        {
            foreach (var m in r.Meldungen) raster.Add(Punkt(false, m));
            ergebnis.Children.Add(raster);
            KiBereich(r);
        }
    }

    /// <summary>
    /// Nach bestandener Prüfung: Knopf „Nächste Aufgabe“ mit Fokus, damit Enter weiterführt.
    /// Wer danach ins Terminal klickt, tippt dort ganz normal; Enter im Terminal führt weiter den Befehl aus.
    /// </summary>
    void WeiterKnopfZeigen()
    {
        if (Weiter == null) return;
        var knopf = Ui.Knopf("Nächste Aufgabe", (_, _) => Weiter?.Invoke(), akzent: true, icon: "\uE76C");
        knopf.ToolTip = "Nächste Aufgabe (Enter)";
        knopf.Margin = new Thickness(0, 2, 8, 6);
        knopf.HorizontalAlignment = HorizontalAlignment.Left;
        ergebnis.Children.Add(knopf);
        int befehle = term.Terminal.Eintraege.Count;
        Dispatcher.BeginInvoke(() =>
        {
            // Wurde seit dem Prüfen noch etwas ins Terminal getippt und ausgeführt, bleibt der Fokus dort.
            if (term.Terminal == null || term.Terminal.Eintraege.Count != befehle) return;
            if (DialogService.IstOffen) return;
            if (knopf.IsVisible && knopf.IsEnabled) { knopf.Focus(); knopf.BringIntoView(); }
        }, DispatcherPriority.ApplicationIdle);
    }

    Border Punkt(bool ok, string text)
    {
        var zeile = new DockPanel();
        var icon = Ui.Text(ok ? "✓" : "✗", 13, ok ? "Gruen" : "Rot", FontWeights.Bold, new Thickness(0, 0, 10, 0));
        DockPanel.SetDock(icon, Dock.Left);
        zeile.Children.Add(icon);
        var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.B("TextHell") };
        Ui.InlinesAusMarkdown(t.Inlines, text);
        zeile.Children.Add(t);
        return new Border
        {
            BorderBrush = Ui.B(ok ? "Gruen" : "Rot"), BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 8, 8),
            Background = Ui.Farbe(ok ? "#1A4CC27A" : "#1AE07070"), Child = zeile,
        };
    }

    void ErgebnisKarte(string titel, string text, string icon, string farbe, bool oben = false)
    {
        var h = Ui.Hinweis(titel, text, farbe, icon);
        h.Margin = new Thickness(0, 4, 8, 6);
        if (oben) ergebnis.Children.Insert(0, h); else ergebnis.Children.Add(h);
    }

    // ---------------- KI-Hilfe ----------------

    void KiBereich(Pruefergebnis r)
    {
        var bereich = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        var leiste = new WrapPanel();
        var meldung = Ui.Text("", 11.5, "TextGedimmt", rand: new Thickness(10, 6, 0, 0));
        Button hinweisKnopf = null, loesungKnopf = null;
        async void Fragen(bool mitLoesung)
        {
            hinweisKnopf.IsEnabled = loesungKnopf.IsEnabled = false;
            meldung.Foreground = Ui.B("TextGedimmt");
            meldung.Text = "Die KI denkt nach …";
            KiErgebnis antwort;
            try
            {
                var befehle = string.Join("\n", term.Terminal.Eintraege.TakeLast(25));
                string version = typeof(UebungsAnsicht).Assembly.GetName().Version?.ToString(3) ?? "?";
                var aufgabe = u.Titel + "\n" + u.Text + "\nZiele:\n- " + string.Join("\n- ", u.Ziele);
                antwort = await KiHilfe.FragenAsync(KiClient, new KiAnfrage(aufgabe, befehle, string.Join("\n", u.Ziele),
                    KiHilfe.Kuerzen(term.AusgabeAlsText(), 2500), string.Join("\n", r.Meldungen), mitLoesung, version, kiStufe + 1));
            }
            catch (Exception ex)
            {
                Fortschritt.Protokoll(ex, "KI-Hilfe");
                antwort = new KiErgebnis(false, "Die KI-Hilfe hat gerade nicht funktioniert.");
            }
            hinweisKnopf.IsEnabled = loesungKnopf.IsEnabled = true;
            if (!antwort.Erfolg) { meldung.Foreground = Ui.B("Rot"); meldung.Text = antwort.Text; return; }
            meldung.Text = "";
            if (!mitLoesung) kiStufe++;
            bereich.Children.Add(Ui.Karte(new StackPanel
            {
                Children =
                {
                    Ui.Text(mitLoesung ? "Lösungsvorschlag der KI" : $"Hinweis {kiStufe} von der KI", 11.5, "Akzent", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)),
                    new TextBlock { Text = antwort.Text, FontFamily = Ui.UiSchrift, FontSize = 12, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap },
                },
            }, new Thickness(0, 8, 8, 0)));
        }
        hinweisKnopf = Ui.Knopf("KI um einen Hinweis bitten", (_, _) => Fragen(false), icon: "\uE99A");
        hinweisKnopf.Margin = new Thickness(0, 0, 8, 0);
        loesungKnopf = Ui.Knopf("Lösung zeigen", (_, _) => Fragen(true));
        leiste.Children.Add(hinweisKnopf); leiste.Children.Add(loesungKnopf); leiste.Children.Add(meldung);
        bereich.Children.Add(leiste);
        ergebnis.Children.Add(bereich);
    }

    // ---------------- Dateibaum ----------------

    void DateienZeigen()
    {
        dateien.Children.Clear();
        rechte.Children.Clear();
        var t = term.Terminal;
        if (t == null) return;
        var sh = t.Aktuell;
        string start = sh.Wer.IstRoot && sh.Cwd.StartsWith("/root") ? "/root" : (sh.Cwd.StartsWith(sh.Wer.Home) ? sh.Wer.Home : sh.Cwd);
        var wurzel = sh.M.Fs.Finden(start);
        dateienKopf.Text = sh.M.Hostname == "linuxlab" ? "Dateisystem" : "Dateisystem · " + sh.M.Hostname;
        if (wurzel == null) return;
        int zeilen = 0;
        Zeile(wurzel, start, "", true);
        void Ast(Knoten k, string einzug, int tiefe)
        {
            if (!k.IstVerzeichnis || tiefe > 2) return;
            var kinder = k.Kinder.Values.ToList();
            for (int i = 0; i < kinder.Count && zeilen < 60; i++)
            {
                bool letzt = i == kinder.Count - 1;
                Zeile(kinder[i], kinder[i].Name, einzug + (letzt ? "└── " : "├── "), false);
                if (kinder[i].IstVerzeichnis) Ast(kinder[i], einzug + (letzt ? "    " : "│   "), tiefe + 1);
            }
        }
        Ast(wurzel, "", 1);
        if (zeilen >= 60) dateien.Children.Add(Ui.Text("…", 11, "TextGedimmt"));

        void Zeile(Knoten k, string name, string einzug, bool istWurzel)
        {
            zeilen++;
            var g = new Grid { Cursor = Cursors.Hand, Background = System.Windows.Media.Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tb = new TextBlock { FontFamily = Ui.CodeSchrift, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
            tb.Inlines.Add(new System.Windows.Documents.Run(einzug) { Foreground = Ui.B("TextGedimmt") });
            tb.Inlines.Add(new System.Windows.Documents.Run(name + (k.IstVerzeichnis && !istWurzel ? "/" : "") + (k.IstLink ? " → " + k.LinkZiel : ""))
            { Foreground = Ui.B(k.IstVerzeichnis ? "TerminalPfad" : (k.Modus & 0b001_001_001) != 0 ? "TerminalPrompt" : "AusgabeText") });
            tb.ToolTip = k.Pfad;
            g.Children.Add(tb);
            var r = Ui.Text(k.RechteText(), 10.5, "TextGedimmt", rand: new Thickness(8, 0, 0, 0));
            r.FontFamily = Ui.CodeSchrift;
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            var rahmen = new Border { Padding = new Thickness(4, 2, 4, 2), Child = g };
            if (k.Pfad == auswahlPfad) { rahmen.Background = Ui.B("AuswahlFuellung"); rahmen.BorderBrush = Ui.B("AuswahlRahmen"); rahmen.BorderThickness = new Thickness(1); RechteZeigen(k); }
            rahmen.MouseLeftButtonUp += (_, _) => { auswahlPfad = k.Pfad; DateienZeigen(); };
            dateien.Children.Add(rahmen);
        }
    }

    void RechteZeigen(Knoten k)
    {
        var box = new StackPanel();
        var titel = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        titel.Inlines.Add("Rechte von ");
        titel.Inlines.Add(new System.Windows.Documents.Run(k.Name) { Foreground = Ui.B("Akzent") });
        box.Children.Add(titel);
        var g = new Grid();
        for (int c = 0; c < 4; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = c == 0 ? new GridLength(64) : new GridLength(1, GridUnitType.Star) });
        for (int z = 0; z < 4; z++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        string[] spalten = { "Lesen", "Schreiben", "Ausführen" };
        string[] zeilen = { "Besitzer", "Gruppe", "Andere" };
        for (int c = 0; c < 3; c++) { var t = Ui.Text(spalten[c], 10, "TextGedimmt"); t.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(t, c + 1); g.Children.Add(t); }
        for (int z = 0; z < 3; z++)
        {
            var t = Ui.Text(zeilen[z], 10.5, "TextMittel", rand: new Thickness(0, 3, 0, 3)); Grid.SetRow(t, z + 1); g.Children.Add(t);
            for (int c = 0; c < 3; c++)
            {
                bool ja = (k.Modus & (1 << (8 - (z * 3 + c)))) != 0;
                var zelle = new Border
                {
                    Margin = new Thickness(2), Padding = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(1),
                    BorderBrush = Ui.B(ja ? "Gruen" : "Rand"), Background = Ui.Farbe(ja ? "#224CC27A" : "#10FFFFFF"),
                    Child = new TextBlock { Text = ja ? "ja" : "nein", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.B(ja ? "Gruen" : "TextGedimmt") },
                };
                Grid.SetRow(zelle, z + 1); Grid.SetColumn(zelle, c + 1); g.Children.Add(zelle);
            }
        }
        box.Children.Add(g);
        var wer = new TextBlock { FontSize = 10.5, Foreground = Ui.B("TextGedimmt"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        wer.Inlines.Add("Besitzer: "); wer.Inlines.Add(new System.Windows.Documents.Run(k.Besitzer) { Foreground = Ui.B("TextHell") });
        wer.Inlines.Add(" · Gruppe: "); wer.Inlines.Add(new System.Windows.Documents.Run(k.Gruppe) { Foreground = Ui.B("TextHell") });
        wer.Inlines.Add(" · " + Rechte.Oktal(k.Modus));
        box.Children.Add(wer);
        rechte.Children.Add(new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 10, 0, 0), Child = box });
    }
}

/// <summary>Zwei Spalten, die mit dem Platz wachsen (Prüfpunkte nebeneinander).</summary>
public sealed class UniformGrid2 : System.Windows.Controls.Primitives.UniformGrid
{
    public UniformGrid2() { Columns = 2; }
    public void Add(UIElement e) => Children.Add(e);
}
