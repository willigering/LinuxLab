using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using LinuxLab.Engine.Simulation;
using GeringDigital.Chiquita;

namespace LinuxLab;

/// <summary>
/// Terminal im Look der Labs: Kopfzeile, Ausgabe, Eingabezeile mit Prompt (user@linuxlab:~$), Verlauf (↑/↓),
/// Tab-Vervollständigung, Strg+L (leeren), Strg+C (abbrechen) und ein nano-ähnlicher Editor als Ebene.
/// Alles läuft in der Simulation – am echten System passiert nichts.
/// </summary>
public sealed class TerminalAnsicht : Border
{
    const int MaxBloecke = 1500;
    Terminal terminal;
    readonly StackPanel ausgabe = new();
    readonly ScrollViewer scroller;
    readonly TextBlock prompt = new();
    readonly TextBox eingabe;
    readonly Grid editorEbene = new() { Visibility = Visibility.Collapsed };
    readonly TextBox editorText;
    readonly TextBlock editorTitel = new();
    readonly TextBlock kopfText = new();
    string editorStart = "";
    int verlaufPos = -1;
    string entwurf = "";

    /// <summary>Nach jeder Eingabe (auch Editor-Speichern): Eingabe und Antwort.</summary>
    public event Action<string, TerminalAntwort> Ausgefuehrt;

    public Terminal Terminal => terminal;
    public double Schriftgroesse { get => eingabe.FontSize; set { eingabe.FontSize = value; prompt.FontSize = value; ausgabe.SetValue(TextElement.FontSizeProperty, value); editorText.FontSize = value; } }

    public TerminalAntwort LetzteAntwort { get; private set; }

