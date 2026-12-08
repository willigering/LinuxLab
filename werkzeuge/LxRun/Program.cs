using LinuxLab.Engine.Kurs;
using LinuxLab.Engine.Simulation;

if (args.Length >= 2 && args[0] == "--pruefen")
{
    var kurs = KursLader.LadenAus(File.ReadAllText(args[1]));
    string? nur = args.Length > 2 ? args[2] : null;
    int fehler = 0, n = 0;
    foreach (var u in kurs.AlleUebungen())
    {
        if (nur is not null && !u.Id.StartsWith(nur)) continue;
        n++;
        var probleme = Validierung.Pruefen(u);
        if (probleme.Count == 0) continue;
        fehler++;
        Console.WriteLine($"=== {u.Id} {u.Titel}");
        foreach (var p in probleme) Console.WriteLine("  - " + p);
    }
    Console.WriteLine($"{n} Übungen geprüft, {fehler} mit Problemen.");
    return fehler == 0 ? 0 : 1;
}
if (args.Length >= 3 && args[0] == "--zeigen")
{
    var kurs = KursLader.LadenAus(File.ReadAllText(args[1]));
    var u = kurs.AlleUebungen().First(x => x.Id == args[2]);
    var (m, sh) = Pruefer.Startwelt(u);
    var t = new Terminal(m, sh);
    foreach (var e in args.Length > 3 ? args.Skip(3) : u.Loesung)
    {
        var r = t.Eingeben(e);
        Console.WriteLine(sh.Prompt() + e);
        Console.Write(r.Text);
    }
    return 0;
}
var term = new Terminal(Welt.Erstellen());
string? z;
while ((z = Console.ReadLine()) is not null)
{
    var r = term.Eingeben(z);
    Console.WriteLine("$ " + z);
    foreach (var (txt, f) in r.Stuecke) Console.Write(f ? "[E]" + txt : txt);
    if (r.Editor is not null) Console.WriteLine($"<<EDITOR {r.Editor.Pfad}>>");
}
return 0;
