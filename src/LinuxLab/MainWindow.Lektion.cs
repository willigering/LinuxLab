using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LinuxLab.Engine.Kurs;

namespace LinuxLab;

/// <summary>Eine Lektion: Kopf (Brotkrumen, Titel, Stufe), Reiter Theorie / Übung (n/8) / Quiz, „Nächste Lektion“.</summary>
public partial class MainWindow
{
    int lektionIndex;
    int uebungIndex;
    string lektionReiter = "theorie";
    UebungsAnsicht lektionsUebung;

    void LektionZeigen(int idx, string reiter)
    {
        lektionIndex = idx;
        lektionReiter = reiter;
        var l = kurs.Lektionen[idx];
        var stufe = kurs.Stufen.FirstOrDefault(s => s.Nr == l.Stufe);
        var g = fortschritt.GeloesteAufgaben;
        int n = Lernlogik.Geloest(l, g);

        var raster = new Grid();
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition());

        var kopf = new StackPanel { Margin = new Thickness(22, 16, 22, 0) };
        kopf.Children.Add(Ui.Text($"Lernpfad  ›  Stufe {l.Stufe}: {stufe?.Titel}  ›  Lektion {l.Nr}", 11, "TextGedimmt"));
        var titelZeile = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        titelZeile.Children.Add(Ui.Text(l.Titel, 21, "TextHell", FontWeights.Bold, new Thickness(0, 0, 12, 0)));
        titelZeile.Children.Add(new Border
        {
            Background = Ui.B("AkzentHintergrund"), BorderBrush = Ui.B("AkzentDunkel"), BorderThickness = new Thickness(1), Padding = new Thickness(10, 2, 10, 3), VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text($"Stufe {l.Stufe}", 11, "Akzent", FontWeights.SemiBold),
        });
        kopf.Children.Add(titelZeile);
        raster.Children.Add(kopf);

        // Reiter + Navigation
        var reiterZeile = new DockPanel { Margin = new Thickness(22, 10, 22, 0) };
        var rechts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (idx > 0)
        {
            var zurueck = Ui.Knopf("Vorherige", (_, _) => LektionOeffnen(idx - 1), icon: "\uE76B");
            rechts.Children.Add(zurueck);
        }
        if (idx < kurs.Lektionen.Count - 1 && (Lernlogik.WeiterSichtbar(l, g) || fortschritt.AllesFreigeschaltet))
        {
            bool gruen = Lernlogik.WeiterGruen(l, g);
            var weiter = Ui.Knopf("Nächste Lektion", (_, _) => LektionOeffnen(idx + 1, "theorie"), akzent: true, icon: "\uE76C");
            if (gruen) { weiter.Background = Ui.B("Gruen"); weiter.BorderBrush = Ui.B("Gruen"); }
            weiter.ToolTip = gruen ? "Alle 8 Übungen gelöst – weiter geht's!" : $"{n} von {l.Uebungen.Count} gelöst. Du kannst schon weiter, bei 8/8 wird der Knopf grün.";
            weiter.Margin = new Thickness(0);
            rechts.Children.Add(weiter);
        }
        DockPanel.SetDock(rechts, Dock.Right);
        reiterZeile.Children.Add(rechts);
        var reiterLeiste = new StackPanel { Orientation = Orientation.Horizontal };
        reiterLeiste.Children.Add(Reiter("\uE8A5", "Theorie", "theorie", idx));
        reiterLeiste.Children.Add(Reiter("\uE756", $"Übung ({n}/{l.Uebungen.Count})", "uebung", idx));
        string quiz = fortschritt.QuizPunkte.TryGetValue(l.Id, out var qp) ? $"Quiz ({qp}/{l.Quiz.Count})" : "Quiz";
        reiterLeiste.Children.Add(Reiter("\uE9CE", quiz, "quiz", idx));
        reiterZeile.Children.Add(reiterLeiste);
        Grid.SetRow(reiterZeile, 1);
        raster.Children.Add(reiterZeile);
        var linie = new Border { Height = 1, Background = Ui.B("Rand"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 0) };
        Grid.SetRow(linie, 1);
        raster.Children.Add(linie);

