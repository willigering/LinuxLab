#nullable disable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Documents;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace GeringDigital.Chiquita;

/// <summary>
/// Das versteckte Chatfenster. Öffnet sich, wenn im Programmfenster „chiquita“ getippt wird.
/// Es gehört zum Hauptfenster und wird deshalb mit dem Programm beendet.
/// </summary>
public sealed class ChiquitaChat : Window
{
    const string Codewort = "chiquita";

    static ChiquitaChat offen;
    static readonly List<ChiquitaNachricht> Verlauf = new(); // bleibt bis zum Programmende
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(180) };

    readonly Func<ChiquitaKontext> kontext;
    readonly Action<string> uebernehmen;
    readonly StackPanel nachrichten = new() { Margin = new Thickness(0, 0, 6, 0) };
    readonly ScrollViewer rollen;
    readonly TextBox eingabe = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 52, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) };
    readonly Button senden;
    CancellationTokenSource laufend;

    sealed record Anschluss(FrameworkElement Konsole, Func<ChiquitaKontext> Kontext, Action<string> Uebernehmen);

    static readonly ConditionalWeakTable<Window, List<Anschluss>> Anschluesse = new();

    /// <summary>
    /// Horcht auf das Codewort im ganzen Fenster von <paramref name="konsole"/> – auch im Editor.
    /// Gibt es mehrere Konsolen, zählt die gerade sichtbare.
    /// </summary>
    /// <param name="kontext">Liest bei jeder Frage Code und Konsole neu.</param>
    /// <param name="uebernehmen">Setzt korrigierten Code in den Editor; null, wenn es keinen Editor gibt.</param>
    public static void Anbinden(FrameworkElement konsole, Func<ChiquitaKontext> kontext, Action<string> uebernehmen = null)
    {
        var anschluss = new Anschluss(konsole, kontext, uebernehmen);
        void Eintragen()
        {
            var fenster = Window.GetWindow(konsole);
            if (fenster == null) return;
            if (!Anschluesse.TryGetValue(fenster, out var liste))
            {
                Anschluesse.Add(fenster, liste = new List<Anschluss>());
                Horchen(fenster, liste);
            }
            if (!liste.Contains(anschluss)) liste.Add(anschluss);
        }
        // Die Konsole hängt beim Anbinden nicht immer schon in einem Fenster.
        konsole.Loaded += (_, _) => Eintragen();
        Eintragen();
    }

    static void Horchen(Window fenster, List<Anschluss> liste)
    {
        int stelle = 0;
        IInputElement ziel = null;
        // Ein Klick unterbricht das Codewort: sonst würden an anderer Stelle Zeichen gelöscht.
        fenster.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => stelle = 0), true);
        fenster.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) { stelle = 0; return; }
            if (e.Key is Key.LeftShift or Key.RightShift or Key.CapsLock) return;
            if (!ReferenceEquals(ziel, e.OriginalSource)) { stelle = 0; ziel = e.OriginalSource as IInputElement; }
            char c = e.Key >= Key.A && e.Key <= Key.Z ? (char)('a' + (e.Key - Key.A)) : '\0';
            stelle = c == Codewort[stelle] ? stelle + 1 : (c == Codewort[0] ? 1 : 0);
            if (stelle < Codewort.Length) return;
            stelle = 0;
            var anschluss = liste.Find(a => a.Konsole.IsKeyboardFocusWithin) ?? liste.Find(a => a.Konsole.IsVisible) ?? liste[^1];
            // Das schon getippte „chiquit“ wieder entfernen (Editor oder Eingabefeld); das „a“ kommt nicht mehr an.
            if (ziel != null)
                for (int i = 1; i < Codewort.Length && EditingCommands.Backspace.CanExecute(null, ziel); i++)
                    EditingCommands.Backspace.Execute(null, ziel);
            e.Handled = true;
            Oeffnen(fenster, anschluss.Kontext, anschluss.Uebernehmen);
        }), true);
    }

    static void Oeffnen(Window besitzer, Func<ChiquitaKontext> kontext, Action<string> uebernehmen)
    {
        // Neu aufbauen, wenn aus einer anderen Konsole gerufen – damit der richtige Kontext gelesen wird.
        if (offen != null && offen.kontext != kontext) offen.Close();
        if (offen == null)
        {
            offen = new ChiquitaChat(kontext, uebernehmen) { Owner = besitzer };
            offen.Show();
        }
        if (offen.WindowState == WindowState.Minimized) offen.WindowState = WindowState.Normal;
        offen.Activate();
        offen.Dispatcher.BeginInvoke(() =>
        {
            if (offen == null) return;
            offen.eingabe.Focus();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    ChiquitaChat(Func<ChiquitaKontext> kontext, Action<string> uebernehmen)
    {
        this.kontext = kontext;
        this.uebernehmen = uebernehmen;
        Title = "chiquita – Code-Chat";
        Width = 480; Height = 620; MinWidth = 360; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Farbe("#0A0C10", "Hintergrund", "Bg");
        Foreground = Farbe("#D8DCE4", "TextHell", "Text");

        var raster = new Grid { Margin = new Thickness(12) };
        foreach (var h in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto })
            raster.RowDefinitions.Add(new RowDefinition { Height = h });

        rollen = new ScrollViewer { Content = nachrichten, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        raster.Children.Add(rollen);

        var unten = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        senden = Knopf("Senden", true);
        senden.VerticalAlignment = VerticalAlignment.Bottom;
        senden.Margin = new Thickness(8, 0, 0, 0);
        senden.Click += (_, _) => Senden();
        DockPanel.SetDock(senden, Dock.Right);
        unten.Children.Add(senden);
        eingabe.ToolTip = "Enter sendet, Umschalt+Enter macht eine neue Zeile.";
        eingabe.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Senden(); }
        };
        unten.Children.Add(eingabe);
        Grid.SetRow(unten, 1);
        raster.Children.Add(unten);
        Content = raster;

        if (Verlauf.Count == 0) Hinweis("Frag etwas zu deinem Code oder schreib „korrigiere meinen Code“. Code und Konsole werden bei jeder Frage über geringdigital.de an OpenAI geschickt.");
        foreach (var n in Verlauf) Anzeigen(n);

        SourceInitialized += (_, _) => DunklerTitel();
        Closed += (_, _) => { laufend?.Cancel(); if (offen == this) offen = null; };
    }

    async void Senden()
    {
        if (laufend != null) return;
        string frage = eingabe.Text.Trim();
        if (frage.Length == 0) return;
        ChiquitaKontext k;
        try { k = kontext(); }
        catch (Exception ex) { Hinweis("Code und Konsole konnten nicht gelesen werden: " + ex.Message); return; }

        var meine = new ChiquitaNachricht(true, frage);
        Anzeigen(meine);
        eingabe.Clear();
        senden.IsEnabled = false;
        var warten = Hinweis("Die KI denkt nach …");
        var quelle = laufend = new CancellationTokenSource();
        try
        {
            var antwort = await ChiquitaKi.FragenAsync(Client, k, Verlauf, frage, quelle.Token);
            if (quelle.IsCancellationRequested) return;
            nachrichten.Children.Remove(warten);
            if (antwort.Erfolg)
            {
                var ki = new ChiquitaNachricht(false, antwort.Text);
                Verlauf.Add(meine);
                Verlauf.Add(ki);
                Anzeigen(ki);
            }
            else
            {
                Hinweis(antwort.Text);
                eingabe.Text = frage; // zum erneuten Senden
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            nachrichten.Children.Remove(warten);
            Hinweis("Fehler: " + ex.Message);
        }
        finally
        {
            laufend = null;
            quelle.Dispose();
            senden.IsEnabled = true;
        }
    }

    // ---------------- Darstellung ----------------

    void Anzeigen(ChiquitaNachricht n)
    {
        var inhalt = new StackPanel();
        var wer = Beschriftung(n.VomNutzer ? "Du" : "KI");
        wer.FontWeight = FontWeights.SemiBold;
        wer.Foreground = Farbe("#00D9DF", "Akzent");
        inhalt.Children.Add(wer);
        foreach (var (istCode, text) in n.VomNutzer ? new List<(bool, string)> { (false, n.Text) } : ChiquitaKi.Teile(n.Text))
        {
            var feld = new TextBox
            {
                Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap,
                Background = istCode ? Farbe("#07090D", "AusgabeFlaeche", "Eingabe") : Brushes.Transparent,
                Foreground = Foreground, Padding = new Thickness(istCode ? 8 : 0), Margin = new Thickness(0, 2, 0, 4),
            };
            if (istCode) feld.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            // Mausrad an die Chatliste weiterreichen.
            feld.PreviewMouseWheel += (_, e) => { rollen.ScrollToVerticalOffset(rollen.VerticalOffset - e.Delta / 3.0); e.Handled = true; };
            inhalt.Children.Add(feld);
            if (!istCode) continue;

            var leiste = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var kopieren = Knopf("Code kopieren", false);
            kopieren.Click += (_, _) => { try { Clipboard.SetText(text); } catch (COMException) { Hinweis("Zwischenablage ist gerade belegt."); } };
            leiste.Children.Add(kopieren);
            if (uebernehmen != null)
            {
                var einsetzen = Knopf("In Editor übernehmen", true);
                einsetzen.Margin = new Thickness(8, 0, 0, 0);
                einsetzen.Click += (_, _) => { uebernehmen(text); Hinweis("Übernommen. Strg+Z im Editor macht es rückgängig."); };
                leiste.Children.Add(einsetzen);
            }
            inhalt.Children.Add(leiste);
        }
        Anhaengen(new Border { Child = inhalt, Margin = new Thickness(0, 0, 0, 10) });
    }

    UIElement Hinweis(string text)
    {
        var t = Beschriftung(text);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, 0, 0, 10);
        Anhaengen(t);
        return t;
    }

    void Anhaengen(UIElement element)
    {
        nachrichten.Children.Add(element);
        // Anfang der neuen Nachricht zeigen, nicht ihr Ende.
        Dispatcher.BeginInvoke(() => (element as FrameworkElement)?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Background);
    }

    TextBlock Beschriftung(string text) => new() { Text = text, Foreground = Farbe("#A0A8B6", "TextMittel", "Gedimmt"), Margin = new Thickness(0, 0, 0, 4) };

    static Button Knopf(string text, bool akzent)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6) };
        if (akzent && (Application.Current.TryFindResource("AkzentKnopf") ?? Application.Current.TryFindResource("AktionsKnopf")) is Style s) b.Style = s;
        return b;
    }

    static Brush Farbe(string ersatz, params string[] schluessel)
    {
        foreach (var s in schluessel)
            if (Application.Current.TryFindResource(s) is Brush b) return b;
        return (Brush)new BrushConverter().ConvertFromString(ersatz);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    void DunklerTitel()
    {
        int an = 1;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (DwmSetWindowAttribute(hwnd, 20, ref an, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref an, sizeof(int));
    }
}
