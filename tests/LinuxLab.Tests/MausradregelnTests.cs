using LinuxLab.Engine;
using Xunit;

namespace LinuxLab.Tests;

public class MausradregelnTests
{
    [Fact]
    public void WaagerechtNurKastenGibtDasRadWeiter() => Assert.True(Mausradregeln.SollDurchreichen(false, false, 0));

    [Fact]
    public void WaagerechtNurKastenGibtDasRadAuchBeiHohemInhaltWeiter() => Assert.True(Mausradregeln.SollDurchreichen(false, false, 500));

    [Fact]
    public void KastenOhneAnschlagWegGibtDasRadWeiter() => Assert.True(Mausradregeln.SollDurchreichen(false, true, 0));

    [Fact]
    public void WinzigerRestWegGiltAlsNichtsZuScrollen() => Assert.True(Mausradregeln.SollDurchreichen(false, true, 0.3));

    [Fact]
    public void GrosserEditorMitLangemInhaltBehaeltDasRad() => Assert.False(Mausradregeln.SollDurchreichen(false, true, 800));

    [Fact]
    public void AusdruecklichMarkierteAnzeigeGibtDasRadImmerWeiter() => Assert.True(Mausradregeln.SollDurchreichen(true, true, 800));

    [Fact]
    public void UmschaltRadScrolltLangeZeilenWaagerecht() => Assert.True(Mausradregeln.ScrolltWaagerecht(true, 120));

    [Fact]
    public void UmschaltRadOhneLangeZeileScrolltNicht() => Assert.False(Mausradregeln.ScrolltWaagerecht(true, 0));

    [Fact]
    public void RadOhneUmschaltScrolltNieWaagerecht() => Assert.False(Mausradregeln.ScrolltWaagerecht(false, 120));
}