        UIElement inhalt = reiter switch
        {
            "uebung" => UebungsBereich(l),
            "quiz" => QuizBereich(l),
            _ => TheorieBereich(l),
        };
        Grid.SetRow(inhalt, 2);
        raster.Children.Add(inhalt);
        InhaltHost.Content = raster;
        LernpfadAufbauen();
        if (reiter == "theorie" && fortschritt.GeleseneLektionen.Add(l.Id)) Speichern();
    }

    RadioButton Reiter(string icon, string text, string id, int idx)
    {
        var inhalt = new StackPanel { Orientation = Orientation.Horizontal };
        var i = new TextBlock { Text = icon, FontFamily = Ui.Icons, Margin = new Thickness(0, 2, 6, 0) };
        var t = new TextBlock { Text = text };
        inhalt.Children.Add(i); inhalt.Children.Add(t);
        var r = new RadioButton
        {
            Style = (Style)FindResource("ReiterKnopf"), FontSize = 12, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 2, 0),
            GroupName = "LektionReiter" + idx, IsChecked = lektionReiter == id, Content = inhalt,
        };
        i.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = r });
        t.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = r });
        r.Checked += (_, _) => { if (lektionReiter != id) LektionZeigen(idx, id); };
        return r;
    }

    // ---------------- Theorie ----------------

    UIElement TheorieBereich(Lektion l)
    {
        var sp = new StackPanel { Margin = new Thickness(26, 18, 26, 24), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(Ui.Text(l.Kurz, 13, "TextMittel", rand: new Thickness(0, 0, 0, 14)));
        TheorieBloecke(sp, l.Theorie);
        var los = Ui.Knopf("Zu den Übungen", (_, _) => LektionZeigen(lektionIndex, "uebung"), akzent: true, icon: "\uE756");
        los.HorizontalAlignment = HorizontalAlignment.Left;
        los.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(los);
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    internal static void TheorieBloecke(Panel sp, IEnumerable<TheorieBlock> bloecke)
    {
        foreach (var b in bloecke)
        {
            if (!string.IsNullOrEmpty(b.Ueberschrift)) sp.Children.Add(Ui.Text(b.Ueberschrift, 15.5, "Akzent", FontWeights.SemiBold, new Thickness(0, 10, 0, 6)));
            if (!string.IsNullOrEmpty(b.Absatz))
            {
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ui.B("TextMittel"), LineHeight = 20, Margin = new Thickness(0, 0, 0, 10) };
                Ui.InlinesAusMarkdown(t.Inlines, b.Absatz);
                sp.Children.Add(t);
            }
            if (b.Liste is { Count: > 0 })
            {
                foreach (var punkt in b.Liste)
                {
                    var zeile = new DockPanel { Margin = new Thickness(6, 0, 0, 5) };
                    var p = Ui.Text("•", 13, "Akzent", rand: new Thickness(0, 0, 10, 0));
                    DockPanel.SetDock(p, Dock.Left);
                    zeile.Children.Add(p);
                    var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel"), LineHeight = 19 };
                    Ui.InlinesAusMarkdown(t.Inlines, punkt);
                    zeile.Children.Add(t);
                    sp.Children.Add(zeile);
                }
                sp.Children.Add(new Border { Height = 6 });
            }
            if (!string.IsNullOrEmpty(b.Code)) sp.Children.Add(Ui.CodeKarte(b.Code, "Terminal"));
            if (!string.IsNullOrEmpty(b.Tipp)) sp.Children.Add(Ui.Hinweis("Tipp", b.Tipp, "Akzent", "\uE82F"));
        }
    }

    // ---------------- Übungen ----------------

    UIElement UebungsBereich(Lektion l)
    {
        var g = fortschritt.GeloesteAufgaben;
        uebungIndex = Math.Clamp(uebungIndex, 0, l.Uebungen.Count - 1);
        var raster = new Grid();
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition());
        var chips = new WrapPanel { Margin = new Thickness(22, 10, 22, 8) };
        for (int i = 0; i < l.Uebungen.Count; i++)
        {
            int j = i;
            bool ok = g.Contains(l.Uebungen[i].Id), akt = i == uebungIndex;
            var t = Ui.Text((ok ? "✓ " : "") + $"Aufgabe {i + 1}", 11, akt ? "AkzentText" : ok ? "Gruen" : "TextMittel");
            var chip = new Border
            {
                Child = t, Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 5, 4), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                BorderBrush = Ui.B(akt ? "Akzent" : ok ? "Gruen" : "Rand"), Background = akt ? Ui.B("Akzent") : ok ? Ui.Farbe("#144CC27A") : Brushes.Transparent,
                ToolTip = l.Uebungen[i].Titel,
            };
            chip.MouseLeftButtonUp += (_, _) => { uebungIndex = j; LektionZeigen(lektionIndex, "uebung"); };
            chips.Children.Add(chip);
        }
        raster.Children.Add(chips);

        if (lektionsUebung == null)
        {
            lektionsUebung = new UebungsAnsicht(fortschritt);
            lektionsUebung.Terminal.Schriftgroesse = fortschritt.Schriftgroesse;
            lektionsUebung.Geloest += u =>
            {
                bool neu = !fortschritt.GeloesteAufgaben.Contains(u.Id);
                UebungGeloest(u);
                if (!neu) return;
                var lek = kurs.Lektionen[lektionIndex];
                int n = Lernlogik.Geloest(lek, fortschritt.GeloesteAufgaben);
                if (n == lek.Uebungen.Count) Toast("Lektion geschafft!", "Alle 8 Übungen gelöst – „Nächste Lektion“ ist jetzt grün.", "\uE73E", "Gruen");
                else if (n == Lernlogik.FreigabeAb) Toast("Nächste Lektion frei", "Fünf Übungen gelöst – du kannst weitergehen oder hier alle acht schaffen.", "\uE76C", "Akzent");
                // Kopf (Zähler, Chips, Weiter-Knopf) aktualisieren, die Übung bleibt sichtbar
                Dispatcher.BeginInvoke(() => { if (seite == "uebungen" && lektionReiter == "uebung") ChipsUndKopfErneuern(); });
            };
        }
        var u = l.Uebungen[uebungIndex];
        if (lektionsUebung.Parent is Panel alt) alt.Children.Remove(lektionsUebung);
        Grid.SetRow(lektionsUebung, 1);
        raster.Children.Add(lektionsUebung);
        int naechsteUebung = uebungIndex + 1;
        lektionsUebung.Weiter = naechsteUebung < l.Uebungen.Count ? () => { uebungIndex = naechsteUebung; LektionZeigen(lektionIndex, "uebung"); } : null;
        if (lektionsUebung.Aktuell != u)
            lektionsUebung.Zeigen(u, $"Aufgabe {uebungIndex + 1}: {u.Titel}", g.Contains(u.Id));
        return raster;
    }

    /// <summary>Nach dem Lösen: Kopf und Chips neu, ohne das Terminal der Übung zurückzusetzen.</summary>
    void ChipsUndKopfErneuern() => LektionZeigen(lektionIndex, "uebung");

    // ---------------- Quiz ----------------

    UIElement QuizBereich(Lektion l)
    {
        var sp = new StackPanel { Margin = new Thickness(26, 18, 26, 24), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(Ui.Text($"{l.Quiz.Count} Fragen zu „{l.Titel}“. Wähle je eine Antwort und klick auf „Auswerten“.", 12.5, "TextMittel", rand: new Thickness(0, 0, 0, 14)));
        var auswahl = new int[l.Quiz.Count];
        Array.Fill(auswahl, -1);
        var erklaerungen = new List<StackPanel>();
        var knoepfe = new List<List<RadioButton>>();
        for (int q = 0; q < l.Quiz.Count; q++)
        {
            int qi = q;
            var frage = l.Quiz[q];
            var karte = new StackPanel();
            var ft = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("TextHell"), Margin = new Thickness(0, 0, 0, 8) };
            Ui.InlinesAusMarkdown(ft.Inlines, $"{q + 1}. {frage.Frage}");
            karte.Children.Add(ft);
            var liste = new List<RadioButton>();
            for (int a = 0; a < frage.Antworten.Count; a++)
            {
                int ai = a;
                var at = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.B("TextMittel") };
                Ui.InlinesAusMarkdown(at.Inlines, frage.Antworten[a]);
                var rb = new RadioButton { Content = at, GroupName = $"quiz{l.Id}-{q}", Margin = new Thickness(4, 2, 0, 4) };
                rb.Checked += (_, _) => auswahl[qi] = ai;
                liste.Add(rb);
                karte.Children.Add(rb);
            }
            knoepfe.Add(liste);
            var erk = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
            erklaerungen.Add(erk);
            karte.Children.Add(erk);
            sp.Children.Add(Ui.Karte(karte));
        }
        var ergebnis = Ui.Text("", 13, "TextHell", FontWeights.SemiBold, new Thickness(12, 0, 0, 0));
        var genieHalter = new StackPanel();
        ergebnis.VerticalAlignment = VerticalAlignment.Center;
        var auswerten = Ui.Knopf("Auswerten", (_, _) =>
        {
            int richtig = 0;
            for (int q = 0; q < l.Quiz.Count; q++)
            {
                var f = l.Quiz[q];
                bool ok = auswahl[q] == f.Richtig;
                if (ok) richtig++;
                var e = erklaerungen[q];
                e.Children.Clear();
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.B(ok ? "Gruen" : "Rot") };
                Ui.InlinesAusMarkdown(t.Inlines, (ok ? "✓ Richtig. " : auswahl[q] < 0 ? "Noch nicht beantwortet. " : "✗ Leider falsch. ") + f.Erklaerung);
                e.Children.Add(t);
                e.Visibility = Visibility.Visible;
                for (int a = 0; a < knoepfe[q].Count; a++)
                    if (a == f.Richtig && auswahl[q] >= 0) ((TextBlock)knoepfe[q][a].Content).Foreground = Ui.B("Gruen");
            }
            ergebnis.Text = $"{richtig} von {l.Quiz.Count} richtig" + (richtig == l.Quiz.Count ? " – perfekt!" : "");
            ergebnis.Foreground = Ui.B(richtig == l.Quiz.Count ? "Gruen" : "TextHell");
            // Serie richtiger Prüfungen in Folge: ein Quiz mit offenen Fragen zählt noch nicht als Antwort.
            genieHalter.Children.Clear();
            if (!auswahl.Contains(-1) && UebungsAnsicht.Genie.Melde(richtig == l.Quiz.Count))
                genieHalter.Children.Add(UebungsAnsicht.GenieKasten());
            if (richtig > fortschritt.QuizPunkte.GetValueOrDefault(l.Id, -1))
            {
                fortschritt.QuizPunkte[l.Id] = richtig;
                Speichern();
                PruefeErfolge();
            }
        }, akzent: true, icon: "\uE73E");
        var zeile = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        zeile.Children.Add(auswerten);
        zeile.Children.Add(Ui.Knopf("Antworten zurücksetzen", (_, _) => LektionZeigen(lektionIndex, "quiz")));
        zeile.Children.Add(ergebnis);
        sp.Children.Add(zeile);
        sp.Children.Add(genieHalter);
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
