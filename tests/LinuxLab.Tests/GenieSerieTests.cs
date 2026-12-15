using LinuxLab.Engine;
using Xunit;

namespace LinuxLab.Tests;

public class GenieSerieTests
{
    static GenieSerie Immer(double wert) => new(() => wert);

    [Fact]
    public void VorDerSchwelleKommtNieDerSpruch()
    {
        var serie = Immer(0.0);
        for (int i = 1; i <= GenieSerie.Schwelle; i++)
            Assert.False(serie.Melde(true), $"Antwort {i}");
        Assert.Equal(GenieSerie.Schwelle, serie.Serie);
    }

    [Fact]
    public void NachDerSchwelleKommtDerSpruchBeiKleinerZufallszahl()
    {
        var serie = Immer(0.0);
        for (int i = 0; i < GenieSerie.Schwelle; i++) serie.Melde(true);
        Assert.True(serie.Melde(true));
        Assert.True(serie.Melde(true));
    }

    [Theory]
    [InlineData(0.19, true)]
    [InlineData(0.199999, true)]
    [InlineData(0.20, false)]
    [InlineData(0.5, false)]
    [InlineData(0.999, false)]
    public void ZufallsgrenzeIstZwanzigProzent(double zufall, bool erwartet)
    {
        var serie = Immer(zufall);
        for (int i = 0; i < GenieSerie.Schwelle; i++) serie.Melde(true);
        Assert.Equal(erwartet, serie.Melde(true));
    }

    [Fact]
    public void FalscheAntwortSetztDieSerieZurueck()
    {
        var serie = Immer(0.0);
        for (int i = 0; i < 8; i++) serie.Melde(true);
        Assert.False(serie.Melde(false));
        Assert.Equal(0, serie.Serie);
        // Danach muss die Schwelle wieder neu erreicht werden.
        for (int i = 1; i <= GenieSerie.Schwelle; i++)
            Assert.False(serie.Melde(true), $"Antwort {i} nach dem Fehler");
        Assert.True(serie.Melde(true));
    }

    [Fact]
    public void FalscheAntwortOhneSerieBleibtNull()
    {
        var serie = Immer(0.0);
        Assert.False(serie.Melde(false));
        Assert.Equal(0, serie.Serie);
    }

    [Fact]
    public void SerieLaeuftNachDemSpruchWeiter()
    {
        var serie = Immer(0.0);
        for (int i = 0; i < 7; i++) serie.Melde(true);
        Assert.Equal(7, serie.Serie);
    }

    [Fact]
    public void ZufallWirdErstNachDerSchwelleGefragt()
    {
        int fragen = 0;
        var serie = new GenieSerie(() => { fragen++; return 0.5; });
        for (int i = 0; i < GenieSerie.Schwelle; i++) serie.Melde(true);
        Assert.Equal(0, fragen);
        serie.Melde(true);
        Assert.Equal(1, fragen);
        serie.Melde(false);
        Assert.Equal(1, fragen);
    }

    [Fact]
    public void ZuruecksetzenLoeschtDieSerie()
    {
        var serie = Immer(0.0);
        for (int i = 0; i < 6; i++) serie.Melde(true);
        serie.Zuruecksetzen();
        Assert.Equal(0, serie.Serie);
        Assert.False(serie.Melde(true));
    }

    [Fact]
    public void OhneZufallsquelleLaeuftMitEchtemZufall()
    {
        var serie = new GenieSerie();
        int treffer = 0;
        for (int i = 0; i < 2000; i++) if (serie.Melde(true)) treffer++;
        // Erwartet ca. 20 %: weit weg von 0 % und 100 %.
        Assert.InRange(treffer, 250, 550);
    }

    [Fact]
    public void SpruchTextIstDerVereinbarte() => Assert.Equal("Du bist ein Genie!", GenieSerie.Spruch);
}
