using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace LinuxLab;

static class Farbdesign
{
    sealed class Farbton(Color matrix) : INotifyPropertyChanged
    {
        public Color Matrix { get; } = matrix;
        public Color Wert { get; private set; } = matrix;
        public event PropertyChangedEventHandler PropertyChanged;

        public void Setzen(Color wert)
        {
            if (Wert == wert) return;
            Wert = wert;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Wert)));
        }
    }

    static readonly Dictionary<string, Farbton> Farbtoene = new();

    public static void Vorbereiten(ResourceDictionary ressourcen)
    {
        var palette = ressourcen.MergedDictionaries[0];
        foreach (string key in palette.Keys.OfType<string>().ToArray())
        {
            if (palette[key] is not SolidColorBrush brush || key is "Gruen" or "Rot" or "Gelb") continue;
            var farbton = new Farbton(brush.Color);
            var pinsel = new SolidColorBrush();
            BindingOperations.SetBinding(pinsel, SolidColorBrush.ColorProperty,
                new Binding(nameof(Farbton.Wert)) { Source = farbton, Mode = BindingMode.OneWay });
            Farbtoene.Add(key, farbton);
            palette[key] = pinsel;
        }
        ressourcen[SystemColors.HighlightBrushKey] = palette["DialogAuswahl"];
        ressourcen[SystemColors.HighlightTextBrushKey] = palette["AkzentZart"];
    }

    /// <summary>„linux“ = Linux-Orange (Standard), „eisblau“ und „schnee“ tauschen nur die Akzentfarben – Anthrazit bleibt.</summary>
    public static void Anwenden(string design)
    {
        foreach (var (key, farbton) in Farbtoene)
            farbton.Setzen(design is "eisblau" or "schnee" ? Farbe(key, farbton.Matrix, design == "schnee") : farbton.Matrix);
        Application.Current.Resources["AkzentFarbe"] = Farbtoene["Akzent"].Wert;
    }

    static Color Farbe(string key, Color original, bool schnee)
    {
        string hex = key switch
        {
            "Akzent" or "AkzentVerlauf" => schnee ? "#E3ECF2" : "#8FD3F4",
            "AkzentHell" or "AkzentRegler" => schnee ? "#F4F8FB" : "#B5E3F8",
            "AkzentGedrueckt" => schnee ? "#C3CED6" : "#6FBFE6",
            "AkzentDunkel" => schnee ? "#9AA6AF" : "#4F93B5",
            "AkzentZart" => schnee ? "#F2F6F9" : "#DDF2FC",
            "AkzentText" or "PrimaerText" or "Kontrollhaken" => schnee ? "#14181B" : "#06141B",
            "AkzentTextDunkel" => schnee ? "#3A4248" : "#123447",
            "AkzentHintergrund" or "AuswahlFuellung" or "MenueZeileAktiv" or "LogoFlaeche" => schnee ? "#23282C" : "#12232C",
            "AuswahlRahmen" or "MenueRahmen" => schnee ? "#6A747C" : "#3F7591",
            "AuswahlText" => schnee ? "#DDE4EA" : "#B5E3F8",
            "IconHover" => schnee ? "#14E3ECF2" : "#148FD3F4",
            "IconGedrueckt" => schnee ? "#26E3ECF2" : "#268FD3F4",
            "MenueAuswahl" => schnee ? "#22E3ECF2" : "#228FD3F4",
            "EditorAuswahl" => schnee ? "#44E3ECF2" : "#448FD3F4",
            "DialogAuswahl" => schnee ? "#33E3ECF2" : "#338FD3F4",
            _ => null,
        };
        if (hex == null) return original;
        return (Color)ColorConverter.ConvertFromString(hex);
    }
}
