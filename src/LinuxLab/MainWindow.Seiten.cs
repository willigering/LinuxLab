using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LinuxLab.Engine;
using LinuxLab.Engine.Kurs;
using LinuxLab.Engine.Simulation;

namespace LinuxLab;

/// <summary>Die Seiten außerhalb des Lernpfads.</summary>
public partial class MainWindow
{
    UebungsAnsicht freieAnsicht, projektAnsicht;
    TerminalAnsicht freiesTerminal;
    string freiFilter = "alle";
    string projektId;
    int projektSchritt;

    void BaueSeite(string ziel)
    {
        SeitenInhalt.Children.Clear();
        SeitenScroll.ScrollToTop();
        bool host = ziel is "frei" or "terminal" or "notizen" or "projekte";
        var leiste = UnterseitenLeiste(ziel);
        if (leiste != null && !host) SeitenInhalt.Children.Add(leiste);
        SeitenScroll.Visibility = host ? Visibility.Collapsed : Visibility.Visible;
        SeitenHost.Visibility = host ? Visibility.Visible : Visibility.Collapsed;
        switch (ziel)
        {
            case "frei": SeitenHost.Content = SeiteFrei(); break;
            case "terminal": SeitenHost.Content = MitLeiste(leiste, SeiteTerminal()); break;
            case "notizen": SeitenHost.Content = MitLeiste(leiste, SeiteNotizen()); break;
            case "projekte": SeitenHost.Content = SeiteProjekte(); break;
            case "einstellungen": SeiteEinstellungen(); break;
            case "linux": SeiteLinux(); break;
            case "begriffe": SeiteBegriffe(); break;
            case "fortschritt": SeiteFortschritt(); break;
            case "erfolge": SeiteErfolge(); break;
            case "design": SeiteDesign(); break;
        }
    }

    /// <summary>Leiste oben auf zusammengelegten Seiten: Terminal | Code-Notizen, Linux | Begriffe, Fortschritt | Erfolge, Einstellungen | Design.</summary>
    StackPanel UnterseitenLeiste(string name)
    {
        var gruppen = new (string[] Ids, string[] Titel)[]
        {
            (new[] { "terminal", "notizen" }, new[] { "Terminal", "Code-Notizen" }),
            (new[] { "linux", "begriffe" }, new[] { "Linux", "Begriffe" }),
            (new[] { "fortschritt", "erfolge" }, new[] { "Fortschritt", "Erfolge" }),
            (new[] { "einstellungen", "design" }, new[] { "Einstellungen", "Design" }),
        };
        foreach (var g in gruppen)
        {
            int ist = Array.IndexOf(g.Ids, name);
            if (ist < 0) continue;
            var leiste = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            for (int k = 0; k < g.Ids.Length; k++)
            {
                string ziel = g.Ids[k];
                var rb = new RadioButton { Content = g.Titel[k], GroupName = "Unterseite", IsChecked = k == ist };
                if (TryFindResource("ReiterKnopf") is Style stil) rb.Style = stil;
                rb.Checked += (_, _) => { if (seite != ziel) NavSetzen(ziel); };
                leiste.Children.Add(rb);
            }
            return leiste;
        }
        return null;
    }

    static UIElement MitLeiste(StackPanel leiste, UIElement inhalt)
    {
        if (leiste == null) return inhalt;
        leiste.Margin = new Thickness(4, 4, 0, 8);
        var raster = new Grid();
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(inhalt, 1);
        raster.Children.Add(leiste);
        raster.Children.Add(inhalt);
        return raster;
    }

    void SeitenKopf(string titel, string untertitel, string icon)
    {
        var kopf = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        kopf.Children.Add(Ui.Icon(icon, 22));
        kopf.Children.Add(Ui.Text("  " + titel, 23.5, "TextHell", FontWeights.Bold));
        SeitenInhalt.Children.Add(kopf);
        SeitenInhalt.Children.Add(Ui.Text(untertitel, 13, "TextMittel", rand: new Thickness(0, 0, 0, 18)));
    }

