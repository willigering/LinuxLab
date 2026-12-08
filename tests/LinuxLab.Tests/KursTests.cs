using LinuxLab.Engine.Kurs;
using Xunit;

namespace LinuxLab.Tests;

public class KursTests
{
    static readonly Kursinhalt K = KursLader.Laden();

    public static IEnumerable<object[]> AlleUebungen() => K.AlleUebungen().Select(u => new object[] { u.Id });

    [Theory]
    [MemberData(nameof(AlleUebungen))]
    public void Uebung_ist_gueltig(string id)
    {
        var u = K.AlleUebungen().Single(x => x.Id == id);
        var probleme = Validierung.Pruefen(u);
        Assert.True(probleme.Count == 0, id + ": " + string.Join(" | ", probleme));
    }

    [Fact]
    public void Sechs_Stufen_dreissig_Lektionen_je_acht_Uebungen()
    {
        Assert.Equal(6, K.Stufen.Count);
        Assert.Equal(30, K.Lektionen.Count);
        Assert.All(K.Lektionen, l => Assert.Equal(8, l.Uebungen.Count));
        for (int s = 1; s <= 6; s++) Assert.Equal(5, K.Lektionen.Count(l => l.Stufe == s));
    }

    [Fact]
    public void Jede_Lektion_hat_Theorie_und_Quiz()
    {
        Assert.All(K.Lektionen, l =>
        {
            Assert.True(l.Theorie.Count >= 3, l.Id + " Theorie");
            Assert.True(l.Quiz.Count >= 3, l.Id + " Quiz");
            Assert.All(l.Quiz, q => Assert.InRange(q.Richtig, 0, q.Antworten.Count - 1));
        });
    }

    [Fact]
    public void Ids_sind_eindeutig()
    {
        var ids = K.AlleUebungen().Select(u => u.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void Freie_Aufgaben_Projekte_Begriffe_vorhanden()
    {
        Assert.True(K.FreieAufgaben.Count >= 40);
        Assert.All(K.FreieAufgaben, a => Assert.Contains(a.Schwierigkeit, new[] { "leicht", "mittel", "schwer" }));
        Assert.Equal(6, K.Projekte.Count);
        Assert.True(K.Begriffe.Count >= 80);
        Assert.Equal(K.Begriffe.Count, K.Begriffe.Select(b => b.Name).Distinct().Count());
    }

    [Fact]
    public void Aufgaben_nennen_nur_das_Ziel_nicht_den_Befehl()
    {
        foreach (var u in K.AlleUebungen())
        {
            var erste = u.Loesung[0].Trim();
            if (erste.Length < 6) continue;
            Assert.False(u.Text.Contains(erste, StringComparison.Ordinal), $"{u.Id} verrät die Lösung „{erste}“");
        }
    }

    [Fact]
    public void Kein_Name_des_Entwicklers_im_Kurs()
    {
        var asm = typeof(KursLader).Assembly;
        using var s = asm.GetManifestResourceStream("LinuxLab.Inhalte.Kurs.json")!;
        var json = new StreamReader(s).ReadToEnd();
        Assert.DoesNotContain("willi", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("gering", json, StringComparison.OrdinalIgnoreCase);
    }
}
