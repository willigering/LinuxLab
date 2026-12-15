using Xunit;

namespace LinuxLab.Tests;

public class SternenhimmelEinstellungTests
{
    [Fact]
    public void SternenhimmelIstStandardmaessigAn() => Assert.True(new Fortschritt().Sternenhimmel);

    [Fact]
    public void SternenhimmelGehoertZuDenLokalenEinstellungen() =>
        Assert.Contains(nameof(Fortschritt.Sternenhimmel), Fortschritt.EinstellungsFelder);

    [Fact]
    public void SternenhimmelWandertNichtMitDemLernstand()
    {
        var f = new Fortschritt { Sternenhimmel = false };
        Assert.DoesNotContain("Sternenhimmel", f.LernstandJson());
    }

    [Fact]
    public void AusgeschalteterSternenhimmelBleibtNachBereinigenAus()
    {
        var f = new Fortschritt { Sternenhimmel = false };
        f.Bereinigen();
        Assert.False(f.Sternenhimmel);
    }
}
