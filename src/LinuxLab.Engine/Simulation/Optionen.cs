namespace LinuxLab.Engine.Simulation;

/// <summary>Kleiner Optionsleser im GNU-Stil: -la, -n 5, -n5, --lang, --lang=wert, „--“ beendet Optionen.</summary>
public sealed class Optionen
{
    public HashSet<char> Flags { get; } = new();
    public Dictionary<char, string> Werte { get; } = new();
    public Dictionary<string, string> Lang { get; } = new(StringComparer.Ordinal);
    public List<string> Rest { get; } = new();
    public string? Unbekannt { get; private set; }

    public bool Hat(char c) => Flags.Contains(c);
    public bool HatLang(string n) => Lang.ContainsKey(n);
    public Dictionary<char, List<string>> AlleWerte { get; } = new();
    public IReadOnlyList<string> Werteliste(char c) => AlleWerte.TryGetValue(c, out var l) ? l : (IReadOnlyList<string>)Array.Empty<string>();
    public string? Wert(char c) => Werte.TryGetValue(c, out var w) ? w : null;

    /// <summary>mitWert: Buchstaben, die einen Wert erwarten. erlaubt: alle erlaubten Kurzoptionen (null = alle).</summary>
    public static Optionen Lesen(IEnumerable<string> args, string mitWert = "", string? erlaubt = null, bool zahlOption = false, IEnumerable<string>? langMitWert = null)
    {
        var o = new Optionen();
        var lmw = new HashSet<string>(langMitWert ?? Array.Empty<string>());
        var l = args.ToList();
        bool ende = false;
        for (int i = 0; i < l.Count; i++)
        {
            var a = l[i];
            if (ende || a == "-" || !a.StartsWith('-') || a.Length == 1) { o.Rest.Add(a); continue; }
            if (a == "--") { ende = true; continue; }
            if (a.StartsWith("--"))
            {
                int gl = a.IndexOf('=');
                if (gl > 0) o.Lang[a[2..gl]] = a[(gl + 1)..];
                else if (lmw.Contains(a[2..]) && i + 1 < l.Count) o.Lang[a[2..]] = l[++i];
                else o.Lang[a[2..]] = "";
                continue;
            }
            if (zahlOption && a.Length > 1 && a[1..].All(char.IsDigit)) { o.Werte['#'] = a[1..]; continue; }
            for (int k = 1; k < a.Length; k++)
            {
                char c = a[k];
                if (mitWert.Contains(c))
                {
                    if (k + 1 < a.Length) o.Werte[c] = a[(k + 1)..];
                    else if (i + 1 < l.Count) o.Werte[c] = l[++i];
                    else o.Werte[c] = "";
                    if (!o.AlleWerte.TryGetValue(c, out var liste)) o.AlleWerte[c] = liste = new();
                    liste.Add(o.Werte[c]);
                    break;
                }
                if (erlaubt is not null && !erlaubt.Contains(c)) { o.Unbekannt ??= c.ToString(); continue; }
                o.Flags.Add(c);
            }
        }
        // Gängige lange Optionen auf ihre kurze Form abbilden (nur wenn der Befehl die kurze kennt)
        foreach (var (lang, kurz) in LangKurz)
        {
            if (!o.Lang.TryGetValue(lang, out var wert)) continue;
            foreach (var c in kurz)
            {
                if (mitWert.Contains(c)) { o.Werte.TryAdd(c, wert); break; }
                if (erlaubt is null || erlaubt.Contains(c)) { o.Flags.Add(c); break; }
            }
        }
        return o;
    }

    static readonly (string, string)[] LangKurz =
    {
        ("all", "a"), ("almost-all", "A"), ("human-readable", "h"), ("recursive", "rR"), ("parents", "p"), ("mode", "m"),
        ("preserve", "p"), ("verbose", "v"), ("force", "f"), ("interactive", "i"), ("lines", "n"), ("bytes", "c"), ("count", "c"),
        ("ignore-case", "i"), ("invert-match", "v"), ("line-number", "n"), ("word-regexp", "w"), ("quiet", "q"), ("silent", "q"),
        ("numeric-sort", "n"), ("reverse", "r"), ("unique", "u"), ("delimiter", "d"), ("fields", "f"), ("no-clobber", "n"),
        ("archive", "a"), ("show-all", "A"), ("show-ends", "E"), ("show-tabs", "T"), ("numeric", "n"), ("priority", "p"), ("create-home", "m"), ("shell", "s"), ("lock", "L"), ("unlock", "U"), ("remove", "r"), ("remove-home", "r"), ("groups", "G"), ("append", "a"), ("gid", "g"), ("home", "d"), ("comment", "c"), ("symbolic", "s"), ("words", "w"), ("number", "n"), ("extended-regexp", "E"), ("files-with-matches", "l"),
    };
}