    static StackPanel Kopf(string titel, string untertitel, string icon)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        var k = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        k.Children.Add(Ui.Icon(icon, 20));
        k.Children.Add(Ui.Text("  " + titel, 21, "TextHell", FontWeights.Bold));
        sp.Children.Add(k);
        sp.Children.Add(Ui.Text(untertitel, 12.5, "TextMittel"));
        return sp;
    }

    static Border Listeneintrag(UIElement inhalt, bool aktiv, Action klick)
    {
        var b = new Border
        {
            Child = inhalt, Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(0, 0, 0, 3), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
            BorderBrush = Ui.B(aktiv ? "AkzentDunkel" : "Rand"), Background = aktiv ? Ui.B("AkzentHintergrund") : Ui.B("KarteHell"),
        };
        b.MouseLeftButtonUp += (_, _) => klick();
        return b;
    }

    // ---------------- Freie Aufgaben ----------------

    UIElement SeiteFrei()
    {
        var alle = kurs.FreieAufgaben;
        var aktuelle = alle.FirstOrDefault(a => a.Id == fortschritt.LetzteFreieAufgabe) ?? alle.FirstOrDefault(a => !fortschritt.ErledigteFreieAufgaben.Contains(a.Id)) ?? alle[0];
        var raster = new Grid();
        raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
        raster.ColumnDefinitions.Add(new ColumnDefinition());
        var links = new DockPanel { Margin = new Thickness(20, 20, 14, 16) };
        int erledigt = alle.Count(a => fortschritt.ErledigteFreieAufgaben.Contains(a.Id));
        var kopf = Kopf("Freie Aufgaben", $"{alle.Count} Aufgaben aus dem Admin-Alltag, {erledigt} erledigt. Ohne Reihenfolge – such dir eine aus.", "\uE7C1");
        DockPanel.SetDock(kopf, Dock.Top);
        links.Children.Add(kopf);
        var filter = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (id, name) in new[] { ("alle", "Alle"), ("leicht", "Leicht"), ("mittel", "Mittel"), ("schwer", "Schwer") })
        {
            var rb = new RadioButton { Style = (Style)FindResource("PillenKnopf"), Content = name, GroupName = "FreiFilter", IsChecked = freiFilter == id, Margin = new Thickness(0, 0, 6, 4) };
            rb.Checked += (_, _) => { freiFilter = id; SeitenHost.Content = SeiteFrei(); };
            filter.Children.Add(rb);
        }
        DockPanel.SetDock(filter, Dock.Top);
        links.Children.Add(filter);
        var liste = new StackPanel();
        foreach (var a in alle.Where(a => freiFilter == "alle" || a.Schwierigkeit == freiFilter))
        {
            bool ok = fortschritt.ErledigteFreieAufgaben.Contains(a.Id);
            var zeile = new DockPanel();
            var status = Ui.Text(ok ? "✓" : "", 12, "Gruen", rand: new Thickness(6, 0, 0, 0));
            DockPanel.SetDock(status, Dock.Right);
            zeile.Children.Add(status);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = a.Titel, FontSize = 12, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap });
            info.Children.Add(Ui.Text($"{a.Thema} · {a.Schwierigkeit}", 10.5, a.Schwierigkeit == "schwer" ? "Rot" : a.Schwierigkeit == "mittel" ? "Gelb" : "TextGedimmt"));
            zeile.Children.Add(info);
            var aufgabe = a;
            liste.Children.Add(Listeneintrag(zeile, a == aktuelle, () => { fortschritt.LetzteFreieAufgabe = aufgabe.Id; Speichern(); SeitenHost.Content = SeiteFrei(); }));
        }
        links.Children.Add(new ScrollViewer { Content = liste, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        raster.Children.Add(links);

        if (freieAnsicht == null)
        {
            freieAnsicht = new UebungsAnsicht(fortschritt);
            freieAnsicht.Terminal.Schriftgroesse = fortschritt.Schriftgroesse;
            freieAnsicht.Geloest += u =>
            {
                if (!fortschritt.ErledigteFreieAufgaben.Add(u.Id)) return;
                Speichern();
                PruefeErfolge();
                Dispatcher.BeginInvoke(() => { if (seite == "frei") SeitenHost.Content = SeiteFrei(); });
            };
        }
        if (freieAnsicht.Parent is Panel alt) alt.Children.Remove(freieAnsicht);
        var rechts = new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1, 0, 0, 0), Child = freieAnsicht };
        if (freieAnsicht.Parent is Border altB) altB.Child = null;
        rechts.Child = freieAnsicht;
        Grid.SetColumn(rechts, 1);
        raster.Children.Add(rechts);
        var sichtbareFrei = alle.Where(a => freiFilter == "alle" || a.Schwierigkeit == freiFilter).ToList();
        var naechsteFrei = sichtbareFrei.SkipWhile(x => x != aktuelle).Skip(1).FirstOrDefault(x => !fortschritt.ErledigteFreieAufgaben.Contains(x.Id));
        freieAnsicht.Weiter = naechsteFrei == null ? null : () => { fortschritt.LetzteFreieAufgabe = naechsteFrei.Id; Speichern(); SeitenHost.Content = SeiteFrei(); };
        if (freieAnsicht.Aktuell != aktuelle) freieAnsicht.Zeigen(aktuelle, aktuelle.Titel, fortschritt.ErledigteFreieAufgaben.Contains(aktuelle.Id));
        return raster;
    }

    // ---------------- Terminal ----------------

    UIElement SeiteTerminal()
    {
        var raster = new Grid { Margin = new Thickness(22, 20, 22, 18) };
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition());
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.Children.Add(Kopf("Terminal", "Ein freies Linux zum Ausprobieren: Rechner „linuxlab“, du bist „user“, sudo funktioniert. Alles ist simuliert – am echten Windows passiert nichts.", "\uE756"));
        if (freiesTerminal == null)
        {
            freiesTerminal = new TerminalAnsicht("Terminal – freies Ausprobieren");
            freiesTerminal.Schriftgroesse = fortschritt.Schriftgroesse;
            freiesTerminal.Anzeigen(new Terminal(Welt.Erstellen()), "Willkommen im freien Terminal. Probier z. B. ls -la, cat /etc/os-release, help oder man ls.");
            freiesTerminal.Ausgefuehrt += (_, a) =>
            {
                fortschritt.Befehle++; fortschritt.TerminalBefehle++;
                if (freiesTerminal.Terminal.Aktuell.Wer.IstRoot) fortschritt.RootGewesen = true;
                if (fortschritt.TerminalBefehle % 10 == 0) { Speichern(); PruefeErfolge(); }
            };
        }
        if (freiesTerminal.Parent is Border alt) alt.Child = null;
        var rahmen = new Border { Child = freiesTerminal };
        Grid.SetRow(rahmen, 1);
        raster.Children.Add(rahmen);
        var leiste = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        leiste.Children.Add(Ui.Knopf("Neu starten", async (_, _) =>
        {
            var a = await DialogService.ShowAsync("Terminal neu starten?", "Alle Dateien und Änderungen im freien Terminal gehen verloren. Dein Lernfortschritt bleibt.", DialogKind.Frage, "Neu starten", cancelText: "Abbrechen");
            if (a == DialogAntwort.Primaer) freiesTerminal.Anzeigen(new Terminal(Welt.Erstellen()), "Neu gestartet – frisches System.");
        }, icon: "\uE72C"));
        leiste.Children.Add(Ui.Knopf("Befehle als Code-Notiz speichern", (_, _) =>
        {
            var befehle = string.Join("\n", freiesTerminal.Terminal.Eintraege.Where(e => !e.StartsWith('\u0001')).TakeLast(40));
            if (befehle.Length == 0) { Toast("Noch nichts da", "Gib zuerst ein paar Befehle ein.", "\uE946", "Akzent"); return; }
            notizVorlage = befehle;
            NavSetzen("notizen");
        }, icon: "\uE70B"));
        Grid.SetRow(leiste, 2);
        raster.Children.Add(leiste);
        Dispatcher.BeginInvoke(() => freiesTerminal.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        return raster;
    }

    // ---------------- Code-Notizen ----------------

    readonly CodeNotizen notizAblage = new(Path.Combine(Fortschritt.Ordner, "CodeNotizen"));
    CodeNotiz notizAktuell;
    string notizVorlage;
    TextBox notizTitel, notizKommentar, notizCode;
    bool notizGeaendert;

    UIElement SeiteNotizen()
    {
        List<CodeNotiz> notizen;
        try { notizen = notizAblage.Laden((d, ex) => Fortschritt.Protokoll(ex, "Code-Notiz lesen: " + d)); }
        catch (Exception ex) { Fortschritt.Protokoll(ex, "Code-Notizen öffnen"); notizen = new(); }
        if (notizVorlage != null)
        {
            notizAktuell = new CodeNotiz(Guid.NewGuid(), "Befehle aus dem Terminal", "", notizVorlage, DateTimeOffset.Now);
            notizVorlage = null;
            notizGeaendert = true;
        }
        var raster = new Grid { Margin = new Thickness(22, 20, 22, 18) };
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition());
        raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        raster.ColumnDefinitions.Add(new ColumnDefinition());
        var kopf = Kopf("Code-Notizen", "Deine Spickzettel: nützliche Befehle mit eigenen Erklärungen. Gespeichert auf diesem Rechner.", "\uE70B");
        Grid.SetColumnSpan(kopf, 2);
        raster.Children.Add(kopf);

        var links = new DockPanel { Margin = new Thickness(0, 0, 16, 0) };
        var suche = new TextBox { Margin = new Thickness(0, 0, 0, 8), ToolTip = "Durchsucht Titel, Notizen und Befehle" };
        System.Windows.Automation.AutomationProperties.SetName(suche, "Volltextsuche");
        DockPanel.SetDock(suche, Dock.Top);
        links.Children.Add(suche);
        var neu = Ui.Knopf("Neue Notiz", (_, _) => { if (NotizEntwurfAbschliessen()) { notizAktuell = null; SeitenHost.Content = SeiteNotizen(); } }, icon: "\uE710");
        neu.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(neu, Dock.Bottom);
        links.Children.Add(neu);
        var liste = new StackPanel();
        void ListeFuellen()
        {
            liste.Children.Clear();
            foreach (var n in notizen.Where(n => n.PasstZu(suche.Text)).OrderByDescending(n => n.Geaendert))
            {
                var info = new StackPanel();
                info.Children.Add(new TextBlock { Text = n.Titel, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap });
                info.Children.Add(Ui.Text(n.Geaendert.LocalDateTime.ToString("dd.MM.yyyy HH:mm"), 10.5, "TextGedimmt"));
                var notiz = n;
                liste.Children.Add(Listeneintrag(info, notizAktuell?.Id == n.Id, () => { if (NotizEntwurfAbschliessen()) { notizAktuell = notiz; SeitenHost.Content = SeiteNotizen(); } }));
            }
            if (liste.Children.Count == 0) liste.Children.Add(Ui.Text(notizen.Count == 0 ? "Noch keine Notizen." : "Keine Treffer.", 12, "TextGedimmt"));
        }
        suche.TextChanged += (_, _) => ListeFuellen();
        ListeFuellen();
        links.Children.Add(new ScrollViewer { Content = liste, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetRow(links, 1);
        raster.Children.Add(links);

        var rechts = new DockPanel();
        var oben = new StackPanel();
        oben.Children.Add(Ui.Text("Titel", 11.5, "TextMittel", rand: new Thickness(0, 0, 0, 4)));
        notizTitel = new TextBox { Text = notizAktuell?.Titel ?? "", MaxLength = 120 };
        oben.Children.Add(notizTitel);
        oben.Children.Add(Ui.Text("Notizen / Erklärung", 11.5, "TextMittel", rand: new Thickness(0, 12, 0, 4)));
        notizKommentar = new TextBox { Text = notizAktuell?.Kommentar ?? "", Height = 84, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        oben.Children.Add(notizKommentar);
        oben.Children.Add(Ui.Text("Befehle", 11.5, "TextMittel", rand: new Thickness(0, 12, 0, 4)));
        DockPanel.SetDock(oben, Dock.Top);
        rechts.Children.Add(oben);
        var meldung = Ui.Text("", 11.5, "TextMittel", rand: new Thickness(0, 8, 0, 8));
        var knoepfe = new WrapPanel();
        knoepfe.Children.Add(Ui.Knopf("Speichern (Strg+S)", (_, _) => NotizSpeichern(meldung), akzent: true, icon: "\uE74E"));
        knoepfe.Children.Add(Ui.Knopf("Im Terminal ausführen", (_, _) =>
        {
            var zeilen = notizCode.Text.Replace("\r", "").Split('\n').Where(z => z.Trim().Length > 0 && !z.TrimStart().StartsWith('#')).ToList();
            NavSetzen("terminal");
            foreach (var z in zeilen) freiesTerminal.Ausfuehren(z);
        }, icon: "\uE768"));
        var loeschen = Ui.Knopf("Löschen", async (_, _) =>
        {
            if (notizAktuell == null) return;
            var a = await DialogService.ShowAsync("Notiz löschen?", $"„{notizAktuell.Titel}“ wird endgültig gelöscht.", DialogKind.Gefahr, "Löschen", cancelText: "Abbrechen");
            if (a != DialogAntwort.Primaer) return;
            try { notizAblage.Loeschen(notizAktuell.Id); } catch (Exception ex) { Fortschritt.Protokoll(ex, "Code-Notiz löschen"); }
            notizAktuell = null; notizGeaendert = false;
            SeitenHost.Content = SeiteNotizen();
        }, icon: "\uE74D");
        loeschen.IsEnabled = notizAktuell != null && notizen.Any(n => n.Id == notizAktuell.Id);
        knoepfe.Children.Add(loeschen);
        var unten = new StackPanel();
        unten.Children.Add(meldung);
        unten.Children.Add(knoepfe);
        DockPanel.SetDock(unten, Dock.Bottom);
        rechts.Children.Add(unten);
        notizCode = new TextBox
        {
            Text = notizAktuell?.Code ?? "", AcceptsReturn = true, AcceptsTab = true, FontFamily = Ui.CodeSchrift, FontSize = 13,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap,
            Background = Ui.B("AusgabeFlaeche"), Foreground = Ui.B("AusgabeText"), Padding = new Thickness(10, 8, 10, 8),
        };
        System.Windows.Automation.AutomationProperties.SetName(notizCode, "Befehle");
        rechts.Children.Add(notizCode);
        foreach (var tb in new[] { notizTitel, notizKommentar, notizCode }) tb.TextChanged += (_, _) => notizGeaendert = true;
        rechts.PreviewKeyDown += (_, e) => { if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; NotizSpeichern(meldung); } };
        if (notizAktuell == null) notizGeaendert = false;
        Grid.SetRow(rechts, 1); Grid.SetColumn(rechts, 1);
        raster.Children.Add(rechts);
        return raster;
    }

    void NotizSpeichern(TextBlock meldung)
    {
        string titel = notizTitel.Text.Trim();
        if (titel.Length == 0 && notizCode.Text.Trim().Length == 0) { if (meldung != null) meldung.Text = "Gib einen Titel oder Befehle ein."; return; }
        if (titel.Length == 0) titel = "Ohne Titel";
        var n = new CodeNotiz(notizAktuell?.Id ?? Guid.NewGuid(), titel, notizKommentar.Text, notizCode.Text.Replace("\r\n", "\n"), DateTimeOffset.Now);
        try
        {
            notizAblage.Speichern(n);
            notizAktuell = n; notizGeaendert = false;
            if (meldung != null) { SeitenHost.Content = SeiteNotizen(); Toast("Gespeichert", $"„{titel}“ liegt in deinen Code-Notizen.", "\uE74E", "Gruen"); }
        }
        catch (Exception ex)
        {
            Fortschritt.Protokoll(ex, "Code-Notiz speichern");
            if (meldung != null) { meldung.Text = "Speichern fehlgeschlagen: " + ex.Message; meldung.Foreground = Ui.B("Rot"); }
        }
    }

    /// <summary>Ungespeicherte Notiz beim Verlassen still sichern (nichts geht verloren). Liefert true, wenn es weitergehen darf.</summary>
    bool NotizEntwurfAbschliessen()
    {
        if (!notizGeaendert || notizTitel == null || NurAnzeige) return true;
        if (notizTitel.Text.Trim().Length == 0 && notizCode.Text.Trim().Length == 0 && notizKommentar.Text.Trim().Length == 0) { notizGeaendert = false; return true; }
        NotizSpeichern(null);
        return true;
    }

    // ---------------- Projekte ----------------

    UIElement SeiteProjekte()
    {
        var projekte = kurs.Projekte;
        var p = projekte.FirstOrDefault(x => x.Id == projektId) ?? projekte[0];
        projektId = p.Id;
        var raster = new Grid();
        raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
        raster.ColumnDefinitions.Add(new ColumnDefinition());
        var links = new DockPanel { Margin = new Thickness(20, 20, 14, 16) };
        var kopf = Kopf("Projekte", "Größere Aufgaben in mehreren Schritten – so wie im Job. Jeder Schritt baut auf dem vorigen auf.", "\uE8B7");
        DockPanel.SetDock(kopf, Dock.Top);
        links.Children.Add(kopf);
        var liste = new StackPanel();
        foreach (var pr in projekte)
        {
            int ok = pr.Schritte.Count(s => fortschritt.ErledigteProjektschritte.Contains(s.Id));
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = pr.Titel, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap });
            info.Children.Add(Ui.Text($"{ok}/{pr.Schritte.Count} Schritte" + (ok == pr.Schritte.Count ? " · fertig ✓" : ""), 10.5, ok == pr.Schritte.Count ? "Gruen" : "TextGedimmt"));
            info.Children.Add(new ProgressBar { Maximum = pr.Schritte.Count, Value = ok, Height = 3, Margin = new Thickness(0, 5, 0, 0) });
            var projekt = pr;
            liste.Children.Add(Listeneintrag(info, pr == p, () => { projektId = projekt.Id; projektSchritt = -1; SeitenHost.Content = SeiteProjekte(); }));
        }
        links.Children.Add(new ScrollViewer { Content = liste, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        raster.Children.Add(links);

        int ersterOffener = p.Schritte.FindIndex(s => !fortschritt.ErledigteProjektschritte.Contains(s.Id));
        if (ersterOffener < 0) ersterOffener = p.Schritte.Count - 1;
        if (projektSchritt < 0 || projektSchritt > ersterOffener) projektSchritt = ersterOffener;
        var rechts = new Grid();
        rechts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rechts.RowDefinitions.Add(new RowDefinition());
        var oben = new StackPanel { Margin = new Thickness(22, 16, 22, 6) };
        oben.Children.Add(Ui.Text(p.Titel, 17, "TextHell", FontWeights.Bold, new Thickness(0, 0, 0, 4)));
        var beschr = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel"), Margin = new Thickness(0, 0, 0, 8) };
        Ui.InlinesAusMarkdown(beschr.Inlines, p.Beschreibung);
        oben.Children.Add(beschr);
        var chips = new WrapPanel();
        for (int i = 0; i < p.Schritte.Count; i++)
        {
            int j = i;
            bool ok = fortschritt.ErledigteProjektschritte.Contains(p.Schritte[i].Id), akt = i == projektSchritt, frei = i <= ersterOffener;
            var chip = new Border
            {
                Child = Ui.Text((ok ? "✓ " : frei ? "" : "· ") + $"Schritt {i + 1}", 11, akt ? "AkzentText" : ok ? "Gruen" : frei ? "TextMittel" : "TextGedimmt"),
                Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 5, 4), BorderThickness = new Thickness(1),
                BorderBrush = Ui.B(akt ? "Akzent" : ok ? "Gruen" : "Rand"), Background = akt ? Ui.B("Akzent") : Brushes.Transparent,
                Cursor = frei ? Cursors.Hand : Cursors.Arrow, ToolTip = frei ? p.Schritte[i].Titel : "Erst den vorigen Schritt lösen",
            };
            if (frei) chip.MouseLeftButtonUp += (_, _) => { projektSchritt = j; SeitenHost.Content = SeiteProjekte(); };
            chips.Children.Add(chip);
        }
        oben.Children.Add(chips);
        rechts.Children.Add(oben);
        if (projektAnsicht == null)
        {
            projektAnsicht = new UebungsAnsicht(fortschritt);
            projektAnsicht.Terminal.Schriftgroesse = fortschritt.Schriftgroesse;
            projektAnsicht.Geloest += u =>
            {
                if (!fortschritt.ErledigteProjektschritte.Add(u.Id)) return;
                Speichern();
                PruefeErfolge();
                Dispatcher.BeginInvoke(() => { if (seite == "projekte") SeitenHost.Content = SeiteProjekte(); });
            };
        }
        if (projektAnsicht.Parent is Panel alt) alt.Children.Remove(projektAnsicht);
        Grid.SetRow(projektAnsicht, 1);
        rechts.Children.Add(projektAnsicht);
        int naechsterSchritt = projektSchritt + 1;
        projektAnsicht.Weiter = naechsterSchritt < p.Schritte.Count ? () => { projektSchritt = naechsterSchritt; SeitenHost.Content = SeiteProjekte(); } : null;
        var schritt = p.Schritte[projektSchritt];
        if (projektAnsicht.Aktuell != schritt) projektAnsicht.Zeigen(schritt, $"Schritt {projektSchritt + 1}: {schritt.Titel}", fortschritt.ErledigteProjektschritte.Contains(schritt.Id));
        var rahmen = new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1, 0, 0, 0), Child = rechts };
        Grid.SetColumn(rahmen, 1);
        raster.Children.Add(rahmen);
        return raster;
    }

    // ---------------- Einstellungen ----------------

    void SeiteEinstellungen()
    {
        SeitenKopf("Einstellungen", "Terminal, Updates und dein Lernstand.", "\uE713");
        var term = new StackPanel();
        term.Children.Add(Ui.Text("Terminal", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        var groesseText = Ui.Text($"Schriftgröße: {fortschritt.Schriftgroesse:0} pt", 12.5, "TextMittel");
        var groesse = new Slider { Minimum = 10, Maximum = 24, Value = fortschritt.Schriftgroesse, SmallChange = 1, LargeChange = 2, IsSnapToTickEnabled = true, TickFrequency = 1, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        groesse.ValueChanged += (_, e) =>
        {
            fortschritt.Schriftgroesse = e.NewValue;
            groesseText.Text = $"Schriftgröße: {e.NewValue:0} pt";
            foreach (var t in new[] { lektionsUebung?.Terminal, freieAnsicht?.Terminal, projektAnsicht?.Terminal, freiesTerminal }) if (t != null) t.Schriftgroesse = e.NewValue;
            Speichern();
        };
        term.Children.Add(groesseText); term.Children.Add(groesse);
        SeitenInhalt.Children.Add(Ui.Karte(term));

        var upd = new StackPanel();
        upd.Children.Add(Ui.Text("Updates", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        var beimStart = new CheckBox { Content = "Beim Start still nach einer neuen Version suchen", IsChecked = fortschritt.UpdateBeimStart };
        beimStart.Click += (_, _) => { fortschritt.UpdateBeimStart = beimStart.IsChecked == true; Speichern(); };
        upd.Children.Add(beimStart);
        var jetzt = Ui.Knopf("Jetzt nach Updates suchen", (_, _) => _ = NachUpdatesSuchenAsync(true), icon: "\uE895");
        jetzt.HorizontalAlignment = HorizontalAlignment.Left; jetzt.Margin = new Thickness(0, 10, 0, 0);
        upd.Children.Add(jetzt);
        upd.Children.Add(Ui.Text($"Installiert: LinuxLab {Aktualisierung.Anzeige(EigeneVersion)}", 11.5, "TextGedimmt", rand: new Thickness(0, 8, 0, 0)));
        SeitenInhalt.Children.Add(Ui.Karte(upd));

        var lern = new StackPanel();
        lern.Children.Add(Ui.Text("Lernstand", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        lern.Children.Add(Ui.Text("Gespeichert in:", 12, "TextMittel"));
        var pfad = Ui.Text(Fortschritt.Datei, 12, "TextHell"); pfad.FontFamily = Ui.CodeSchrift;
        lern.Children.Add(pfad);
        if (Fortschritt.GlobalVerwaltet) lern.Children.Add(Ui.Text("Der Speicherort wird von der DEV Suite verwaltet.", 11.5, "TextGedimmt"));
        var ordner = Ui.Knopf("Ordner öffnen", (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.GetDirectoryName(Fortschritt.Datei) + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { Fortschritt.Protokoll(ex, "Ordner öffnen"); }
        }, icon: "\uE838");
        ordner.HorizontalAlignment = HorizontalAlignment.Left; ordner.Margin = new Thickness(0, 8, 0, 10);
        lern.Children.Add(ordner);
        var frei = new CheckBox { Content = "Alle Lektionen freischalten (ohne Reihenfolge lernen)", IsChecked = fortschritt.AllesFreigeschaltet };
        frei.Click += (_, _) => { fortschritt.AllesFreigeschaltet = frei.IsChecked == true; Speichern(); LernpfadAufbauen(); };
        lern.Children.Add(frei);
        var reset = Ui.Knopf("Lernstand zurücksetzen …", async (_, _) =>
        {
            var a = await DialogService.ShowAsync("Wirklich alles zurücksetzen?", "Gelöste Übungen, Quiz-Ergebnisse, freie Aufgaben und Projekte werden gelöscht. Einstellungen und Code-Notizen bleiben.", DialogKind.Gefahr, "Zurücksetzen", cancelText: "Abbrechen");
            if (a != DialogAntwort.Primaer) return;
            fortschritt.UebernimmLernstand(new Fortschritt());
            bekannteErfolge = Erfolge.Erreicht(fortschritt, kurs);
            lektionIndex = 0; uebungIndex = 0;
            lektionsUebung = null; freieAnsicht = null; projektAnsicht = null;
            Speichern(); LernpfadAufbauen(); FortschrittAnzeigen();
            Toast("Zurückgesetzt", "Alles auf Anfang – viel Spaß beim Lernen!", "\uE72C", "Akzent");
        }, icon: "\uE74D");
        reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 12, 0, 0);
        lern.Children.Add(reset);
        SeitenInhalt.Children.Add(Ui.Karte(lern));

        var ueber = new StackPanel();
        ueber.Children.Add(Ui.Text("Über LinuxLab", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        ueber.Children.Add(Ui.Text($"{Produkt.Name} {Aktualisierung.Anzeige(EigeneVersion)} – {Produkt.Untertitel}. Entwickelt von {Produkt.Entwickler}. MIT-Lizenz.", 12, "TextMittel"));
        ueber.Children.Add(Ui.Text("Schrift: JetBrains Mono (SIL Open Font License 1.1). Der Pinguin ist eine eigene Zeichnung und kein offizielles Tux-Bild. Linux® ist eine eingetragene Marke von Linus Torvalds.", 11.5, "TextGedimmt", rand: new Thickness(0, 6, 0, 0)));
        ueber.Children.Add(Ui.Text("Alle Befehle laufen in einer Simulation. LinuxLab verändert nichts an deinem Windows.", 11.5, "TextGedimmt", rand: new Thickness(0, 6, 0, 0)));
        var web = Ui.Knopf("Webseite öffnen", (_, _) => { try { Process.Start(new ProcessStartInfo(Produkt.Webseite) { UseShellExecute = true }); } catch { } }, icon: "\uE774");
        web.HorizontalAlignment = HorizontalAlignment.Left; web.Margin = new Thickness(0, 10, 0, 0);
        ueber.Children.Add(web);
        SeitenInhalt.Children.Add(Ui.Karte(ueber));
    }

    // ---------------- Linux (Theorie-Überblick) ----------------

    void SeiteLinux()
    {
        SeitenKopf("Linux", "Das simulierte System und alle Theorieseiten auf einen Blick – zum Nachschlagen.", "\uE7F8");
        var sys = new StackPanel();
        sys.Children.Add(Ui.Text("Dein Übungsrechner", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        foreach (var z in new[]
        {
            "Rechnername `linuxlab`, du arbeitest als `user` mit dem Home-Verzeichnis `/home/user`.",
            "Mit `sudo` bekommst du Administratorrechte – in der Simulation ohne Passwort.",
            "Im Netz gibt es den Server `server01`, den du per `ssh` erreichst.",
            "Dienste, Pakete, Prozesse, Cron und Logs verhalten sich wie auf einem Debian-/Ubuntu-System.",
            "Nichts davon läuft auf deinem echten Windows – du kannst nichts kaputt machen.",
        })
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel"), Margin = new Thickness(0, 0, 0, 4) };
            Ui.InlinesAusMarkdown(t.Inlines, "•  " + z);
            sys.Children.Add(t);
        }
        SeitenInhalt.Children.Add(Ui.Karte(sys));
        foreach (var stufe in kurs.Stufen)
        {
            SeitenInhalt.Children.Add(Ui.Text($"Stufe {stufe.Nr}: {stufe.Titel}", 15, "Akzent", FontWeights.SemiBold, new Thickness(0, 8, 0, 4)));
            SeitenInhalt.Children.Add(Ui.Text(stufe.Beschreibung, 12, "TextMittel", rand: new Thickness(0, 0, 0, 8)));
            foreach (var l in kurs.Lektionen.Where(x => x.Stufe == stufe.Nr))
            {
                var inhalt = new StackPanel();
                var kopf = new DockPanel();
                var oeffnen = Ui.Knopf("Theorie lesen", null, icon: "\uE8A5");
                DockPanel.SetDock(oeffnen, Dock.Right);
                kopf.Children.Add(oeffnen);
                var titel = new StackPanel();
                titel.Children.Add(Ui.Text($"{l.Nr}. {l.Titel}", 13, "TextHell", FontWeights.SemiBold));
                titel.Children.Add(Ui.Text(l.Kurz, 11.5, "TextGedimmt"));
                kopf.Children.Add(titel);
                inhalt.Children.Add(kopf);
                var theorie = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
                inhalt.Children.Add(theorie);
                var lek = l;
                oeffnen.Click += (_, _) =>
                {
                    if (theorie.Children.Count == 0) TheorieBloecke(theorie, lek.Theorie);
                    theorie.Visibility = theorie.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                };
                SeitenInhalt.Children.Add(Ui.Karte(inhalt, new Thickness(0, 0, 0, 8), new Thickness(14, 10, 14, 10)));
            }
        }
    }

    // ---------------- Begriffe ----------------

    void SeiteBegriffe()
    {
        SeitenKopf("Begriffe", $"{kurs.Begriffe.Count} Linux-Begriffe einfach erklärt – mit Beispiel. Tipp: F1 öffnet diese Seite.", "\uE82D");
        var suche = new TextBox { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(suche, "Begriffe durchsuchen");
        SeitenInhalt.Children.Add(Ui.Text("Suchen", 11.5, "TextMittel", rand: new Thickness(0, 0, 0, 4)));
        SeitenInhalt.Children.Add(suche);
        var kategorien = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        string kat = "Alle";
        var liste = new StackPanel();
        void Fuellen()
        {
            liste.Children.Clear();
            var q = suche.Text.Trim();
            foreach (var b in kurs.Begriffe.Where(b => (kat == "Alle" || b.Kategorie == kat) &&
                         (q.Length == 0 || b.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || b.Erklaerung.Contains(q, StringComparison.OrdinalIgnoreCase))).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
            {
                var sp = new StackPanel();
                var kopf = new WrapPanel();
                kopf.Children.Add(Ui.Text(b.Name, 13.5, "Akzent", FontWeights.SemiBold, new Thickness(0, 0, 10, 0)));
                kopf.Children.Add(new Border { BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1), Padding = new Thickness(6, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(b.Kategorie, 10.5, "TextGedimmt") });
                sp.Children.Add(kopf);
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel"), Margin = new Thickness(0, 4, 0, 0) };
                Ui.InlinesAusMarkdown(t.Inlines, b.Erklaerung);
                sp.Children.Add(t);
                if (!string.IsNullOrEmpty(b.Beispiel))
                {
                    var bsp = new TextBlock { FontFamily = Ui.CodeSchrift, FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
                    Ui.Hervorheben(bsp.Inlines, b.Beispiel);
                    sp.Children.Add(new Border { Background = Ui.B("CodeHintergrund"), Padding = new Thickness(10, 4, 10, 6), Margin = new Thickness(0, 6, 0, 0), Child = bsp });
                }
                liste.Children.Add(Ui.Karte(sp, new Thickness(0, 0, 0, 8), new Thickness(14, 10, 14, 10)));
            }
            if (liste.Children.Count == 0) liste.Children.Add(Ui.Text("Kein Begriff gefunden.", 12.5, "TextGedimmt"));
        }
        foreach (var k in new[] { "Alle" }.Concat(kurs.Begriffe.Select(b => b.Kategorie).Distinct()))
        {
            var rb = new RadioButton { Style = (Style)FindResource("PillenKnopf"), Content = k, GroupName = "BegriffKat", IsChecked = k == "Alle", Margin = new Thickness(0, 0, 6, 4) };
            rb.Checked += (_, _) => { kat = k; Fuellen(); };
            kategorien.Children.Add(rb);
        }
        SeitenInhalt.Children.Add(kategorien);
        SeitenInhalt.Children.Add(liste);
        suche.TextChanged += (_, _) => Fuellen();
        Fuellen();
    }

    // ---------------- Fortschritt ----------------

    void SeiteFortschritt()
    {
        var g = fortschritt.GeloesteAufgaben;
        SeitenKopf("Fortschritt", "So weit bist du gekommen.", "\uE9D2");
        var zahlen = new WrapPanel { Margin = new Thickness(-10, 0, 0, 10) };
        int volleQuiz = kurs.Lektionen.Count(l => l.Quiz.Count > 0 && fortschritt.QuizPunkte.GetValueOrDefault(l.Id) == l.Quiz.Count);
        zahlen.Children.Add(Kennzahl($"{Lernlogik.AbgeschlosseneLektionen(kurs, g)}/{kurs.Lektionen.Count}", "Lektionen fertig"));
        zahlen.Children.Add(Kennzahl($"{Lernlogik.GeloesteUebungen(kurs, g)}/{Lernlogik.AlleUebungen(kurs)}", "Übungen gelöst"));
        zahlen.Children.Add(Kennzahl($"{volleQuiz}/{kurs.Lektionen.Count}", "Quizze perfekt"));
        zahlen.Children.Add(Kennzahl($"{fortschritt.ErledigteFreieAufgaben.Count(id => kurs.FreieAufgaben.Any(a => a.Id == id))}/{kurs.FreieAufgaben.Count}", "Freie Aufgaben"));
        zahlen.Children.Add(Kennzahl($"{kurs.Projekte.Count(p => p.Schritte.All(s => fortschritt.ErledigteProjektschritte.Contains(s.Id)))}/{kurs.Projekte.Count}", "Projekte fertig"));
        zahlen.Children.Add(Kennzahl($"{fortschritt.Befehle}", "Befehle eingegeben"));
        SeitenInhalt.Children.Add(zahlen);
        foreach (var stufe in kurs.Stufen)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text($"Stufe {stufe.Nr}: {stufe.Titel}", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
            foreach (var l in kurs.Lektionen.Where(x => x.Stufe == stufe.Nr))
            {
                int n = Lernlogik.Geloest(l, g);
                var z = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                z.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                z.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
                z.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                var t = Ui.Text($"{l.Nr}. {l.Titel}", 12, n == l.Uebungen.Count ? "Gruen" : "TextMittel");
                t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center;
                z.Children.Add(t);
                var bar = new ProgressBar { Maximum = l.Uebungen.Count, Value = n, Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                Grid.SetColumn(bar, 1); z.Children.Add(bar);
                var q = fortschritt.QuizPunkte.TryGetValue(l.Id, out var qp) ? $" · Quiz {qp}/{l.Quiz.Count}" : "";
                var zt = Ui.Text($"{n}/{l.Uebungen.Count}{q}", 11, "TextGedimmt");
                Grid.SetColumn(zt, 2); z.Children.Add(zt);
                sp.Children.Add(z);
            }
            SeitenInhalt.Children.Add(Ui.Karte(sp));
        }
    }

    // ---------------- Erfolge ----------------

    void SeiteErfolge()
    {
        var erreicht = Erfolge.Erreicht(fortschritt, kurs);
        SeitenKopf("Erfolge", $"{erreicht.Count} von {Erfolge.Alle.Count} erreicht. Erfolge gibt es nur für echten Fortschritt.", "\uE734");
        var raster = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var e in Erfolge.Alle)
        {
            bool ok = erreicht.Contains(e.Id);
            var zeile = new DockPanel();
            var icon = Ui.Icon(ok ? e.Icon : "\uE72E", 22, ok ? "Gelb" : "TextGedimmt");
            icon.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(icon, Dock.Left);
            zeile.Children.Add(icon);
            var t = new StackPanel();
            t.Children.Add(Ui.Text(e.Titel, 13, ok ? "TextHell" : "TextGedimmt", FontWeights.SemiBold));
            t.Children.Add(Ui.Text(e.Beschreibung, 11.5, ok ? "TextMittel" : "TextGedimmt"));
            zeile.Children.Add(t);
            raster.Children.Add(new Border
            {
                Child = zeile, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 10, 10), BorderThickness = new Thickness(1),
                BorderBrush = Ui.B(ok ? "AkzentDunkel" : "Rand"), Background = Ui.B(ok ? "ErfolgFlaeche" : "ErfolgInaktiv"), Opacity = ok ? 1 : 0.75,
            });
        }
        SeitenInhalt.Children.Add(raster);
    }

    // ---------------- Design ----------------

    void SeiteDesign()
    {
        SeitenKopf("Design", "Hintergrund und Akzentfarbe von LinuxLab.", "\uE790");
        var hg = new StackPanel();
        hg.Children.Add(Ui.Text("Hintergrund", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 8)));
        foreach (var (an, titel, text) in new[]
        {
            (true, "Großer Pinguin", "Ein eigener, geometrischer Pinguin in Orange und Eisblau. Er taucht an seinem Platz auf, verblasst sanft und wippt leicht."),
            (false, "Ohne Pinguin", "Kein Motiv. Mit ausgeschaltetem Sternenhimmel bleibt nur der dunkle Grund – ohne Bewegung."),
        })
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(titel, 12.5, "TextHell", FontWeights.SemiBold));
            sp.Children.Add(Ui.Text(text, 11.5, "TextGedimmt"));
            var rb = new RadioButton { Content = sp, GroupName = "HintergrundArt", IsChecked = fortschritt.Hintergrund == an, Margin = new Thickness(0, 0, 0, 8) };
            bool wert = an;
            rb.Checked += (_, _) => HintergrundSetzen(wert, fortschritt.HintergrundStufe, fortschritt.HintergrundTempo);
            hg.Children.Add(rb);
        }
        var sterne = new CheckBox { Margin = new Thickness(0, 2, 0, 4), IsChecked = fortschritt.Sternenhimmel };
        var sterneText = new StackPanel();
        sterneText.Children.Add(Ui.Text("Animierter Hintergrund: Sternenhimmel", 12.5, "TextHell", FontWeights.SemiBold));
        sterneText.Children.Add(Ui.Text("Leise funkelnde Sterne und ab und zu eine Sternschnuppe, hinter dem Pinguin. Nichts fällt oder fließt. Er steht still, wenn das Fenster minimiert oder nicht aktiv ist oder Windows Animationen ausschaltet.", 11.5, "TextGedimmt"));
        sterne.Content = sterneText;
        sterne.Click += (_, _) => SterneSetzen(sterne.IsChecked == true);
        hg.Children.Add(sterne);
        var stufeText = Ui.Text($"Helligkeit: {fortschritt.HintergrundStufe * 100:0} %", 12, "TextMittel", rand: new Thickness(0, 8, 0, 0));
        var stufe = new Slider { Minimum = 0, Maximum = 1, Value = fortschritt.HintergrundStufe, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, SmallChange = 0.05, LargeChange = 0.1 };
        stufe.ValueChanged += (_, e) => { HintergrundSetzen(fortschritt.Hintergrund, Math.Round(e.NewValue, 2), fortschritt.HintergrundTempo); stufeText.Text = $"Helligkeit: {fortschritt.HintergrundStufe * 100:0} %"; };
        var tempoText = Ui.Text($"Geschwindigkeit: {fortschritt.HintergrundTempo:0.0}×", 12, "TextMittel", rand: new Thickness(0, 8, 0, 0));
        var tempo = new Slider { Minimum = 0.2, Maximum = 2, Value = fortschritt.HintergrundTempo, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, SmallChange = 0.1, LargeChange = 0.2 };
        tempo.ValueChanged += (_, e) => { HintergrundSetzen(fortschritt.Hintergrund, fortschritt.HintergrundStufe, Math.Round(e.NewValue, 1)); tempoText.Text = $"Geschwindigkeit: {fortschritt.HintergrundTempo:0.0}×"; };
        hg.Children.Add(stufeText); hg.Children.Add(stufe); hg.Children.Add(tempoText); hg.Children.Add(tempo);
        hg.Children.Add(Ui.Text("Helligkeit und Geschwindigkeit gelten für Pinguin und Sternenhimmel. Der Pinguin bewegt sich nie nach unten. Ab 50 % Helligkeit werden die Flächen etwas durchsichtiger.", 11, "TextGedimmt", rand: new Thickness(0, 6, 0, 0)));
        SeitenInhalt.Children.Add(Ui.Karte(hg));

        var farben = new StackPanel();
        farben.Children.Add(Ui.Text("Akzentfarbe", 13, "TextHell", FontWeights.SemiBold, new Thickness(0, 0, 0, 8)));
        var wahl = new WrapPanel();
        foreach (var (id, name, hex) in new[] { ("linux", "Linux-Orange", "#F28C28"), ("eisblau", "Eisblau", "#8FD3F4"), ("schnee", "Schneeweiß", "#E3ECF2") })
        {
            var sp = new StackPanel { Width = 150 };
            sp.Children.Add(new Border { Height = 22, Background = Ui.Farbe(hex), Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(Ui.Text(name, 12, "TextHell", FontWeights.SemiBold));
            sp.Children.Add(Ui.Text(hex, 10.5, "TextGedimmt"));
            var rb = new RadioButton { Content = sp, GroupName = "Akzent", IsChecked = fortschritt.Design == id, Margin = new Thickness(0, 0, 18, 0) };
            string d = id;
            rb.Checked += (_, _) => { fortschritt.Design = d; Farbdesign.Anwenden(d); Speichern(); };
            wahl.Children.Add(rb);
        }
        farben.Children.Add(wahl);
        farben.Children.Add(Ui.Text("Der Pinguin im Hintergrund bleibt immer orange und eisblau.", 11, "TextGedimmt", rand: new Thickness(0, 8, 0, 0)));
        SeitenInhalt.Children.Add(Ui.Karte(farben));
    }
}
