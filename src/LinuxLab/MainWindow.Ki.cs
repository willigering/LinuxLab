using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using LinuxLab.Engine;

namespace LinuxLab;

public partial class MainWindow
{
    KiMarkierung KiMark;
    static readonly HttpClient KiClient = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Hängt unter ein nicht bestandenes Prüfergebnis den Bereich „KI um Hilfe bitten“:
    /// erst ein Hinweis ohne Lösung; danach die Frage, ob noch ein Hinweis kommen oder die Lösung gezeigt werden soll.
    /// </summary>
    void KiBereichAnhaengen(StackPanel ziel, Pruefergebnis r, Aufgabe aufgabe, string code)
    {
        if (pruefungAktiv || r.Bestanden || r.Lauf?.Ausgang == Ausgang.Abgebrochen) return;

        var bereich = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var leiste = new WrapPanel();
        var meldung = Ui.Text("", 11.5, "TextGedimmt", rand: new Thickness(0, 8, 0, 0));
        var antworten = new StackPanel();
        Button hilfeKnopf = null;
        StackPanel nachfrage = null;
        int stufe = 0;
        var bisher = new System.Text.StringBuilder();
        CheckBox abdunkeln = null;

        async void Fragen(bool mitLoesung)
        {
            hilfeKnopf.IsEnabled = false;
            if (nachfrage != null) { antworten.Children.Remove(nachfrage); nachfrage = null; }
            meldung.Foreground = Ui.B("TextGedimmt");
            meldung.Text = "Die KI denkt nach …";
            if (mitLoesung) KiMark?.Loeschen();
            KiErgebnis ergebnis;
            try
            {
                string ausgabe = r.TatsaechlicheAusgabe ?? r.Lauf?.Ausgabe ?? "";
                string version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
                ergebnis = await KiHilfe.FragenAsync(KiClient,
                    new KiAnfrage(aufgabe.Aufgabentext, code, r.ErwarteteAusgabe ?? "", ausgabe, r.Details, mitLoesung, version, stufe + 1, bisher.ToString()));
            }
            catch (Exception ex)
            {
                Fortschritt.Protokoll(ex, "KI-Hilfe");
                ergebnis = new KiErgebnis(false, "Die KI-Hilfe hat gerade nicht funktioniert.");
            }

            if (!ergebnis.Erfolg)
            {
                meldung.Foreground = Ui.B("Rot");
                meldung.Text = ergebnis.Text;
                if (stufe == 0) hilfeKnopf.IsEnabled = true;
                else NachfrageZeigen();
                return;
            }

            meldung.Text = "";
            antworten.Children.Add(new Border
            {
                Background = Ui.B("CodeHintergrund"), BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 10, 0, 0),
                Child = new StackPanel
                {
                    Children =
                    {
                        Ui.Text(mitLoesung ? "Lösungsvorschlag der KI" : $"Hinweis {stufe + 1} von der KI", 11.5, "Akzent", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)),
                        new TextBlock { Text = ergebnis.Text, FontFamily = Ui.UiSchrift, FontSize = 12, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap },
                    },
                },
            });
            if (!mitLoesung)
            {
                MarkierungZeigen(ergebnis.Zeilen);
                stufe++;
                bisher.Append(stufe).Append(": ").AppendLine(ergebnis.Text);
                if (stufe < 5) NachfrageZeigen();
                else AngebotNurLoesung();
            }
        }

        void MarkierungZeigen(IReadOnlyList<int> zeilen)
        {
            if (KiMark == null) return;
            if (zeilen == null || zeilen.Count == 0 || Editor.Text != code) { KiMark.Loeschen(); return; }
            KiMark.Setzen(zeilen);
            if (abdunkeln == null)
            {
                abdunkeln = new CheckBox
                {
                    Content = "Übrige Zeilen abdunkeln", Foreground = Ui.B("TextGedimmt"), FontSize = 11.5,
                    Margin = new Thickness(0, 8, 0, 0), IsChecked = KiMark.Abdunkeln,
                };
                abdunkeln.Checked += (_, _) => KiMark.Abdunkeln = true;
                abdunkeln.Unchecked += (_, _) => KiMark.Abdunkeln = false;
                bereich.Children.Insert(bereich.Children.IndexOf(antworten), abdunkeln);
            }
        }

        void NachfrageZeigen()
        {
            var weiterer = Ui.Knopf("Noch ein Hinweis", (_, _) => Fragen(false), false, "");
            var loesung = Ui.Knopf("Lösung zeigen", (_, _) => Fragen(true), false, "");
            loesung.Margin = new Thickness(8, 0, 0, 0);
            nachfrage = new StackPanel
            {
                Margin = new Thickness(0, 10, 0, 0),
                Children =
                {
                    Ui.Text("Brauchst du noch einen Hinweis, oder soll ich die Lösung zeigen?", 12, "TextHell"),
                    new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { weiterer, loesung } },
                },
            };
            antworten.Children.Add(nachfrage);
        }

        void AngebotNurLoesung()
        {
            var loesung = Ui.Knopf("Lösung zeigen", (_, _) => Fragen(true), false, "");
            nachfrage = new StackPanel
            {
                Margin = new Thickness(0, 10, 0, 0),
                Children =
                {
                    Ui.Text("Das waren genug Hinweise. Soll ich die Lösung zeigen?", 12, "TextHell"),
                    new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { loesung } },
                },
            };
            antworten.Children.Add(nachfrage);
        }

        hilfeKnopf = Ui.Knopf("KI um Hilfe bitten", (_, _) => Fragen(false), false, "");
        leiste.Children.Add(hilfeKnopf);
        bereich.Children.Add(leiste);
        bereich.Children.Add(Ui.Text("Aufgabe, dein Code und die Ausgabe werden zur Auswertung an eine KI (OpenAI) gesendet. Der Inhalt der Datenbank wird nicht mitgesendet.", 10.5, "TextGedimmt", rand: new Thickness(0, 6, 0, 0)));
        bereich.Children.Add(meldung);
        bereich.Children.Add(antworten);
        ziel.Children.Add(bereich);
    }

    /// <summary>
    /// „Aufgabe erklären“: Die KI erklärt die Aufgabenstellung in einfachen Worten (ohne Lösung); danach kann man nachfragen.
    /// </summary>
    void KiErklaerBereichAnhaengen(StackPanel ziel, Aufgabe aufgabe)
    {
        if (pruefungAktiv) return;
        var bereich = new StackPanel { Margin = new Thickness(0, 4, 0, 14) };
        var antworten = new StackPanel();
        var meldung = Ui.Text("", 11.5, "TextGedimmt", rand: new Thickness(0, 6, 0, 0));
        var verlauf = new System.Text.StringBuilder();
        StackPanel frageZeile = null;
        Button erklaerKnopf = null;
        bool laeuft = false;

        void Karte(string titel, string text)
        {
            antworten.Children.Add(new Border
            {
                Background = Ui.B("CodeHintergrund"), BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 8, 0, 0),
                Child = new StackPanel
                {
                    Children =
                    {
                        Ui.Text(titel, 11.5, "Akzent", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)),
                        new TextBlock { Text = text, FontFamily = Ui.UiSchrift, FontSize = 12, Foreground = Ui.B("TextHell"), TextWrapping = TextWrapping.Wrap },
                    },
                },
            });
        }

        async Task Senden(string frage)
        {
            if (laeuft) return;
            laeuft = true;
            erklaerKnopf.IsEnabled = false;
            if (frageZeile != null) frageZeile.IsEnabled = false;
            meldung.Foreground = Ui.B("TextGedimmt");
            meldung.Text = "Die KI denkt nach …";
            KiErgebnis ergebnis;
            try
            {
                string version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
                ergebnis = await KiHilfe.FragenAsync(KiClient,
                    new KiAnfrage(aufgabe.Aufgabentext, Editor.Text, "", "", "", false, version, 1, verlauf.ToString(),
                        frage == null ? "explain" : "ask", frage ?? ""));
            }
            catch (Exception ex)
            {
                Fortschritt.Protokoll(ex, "KI-Erklärung");
                ergebnis = new KiErgebnis(false, "Die KI-Hilfe hat gerade nicht funktioniert.");
            }
            laeuft = false;
            if (frageZeile != null) frageZeile.IsEnabled = true;
            if (!ergebnis.Erfolg)
            {
                meldung.Foreground = Ui.B("Rot");
                meldung.Text = ergebnis.Text;
                erklaerKnopf.IsEnabled = frageZeile == null;
                return;
            }
            meldung.Text = "";
            if (frage != null) Karte("Deine Frage: " + frage, ergebnis.Text);
            else Karte("Erklärung der Aufgabe", ergebnis.Text);
            if (frage != null) verlauf.Append("Frage: ").AppendLine(frage);
            verlauf.Append("Antwort: ").AppendLine(ergebnis.Text);
            if (frageZeile == null) FrageZeileZeigen();
        }

        void FrageZeileZeigen()
        {
            var eingabe = new TextBox { MaxLength = 400, FontSize = 12.5, Padding = new Thickness(8, 5, 8, 5), MinWidth = 280 };
            var frageKnopf = Ui.Knopf("Nachfragen", (_, _) => Abschicken(), false, "");
            frageKnopf.Margin = new Thickness(8, 0, 0, 0);
            void Abschicken()
            {
                string f = eingabe.Text.Trim();
                if (f.Length == 0) return;
                eingabe.Text = "";
                _ = Senden(f);
            }
            eingabe.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Abschicken(); } };
            var zeile = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(frageKnopf, Dock.Right);
            zeile.Children.Add(frageKnopf);
            zeile.Children.Add(eingabe);
            frageZeile = new StackPanel
            {
                Margin = new Thickness(0, 10, 0, 0),
                Children = { Ui.Text("Noch etwas unklar? Frag die KI direkt:", 11.5, "TextGedimmt", rand: new Thickness(0, 0, 0, 4)), zeile },
            };
            bereich.Children.Add(frageZeile);
        }

        erklaerKnopf = Ui.Knopf("Aufgabe erklären (KI)", async (_, _) => await Senden(null), false, "");
        bereich.Children.Add(erklaerKnopf);
        bereich.Children.Add(Ui.Text("Aufgabentext und dein Code werden zur Auswertung an eine KI (OpenAI) gesendet.", 10.5, "TextGedimmt", rand: new Thickness(0, 6, 0, 0)));
        bereich.Children.Add(meldung);
        bereich.Children.Add(antworten);
        ziel.Children.Add(bereich);
    }
}
