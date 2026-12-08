using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LinuxLab.Engine.Kurs;

namespace LinuxLab;

/// <summary>
/// Selbsttest für die Windows-Prüfung: LinuxLab.exe --bildschirmfotos &lt;Ordner&gt;
/// Zeigt alle Seiten mit einem Beispiel-Lernstand (nur im Speicher, nichts wird gespeichert),
/// fotografiert sie und prüft, dass in keinem Terminal der Name des Entwicklers steht.
/// </summary>
static class Selbsttest
{
    public static Task Ausfuehren(MainWindow w, string ordner) => w.SelbsttestAsync(ordner);
}

public partial class MainWindow
{
    internal async Task SelbsttestAsync(string ordner)
    {
        var bericht = new List<string>();
        int fehler = 0;
        try
        {
            NurAnzeige = true;
            Directory.CreateDirectory(ordner);
            WindowState = WindowState.Normal;
            // Der Runner hat oft nur 1024×768. Windows begrenzt Fenster sonst auf die Bildschirmgröße.
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(GroesseOhneGrenze);
            Left = 0; Top = 0; Width = 1600; Height = 960;
            // Der Runner hat oft nur 1024×768. Die Wurzel bekommt deshalb eine feste Größe,
            // damit die Fotos die Ansicht bei 1600×960 zeigen, unabhängig vom Bildschirm.
            Wurzel.HorizontalAlignment = HorizontalAlignment.Left; Wurzel.VerticalAlignment = VerticalAlignment.Top;
            Wurzel.Width = 1600; Wurzel.Height = 960;
            // Beispiel-Lernstand wie in der Vorschau: 16 Lektionen fertig, Lektion 17 mit 3 von 8
            fortschritt.UebernimmLernstand(new Fortschritt());
            for (int i = 0; i < 16; i++) foreach (var u in kurs.Lektionen[i].Uebungen) fortschritt.GeloesteAufgaben.Add(u.Id);
            foreach (var u in kurs.Lektionen[16].Uebungen.Take(3)) fortschritt.GeloesteAufgaben.Add(u.Id);
            for (int i = 0; i < 12; i++) fortschritt.QuizPunkte[kurs.Lektionen[i].Id] = kurs.Lektionen[i].Quiz.Count;
            foreach (var a in kurs.FreieAufgaben.Take(6)) fortschritt.ErledigteFreieAufgaben.Add(a.Id);
            foreach (var s in kurs.Projekte[0].Schritte) fortschritt.ErledigteProjektschritte.Add(s.Id);
            fortschritt.Befehle = 812;
            foreach (var l in kurs.Lektionen.Take(17)) fortschritt.GeleseneLektionen.Add(l.Id);
            bekannteErfolge = Erfolge.Erreicht(fortschritt, kurs);
            lektionIndex = 16;
            LernpfadAufbauen();
            FortschrittAnzeigen();

            async Task Foto(string name)
            {
                await Task.Delay(900);
                UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                int breite = (int)Wurzel.ActualWidth, hoehe = (int)Wurzel.ActualHeight;
                var bild = new DrawingVisual();
                using (var dc = bild.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(Wurzel) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, breite, hoehe) }, null, new Rect(0, 0, breite, hoehe));
                var bmp = new RenderTargetBitmap(breite, hoehe, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(bild);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(ordner, $"linuxlab-{name}.png"));
                enc.Save(f);
                bericht.Add("Foto: " + name);
                foreach (var tb in Alle<TextBlock>(Wurzel))
                    if (new System.Windows.Documents.TextRange(tb.ContentStart, tb.ContentEnd).Text.Contains("willi@", StringComparison.OrdinalIgnoreCase) ||
                        new System.Windows.Documents.TextRange(tb.ContentStart, tb.ContentEnd).Text.Contains("/home/willi", StringComparison.OrdinalIgnoreCase))
                    { fehler++; bericht.Add($"FEHLER: Name im Terminal auf Seite {name}"); }
            }

            NavSetzen("lernpfad"); await Foto("lernpfad");
            LektionOeffnen(16, "uebung");
            uebungIndex = 3; LektionZeigen(16, "uebung");
            lektionsUebung.Terminal.Ausfuehren("ls -l");
            lektionsUebung.Terminal.Ausfuehren("whoami");
            lektionsUebung.Pruefen();
            await Foto("uebung");
            LektionZeigen(16, "theorie"); await Foto("theorie");
            LektionZeigen(16, "quiz"); await Foto("quiz");
            NavSetzen("frei"); await Foto("freie-aufgaben");
            NavSetzen("terminal");
            foreach (var b in new[] { "whoami", "pwd", "ls -la", "cat /etc/os-release | head -n 3", "sudo systemctl status ssh | head -n 3" }) freiesTerminal.Ausfuehren(b);
            await Foto("terminal");
            var nano = freiesTerminal.Ausfuehren("nano notizen.txt");
            if (nano?.Editor == null) { fehler++; bericht.Add("FEHLER: nano öffnet keinen Editor"); }
            await Foto("editor");
            freiesTerminal.Terminal.EditorVerwerfen();
            NavSetzen("notizen"); await Foto("code-notizen");
            NavSetzen("projekte"); await Foto("projekte");
            NavSetzen("einstellungen"); await Foto("einstellungen");
            NavSetzen("linux"); await Foto("linux");
            NavSetzen("begriffe"); await Foto("begriffe");
            NavSetzen("fortschritt"); await Foto("fortschritt");
            NavSetzen("erfolge"); await Foto("erfolge");
            NavSetzen("design"); await Foto("design");
            // Kleines Fenster: nichts darf abstürzen
            Width = 1024; Height = 700; Wurzel.Width = 1024; Wurzel.Height = 700;
            NavSetzen("lernpfad"); await Foto("klein-lernpfad");
            LektionOeffnen(16, "uebung"); await Foto("klein-uebung");

            // Jede Übung lässt sich öffnen
            foreach (var u in kurs.AlleUebungen())
            {
                try { var t = Pruefer.NeuesTerminal(u); if (t.Prompt.Contains("willi", StringComparison.OrdinalIgnoreCase)) { fehler++; bericht.Add("FEHLER: Name im Prompt " + u.Id); } }
                catch (Exception ex) { fehler++; bericht.Add($"FEHLER: {u.Id} startet nicht: {ex.Message}"); }
            }
        }
        catch (Exception ex)
        {
            fehler++;
            bericht.Add("FEHLER: " + ex);
        }
        bericht.Add(fehler == 0 ? "SELBSTTEST OK" : $"SELBSTTEST: {fehler} Fehler");
        File.WriteAllLines(Path.Combine(ordner, "selbsttest.txt"), bericht);
        Application.Current.Shutdown(fehler == 0 ? 0 : 1);
    }

    [StructLayout(LayoutKind.Sequential)] struct Punkt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MinMaxInfo { public Punkt Reserviert, MaxGroesse, MaxPosition, MinZiehGroesse, MaxZiehGroesse; }

    /// <summary>Nur im Selbsttest: erlaubt ein Fenster, das größer als der Bildschirm ist (WM_GETMINMAXINFO).</summary>
    static IntPtr GroesseOhneGrenze(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024)
        {
            var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            info.MaxZiehGroesse = new Punkt { X = 4000, Y = 4000 };
            info.MaxGroesse = new Punkt { X = 4000, Y = 4000 };
            Marshal.StructureToPtr(info, lParam, false);
        }
        return IntPtr.Zero;
    }

    static IEnumerable<T> Alle<T>(DependencyObject d) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is T t) yield return t;
            foreach (var x in Alle<T>(c)) yield return x;
        }
    }
}
