using System.Windows.Controls;

namespace LinuxLab;

public sealed class NavReiter : RadioButton
{
    public event EventHandler Geschlossen;

    protected override void OnToggle()
    {
        if (IsChecked != true)
        {
            base.OnToggle();
            return;
        }

        SetCurrentValue(IsCheckedProperty, false);
        Geschlossen?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Vererbbare Einstellung: Menü als schmale Symbolleiste, die Knöpfe zeigen dann nur ihr Symbol.</summary>
public static class NavKompakt
{
    public static readonly System.Windows.DependencyProperty AktivProperty =
        System.Windows.DependencyProperty.RegisterAttached("Aktiv", typeof(bool), typeof(NavKompakt),
            new System.Windows.FrameworkPropertyMetadata(false, System.Windows.FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetAktiv(System.Windows.DependencyObject o) => (bool)o.GetValue(AktivProperty);
    public static void SetAktiv(System.Windows.DependencyObject o, bool wert) => o.SetValue(AktivProperty, wert);
}