    public TerminalAnsicht(string titel = "Terminal – simulierte Bash")
    {
        Background = Ui.B("AusgabeFlaeche");
        BorderBrush = Ui.B("Rand");
        BorderThickness = new Thickness(1);
        var raster = new Grid();
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raster.RowDefinitions.Add(new RowDefinition());

        // Kopfzeile: ■ □ □ Terminal – simulierte Bash
        var kopf = new Border { Background = Ui.B("KarteHell"), BorderBrush = Ui.B("Rand"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(10, 7, 10, 7) };
        var kopfZeile = new DockPanel();
        var punkte = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        punkte.Children.Add(new Border { Width = 8, Height = 8, Background = Ui.B("Akzent"), Margin = new Thickness(0, 0, 4, 0) });
        punkte.Children.Add(new Border { Width = 8, Height = 8, BorderBrush = Ui.B("RandHell"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0) });
        punkte.Children.Add(new Border { Width = 8, Height = 8, BorderBrush = Ui.B("RandHell"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 10, 0) });
        kopfZeile.Children.Add(punkte);
        kopfText.Text = titel; kopfText.FontSize = 11.5; kopfText.Foreground = Ui.B("TextMittel"); kopfText.VerticalAlignment = VerticalAlignment.Center;
        var tasten = Ui.Text("↑↓ Verlauf · Tab ergänzt · Strg+L leert", 10.5, "TextGedimmt");
        tasten.VerticalAlignment = VerticalAlignment.Center; tasten.TextTrimming = TextTrimming.None;
        DockPanel.SetDock(tasten, Dock.Right);
        kopfZeile.Children.Add(tasten);
        kopfZeile.Children.Add(kopfText);
        kopf.Child = kopfZeile;
        // Bei schmalem Terminal fällt der Tastenhinweis weg, statt den Titel abzuschneiden.
        kopf.SizeChanged += (_, _) => tasten.Visibility = kopf.ActualWidth < 540 ? Visibility.Collapsed : Visibility.Visible;
        raster.Children.Add(kopf);

        var inhalt = new StackPanel { Margin = new Thickness(12, 10, 12, 12) };
        inhalt.Children.Add(ausgabe);
        var zeile = new DockPanel();
        prompt.FontFamily = Ui.CodeSchrift; prompt.FontSize = 13.5; prompt.VerticalAlignment = VerticalAlignment.Top; prompt.Margin = new Thickness(0, 1, 0, 0);
        DockPanel.SetDock(prompt, Dock.Left);
        zeile.Children.Add(prompt);
        eingabe = new TextBox
        {
            FontFamily = Ui.CodeSchrift, FontSize = 13.5, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Ui.B("AusgabeText"), CaretBrush = Ui.B("Akzent"), Padding = new Thickness(0), Margin = new Thickness(0),
            TextWrapping = TextWrapping.Wrap, AcceptsTab = false,
        };
        AutomationPropertiesSetzen(eingabe, "Terminal-Eingabe");
        eingabe.PreviewKeyDown += Taste;
        zeile.Children.Add(eingabe);
        inhalt.Children.Add(zeile);
        scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = inhalt, Focusable = false };
        scroller.PreviewMouseLeftButtonUp += (_, _) => { if (editorEbene.Visibility != Visibility.Visible) eingabe.Focus(); };
        Grid.SetRow(scroller, 1);
        raster.Children.Add(scroller);

        // Editor-Ebene (nano)
        Grid.SetRow(editorEbene, 1);
        editorEbene.Background = Ui.B("AusgabeFlaeche");
        editorEbene.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editorEbene.RowDefinitions.Add(new RowDefinition());
        editorEbene.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var edKopf = new Border { Background = Ui.B("Zweitfarbe"), Padding = new Thickness(10, 3, 10, 3) };
        editorTitel.FontFamily = Ui.CodeSchrift; editorTitel.FontSize = 12; editorTitel.Foreground = Ui.B("AkzentText");
        edKopf.Child = editorTitel;
        editorEbene.Children.Add(edKopf);
        editorText = new TextBox
        {
            FontFamily = Ui.CodeSchrift, FontSize = 13.5, AcceptsReturn = true, AcceptsTab = true, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Foreground = Ui.B("AusgabeText"), CaretBrush = Ui.B("Akzent"), Padding = new Thickness(12, 8, 12, 8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap,
        };
        AutomationPropertiesSetzen(editorText, "Editor");
        editorText.PreviewKeyDown += EditorTaste;
        Grid.SetRow(editorText, 1);
        editorEbene.Children.Add(editorText);
        var fuss = new WrapPanel { Margin = new Thickness(8, 6, 8, 8) };
        var speichern = Ui.Knopf("Speichern und schließen (Strg+O)", (_, _) => EditorSpeichern(), akzent: true);
        speichern.Margin = new Thickness(0, 0, 8, 0);
        var verwerfen = Ui.Knopf("Ohne Speichern schließen (Strg+X)", (_, _) => _ = EditorSchliessen());
        fuss.Children.Add(speichern); fuss.Children.Add(verwerfen);
        Grid.SetRow(fuss, 2);
        editorEbene.Children.Add(fuss);
        raster.Children.Add(editorEbene);

        Child = raster;
        // Cheatcode „chiquita“: Code-Chat mit dem Terminalinhalt.
        ChiquitaChat.Anbinden(this, () => new ChiquitaKontext("LinuxLab",
            editorEbene.Visibility == Visibility.Visible ? editorText.Text : "",
            AusgabeAlsText(),
            "Simulierte Bash. " + kopfText.Text + (terminal == null ? "" : "\nPrompt: " + terminal.Prompt)));
        var menue = new ContextMenu();
        var kopieren = new MenuItem { Header = "Ausgabe kopieren" };
        kopieren.Click += (_, _) => { try { Clipboard.SetText(AusgabeAlsText()); } catch { } };
        var leeren = new MenuItem { Header = "Leeren (Strg+L)" };
        leeren.Click += (_, _) => ausgabe.Children.Clear();
        menue.Items.Add(kopieren); menue.Items.Add(leeren);
        scroller.ContextMenu = menue;
    }

    static void AutomationPropertiesSetzen(DependencyObject o, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(o, name);

    public void Kopf(string text) => kopfText.Text = text;

    /// <summary>Neues Terminal anzeigen (z. B. neue Übung oder Zurücksetzen).</summary>
    public void Anzeigen(Terminal t, string begruessung = null)
    {
        terminal = t;
        ausgabe.Children.Clear();
        editorEbene.Visibility = Visibility.Collapsed;
        verlaufPos = -1;
        if (!string.IsNullOrEmpty(begruessung)) Block(begruessung, "TextGedimmt");
        PromptSetzen(t.Prompt);
    }

    public new void Focus() { if (editorEbene.Visibility == Visibility.Visible) editorText.Focus(); else eingabe.Focus(); }

    public string AusgabeAlsText() => string.Join("", ausgabe.Children.OfType<TextBlock>().Select(b => new TextRange(b.ContentStart, b.ContentEnd).Text + (b.Tag as string == "z" ? "\n" : "")));

    void PromptSetzen(string p)
    {
        prompt.Inlines.Clear();
        foreach (var r in PromptTeile(p)) prompt.Inlines.Add(r);
    }

    static readonly Regex PromptMuster = new(@"^([^@\s]+@[^:\s]+)(:)(.*?)([#$]) $", RegexOptions.Compiled);

    static IEnumerable<Run> PromptTeile(string p)
    {
        var m = PromptMuster.Match(p ?? "");
        if (!m.Success) { yield return new Run(p) { Foreground = Ui.B("TextMittel") }; yield break; }
        yield return new Run(m.Groups[1].Value) { Foreground = Ui.B("TerminalPrompt"), FontWeight = FontWeights.SemiBold };
        yield return new Run(":") { Foreground = Ui.B("AusgabeText") };
        yield return new Run(m.Groups[3].Value) { Foreground = Ui.B("TerminalPfad"), FontWeight = FontWeights.SemiBold };
        yield return new Run(m.Groups[4].Value + " ") { Foreground = Ui.B("AusgabeText") };
    }

    TextBlock Block(string text, string farbe = "AusgabeText")
    {
        var b = new TextBlock { FontFamily = Ui.CodeSchrift, TextWrapping = TextWrapping.Wrap, Foreground = Ui.B(farbe) };
        b.Text = text.EndsWith('\n') ? text[..^1] : text;
        b.Tag = "z";
        ausgabe.Children.Add(b);
        while (ausgabe.Children.Count > MaxBloecke) ausgabe.Children.RemoveAt(0);
        return b;
    }

    void Taste(object sender, KeyEventArgs e)
    {
        if (terminal == null) return;
        bool strg = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Enter when (Keyboard.Modifiers & ModifierKeys.Shift) == 0:
                e.Handled = true; Ausfuehren(eingabe.Text); break;
            case Key.Up:
                e.Handled = true; Verlauf(-1); break;
            case Key.Down:
                e.Handled = true; Verlauf(+1); break;
            case Key.Tab:
                e.Handled = true; Ergaenzen(); break;
            case Key.L when strg:
                e.Handled = true; ausgabe.Children.Clear(); break;
            case Key.C when strg && eingabe.SelectionLength == 0:
                e.Handled = true;
                var z = new TextBlock { FontFamily = Ui.CodeSchrift, TextWrapping = TextWrapping.Wrap, Tag = "z" };
                foreach (var r in PromptTeile(terminal.Prompt)) z.Inlines.Add(r);
                z.Inlines.Add(new Run(eingabe.Text + "^C") { Foreground = Ui.B("AusgabeText") });
                ausgabe.Children.Add(z);
                eingabe.Clear();
                terminal.Abbrechen();
                PromptSetzen(terminal.Prompt);
                break;
        }
    }

    /// <summary>Führt eine Eingabe aus, als hätte man sie getippt (auch für Beispielsitzungen und Tests).</summary>
    public TerminalAntwort Ausfuehren(string text)
    {
        if (terminal == null) return null;
        var zeile = new TextBlock { FontFamily = Ui.CodeSchrift, TextWrapping = TextWrapping.Wrap, Tag = "z" };
        foreach (var r in PromptTeile(terminal.Prompt)) zeile.Inlines.Add(r);
        zeile.Inlines.Add(new Run(text) { Foreground = Ui.B("AusgabeText") });
        ausgabe.Children.Add(zeile);
        eingabe.Clear();
        verlaufPos = -1;
        TerminalAntwort a;
        try { a = terminal.Eingeben(text); }
        catch (Exception ex)
        {
            Fortschritt.Protokoll(ex, "Terminal: " + text);
            a = new TerminalAntwort { Stuecke = { ("LinuxLab: Dieser Befehl konnte nicht ausgeführt werden.\n", true) }, Prompt = terminal.Prompt, Status = 1 };
        }
        AntwortZeigen(a);
        if (a.Editor != null) EditorOeffnen(a.Editor);
        LetzteAntwort = a;
        Ausgefuehrt?.Invoke(text, a);
        return a;
    }

    void AntwortZeigen(TerminalAntwort a)
    {
        if (a.Leeren) ausgabe.Children.Clear();
        foreach (var (text, fehler) in a.Stuecke)
            if (text.Length > 0) Block(text, fehler ? "TerminalFehler" : "AusgabeText");
        PromptSetzen(a.Fortsetzung ? "> " : terminal.Prompt);
        Dispatcher.BeginInvoke(() => scroller.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Background);
    }

    void Verlauf(int richtung)
    {
        var h = terminal.Basis.Historie;
        if (h.Count == 0) return;
        if (verlaufPos == -1) { if (richtung > 0) return; entwurf = eingabe.Text; verlaufPos = h.Count; }
        verlaufPos = Math.Clamp(verlaufPos + richtung, 0, h.Count);
        eingabe.Text = verlaufPos == h.Count ? entwurf : h[verlaufPos];
        if (verlaufPos == h.Count) verlaufPos = -1;
        eingabe.CaretIndex = eingabe.Text.Length;
    }

    /// <summary>Tab: ergänzt Befehle (erstes Wort) oder Pfade im aktuellen Verzeichnis.</summary>
    void Ergaenzen()
    {
        string text = eingabe.Text[..eingabe.CaretIndex];
        int start = Math.Max(text.LastIndexOf(' '), Math.Max(text.LastIndexOf('|'), text.LastIndexOf(';'))) + 1;
        string wort = text[start..];
        bool befehl = text[..start].Trim().Length == 0 || Regex.IsMatch(text[..start], @"(\||;|&&|sudo)\s*$");
        var sh = terminal.Aktuell;
        List<string> kandidaten;
        string basis = "";
        if (befehl && !wort.Contains('/'))
        {
            kandidaten = Shell.Programme.Keys.Concat(Shell.Eingebaut.Keys).Where(k => k.StartsWith(wort, StringComparison.Ordinal)).Distinct().OrderBy(k => k).Select(k => k + " ").ToList();
        }
        else
        {
            int schnitt = wort.LastIndexOf('/');
            basis = schnitt >= 0 ? wort[..(schnitt + 1)] : "";
            string rest = schnitt >= 0 ? wort[(schnitt + 1)..] : wort;
            string ordner = basis.StartsWith("~") ? sh.Wer.Home + basis[1..] : basis;
            string absolut = Dateisystem.Normalisieren(ordner.Length == 0 ? "." : ordner, sh.Cwd);
            var k = sh.M.Fs.Finden(absolut);
            kandidaten = k == null || !k.IstVerzeichnis ? new() :
                k.Kinder.Values.Where(c => c.Name.StartsWith(rest, StringComparison.Ordinal) && (rest.StartsWith('.') || !c.Name.StartsWith('.')))
                    .Select(c => c.Name + (c.IstVerzeichnis ? "/" : " ")).ToList();
        }
        if (kandidaten.Count == 0) return;
        string gemeinsam = kandidaten.Aggregate((a, b) => { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return a[..i]; });
        string ziel = (befehl && !wort.Contains('/')) ? "" : basis;
        if (kandidaten.Count == 1 || gemeinsam.Length > wort.Length - ziel.Length)
        {
            string neu = text[..start] + ziel + gemeinsam;
            eingabe.Text = neu + eingabe.Text[eingabe.CaretIndex..];
            eingabe.CaretIndex = neu.Length;
        }
        else
        {
            Block(string.Join("  ", kandidaten.Select(x => x.TrimEnd()).Take(60)), "TextMittel");
        }
    }

    // ---------------- Editor ----------------

    void EditorOeffnen(Terminalwunsch w)
    {
        editorTitel.Text = (w.Zweck.StartsWith("cron:") ? "  crontab – " : "  GNU nano – ") + (string.IsNullOrEmpty(w.Titel) ? w.Pfad : w.Titel);
        editorText.Text = w.Inhalt ?? "";
        editorStart = editorText.Text;
        editorEbene.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => { editorText.Focus(); editorText.CaretIndex = 0; }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void EditorTaste(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (e.Key is Key.O or Key.S) { e.Handled = true; EditorSpeichern(); }
        else if (e.Key == Key.X) { e.Handled = true; _ = EditorSchliessen(); }
    }

    void EditorSpeichern()
    {
        var inhalt = editorText.Text.Replace("\r\n", "\n");
        editorEbene.Visibility = Visibility.Collapsed;
        var a = terminal.EditorSpeichern(inhalt);
        AntwortZeigen(a);
        LetzteAntwort = a;
        Ausgefuehrt?.Invoke("(Editor gespeichert)", a);
        eingabe.Focus();
    }

    async Task EditorSchliessen()
    {
        if (editorText.Text != editorStart)
        {
            var antwort = await DialogService.ShowAsync("Änderungen speichern?", "Du hast im Editor etwas geändert.", DialogKind.Frage, "Speichern", "Verwerfen", cancelText: "Weiter bearbeiten");
            if (antwort == DialogAntwort.Primaer) { EditorSpeichern(); return; }
            if (antwort == DialogAntwort.Abgebrochen) { editorText.Focus(); return; }
        }
        terminal.EditorVerwerfen();
        editorEbene.Visibility = Visibility.Collapsed;
        eingabe.Focus();
    }
}
