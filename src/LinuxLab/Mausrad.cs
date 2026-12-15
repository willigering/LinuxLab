using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LinuxLab.Engine;

namespace LinuxLab;

/// <summary>
/// Kleine eingebettete Anzeigen (Code-Kästen, Terminal-Beispiele, Ausgaben, Textfelder) dürfen das Mausrad nicht festhalten:
/// Ein ScrollViewer verbraucht das Rad auch dann, wenn er gar nicht senkrecht scrollen kann, und der Lernpfad blieb stehen.
/// <see cref="Installieren"/> hängt eine Regel an alle ScrollViewer. Das Rad wandert dann an den äußeren Scrollbereich.
/// Waagerechte Leisten und Umschalt+Rad für lange Zeilen funktionieren weiter. Große Editoren und Terminals, die selbst scrollen,
/// behalten das Rad. Eine Anzeige, die senkrecht scrollen könnte, aber nicht soll, markiert man mit <c>Mausrad.Durchreichen="True"</c>.
/// </summary>
public static class Mausrad
{
    public static readonly DependencyProperty DurchreichenProperty = DependencyProperty.RegisterAttached(
        "Durchreichen", typeof(bool), typeof(Mausrad), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetDurchreichen(DependencyObject d) => (bool)d.GetValue(DurchreichenProperty);
    public static void SetDurchreichen(DependencyObject d, bool wert) => d.SetValue(DurchreichenProperty, wert);

    static bool installiert;

    /// <summary>Einmal beim Start aufrufen.</summary>
    public static void Installieren()
    {
        if (installiert) return;
        installiert = true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(BeiMausrad));
    }

    static void BeiMausrad(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer sv) return;
        // Nur im Hauptfenster, nicht in Popups wie der Code-Vervollständigung.
        if (PresentationSource.FromVisual(sv)?.RootVisual is not Window) return;

        bool senkrechtMoeglich = sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
        if (!Mausradregeln.SollDurchreichen(GetDurchreichen(sv), senkrechtMoeglich, sv.ScrollableHeight)) return;

        // Lange Zeilen: Umschalt+Rad scrollt die Anzeige selbst nach rechts oder links.
        if (Mausradregeln.ScrolltWaagerecht((Keyboard.Modifiers & ModifierKeys.Shift) != 0, sv.ScrollableWidth))
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
            e.Handled = true;
            return;
        }

        // Ohne äußeren Scrollbereich gibt es nichts weiterzureichen.
        var eltern = VisualTreeHelper.GetParent(sv);
        bool aussenScrollt = false;
        for (var p = eltern; p != null; p = VisualTreeHelper.GetParent(p))
            if (p is ScrollViewer) { aussenScrollt = true; break; }
        if (!aussenScrollt) return;
        while (eltern != null && eltern is not UIElement) eltern = VisualTreeHelper.GetParent(eltern);
        if (eltern is not UIElement ziel) return;

        e.Handled = true;
        ziel.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sv,
        });
    }
}
