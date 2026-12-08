using LinuxLab.Engine.Kurs;
using Xunit;

namespace LinuxLab.Tests;

public class LernlogikTests
{
    static readonly Kursinhalt K = KursLader.Laden();

    static HashSet<string> Geloest(Lektion l, int n) => l.Uebungen.Take(n).Select(u => u.Id).ToHashSet();

    [Fact]
    public void Naechste_Lektion_ab_fuenf_gruen_bei_acht()
    {
        var l = K.Lektionen[0];
        Assert.False(Lernlogik.WeiterSichtbar(l, Geloest(l, 4)));
        Assert.True(Lernlogik.WeiterSichtbar(l, Geloest(l, 5)));
        Assert.False(Lernlogik.WeiterGruen(l, Geloest(l, 7)));
        Assert.True(Lernlogik.WeiterGruen(l, Geloest(l, 8)));
    }

    [Fact]
    public void Freischaltung_folgt_der_Vorlektion()
    {
        var leer = new HashSet<string>();
        Assert.True(Lernlogik.IstFreigeschaltet(K, 0, leer));
        Assert.False(Lernlogik.IstFreigeschaltet(K, 1, leer));
        Assert.True(Lernlogik.IstFreigeschaltet(K, 1, Geloest(K.Lektionen[0], 5)));
        Assert.True(Lernlogik.IstFreigeschaltet(K, 29, leer, allesFrei: true));
    }

    [Fact]
    public void Ohne_Fortschritt_kein_Erfolg()
    {
        Assert.Empty(Erfolge.Erreicht(new Fortschritt(), K));
    }

    [Fact]
    public void Erfolge_erst_nach_echtem_Fortschritt()
    {
        var f = new Fortschritt();
        foreach (var u in K.Lektionen[0].Uebungen) f.GeloesteAufgaben.Add(u.Id);
        var e = Erfolge.Erreicht(f, K);
        Assert.Contains("erste", e);
        Assert.Contains("lektion", e);
        Assert.DoesNotContain("stufe1", e);
        Assert.DoesNotContain("alles", e);
        f.GeloesteAufgaben.Add("fremd-123");
        Assert.DoesNotContain("halb", Erfolge.Erreicht(f, K));
    }

    [Fact]
    public void Alle_Erfolge_sind_erreichbar()
    {
        var f = new Fortschritt { Befehle = 500 };
        foreach (var u in K.AlleUebungen()) f.GeloesteAufgaben.Add(u.Id);
        foreach (var a in K.FreieAufgaben) f.ErledigteFreieAufgaben.Add(a.Id);
        foreach (var s in K.Projekte.SelectMany(p => p.Schritte)) f.ErledigteProjektschritte.Add(s.Id);
        foreach (var l in K.Lektionen) f.QuizPunkte[l.Id] = l.Quiz.Count;
        Assert.Equal(Erfolge.Alle.Count, Erfolge.Erreicht(f, K).Count);
    }

    [Fact]
    public void Fortschritt_uebersteht_Speichern_und_kaputte_Werte()
    {
        var f = new Fortschritt { Schriftgroesse = 99, Design = "quatsch", HintergrundStufe = double.NaN };
        f.GeloesteAufgaben.Add("L01-1");
        f.GeloesteAufgaben.Add(" ");
        f.Bereinigen();
        var g = Fortschritt.AusJson(f.LernstandJson());
        Assert.Contains("L01-1", g.GeloesteAufgaben);
        Assert.DoesNotContain(" ", g.GeloesteAufgaben);
        Assert.Equal(14, f.Schriftgroesse);
        Assert.Equal("linux", f.Design);
        Assert.Equal(0.6, f.HintergrundStufe);
        Assert.DoesNotContain("Schriftgroesse", g.LernstandJson());
    }
}
