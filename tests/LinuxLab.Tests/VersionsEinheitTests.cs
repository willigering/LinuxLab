using System.Text.RegularExpressions;
using Xunit;

namespace LinuxLab.Tests;

/// <summary>
/// LinuxLab vergleicht Produkt.Version mit dem neuesten Release. Steht dort etwas anderes als in den Projektdateien,
/// hält sich die installierte App für älter und bietet dasselbe Update immer wieder an.
/// </summary>
public class VersionsEinheitTests
{
    static string Wurzel()
    {
        var ordner = new DirectoryInfo(AppContext.BaseDirectory);
        while (ordner != null && !Directory.Exists(Path.Combine(ordner.FullName, "src", "LinuxLab")))
            ordner = ordner.Parent;
        Assert.NotNull(ordner);
        return ordner!.FullName;
    }

    static string Lies(string relativ) => File.ReadAllText(Path.Combine(Wurzel(), relativ));

    static string ProduktVersion()
    {
        var treffer = Regex.Match(Lies("src/LinuxLab.Engine/Produkt.cs"), "Version = \"([^\"]+)\"");
        Assert.True(treffer.Success);
        return treffer.Groups[1].Value;
    }

    [Theory]
    [InlineData("src/LinuxLab/LinuxLab.csproj")]
    [InlineData("src/LinuxLab.Engine/LinuxLab.Engine.csproj")]
    public void ProjektVersionEntsprichtProduktVersion(string projekt)
    {
        var treffer = Regex.Match(Lies(projekt), "<Version>([^<]+)</Version>");
        Assert.True(treffer.Success);
        Assert.Equal(ProduktVersion(), treffer.Groups[1].Value.Trim());
    }

    [Fact]
    public void VersionshinweiseBeginnenMitDerAktuellenVersion() =>
        Assert.StartsWith("LinuxLab " + ProduktVersion(), Lies("Versionshinweise.txt"));
}
