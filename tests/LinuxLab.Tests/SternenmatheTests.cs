using LinuxLab.Engine;
using Xunit;

namespace LinuxLab.Tests;

public class SternenmatheTests
{
    [Fact]
    public void FunkelnBleibtZwischenNullUndEins()
    {
        for (double t = 0; t < 120; t += 0.37)
            foreach (var phase in new[] { 0.0, 1.3, 4.7 })
            {
                double f = Sternenmathe.Funkeln(t, phase, 7);
                Assert.InRange(f, 0.0, 1.0);
            }
    }

    [Fact]
    public void FunkelnErreichtDunkelUndHell()
    {
        double min = 1, max = 0;
        for (double t = 0; t < 20; t += 0.05)
        {
            double f = Sternenmathe.Funkeln(t, 0, 8);
            min = Math.Min(min, f); max = Math.Max(max, f);
        }
        Assert.True(min < 0.05, "Der Stern wird fast unsichtbar");
        Assert.True(max > 0.95, "Der Stern wird hell");
    }

    [Fact]
    public void FunkelnIstPeriodisch() =>
        Assert.Equal(Sternenmathe.Funkeln(3.2, 1, 6), Sternenmathe.Funkeln(3.2 + 6, 1, 6), 9);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void FunkelnMitKaputterPeriodeBleibtRuhig(double periode) =>
        Assert.Equal(0.5, Sternenmathe.Funkeln(10, 0, periode));

    [Fact]
    public void FunkelnMitKaputterZeitBleibtRuhig()
    {
        Assert.Equal(0.5, Sternenmathe.Funkeln(double.NaN, 0, 5));
        Assert.Equal(0.5, Sternenmathe.Funkeln(double.PositiveInfinity, 0, 5));
    }

    [Fact]
    public void SchnuppeBlendetEinUndAus()
    {
        Assert.Equal(0, Sternenmathe.SchnuppenSicht(0), 9);
        Assert.Equal(1, Sternenmathe.SchnuppenSicht(0.5), 9);
        Assert.Equal(0, Sternenmathe.SchnuppenSicht(1), 6);
        Assert.Equal(0, Sternenmathe.SchnuppenSicht(-3), 9);
        Assert.Equal(0, Sternenmathe.SchnuppenSicht(7), 6);
    }

    [Fact]
    public void ErsteSchnuppeKommtInDenGeplantenGrenzen()
    {
        foreach (var z in new[] { 0.0, 0.5, 0.999 })
        {
            var takt = new SternschnuppenTakt(() => z);
            Assert.InRange(takt.NaechsterBeginn, SternschnuppenTakt.ErsteMin, SternschnuppenTakt.ErsteMax);
        }
    }

    [Fact]
    public void VorDemBeginnIstNichtsZuSehen()
    {
        var takt = new SternschnuppenTakt(() => 0.5);
        Assert.Null(takt.Aktuell(0));
        Assert.Null(takt.Aktuell(takt.NaechsterBeginn - 0.01));
    }

    [Fact]
    public void SchnuppeLaeuftVonNullBisEinsUndDanachPause()
    {
        var takt = new SternschnuppenTakt(() => 0.5);
        double beginn = takt.NaechsterBeginn;
        var anfang = takt.Aktuell(beginn);
        Assert.NotNull(anfang);
        Assert.Equal(0, anfang!.Value.Fortschritt, 9);
        var mitte = takt.Aktuell(beginn + SternschnuppenTakt.Dauer / 2);
        Assert.Equal(0.5, mitte!.Value.Fortschritt, 9);
        Assert.Null(takt.Aktuell(beginn + SternschnuppenTakt.Dauer + 0.001));
        // Danach kommt die nächste erst nach der langen Pause.
        double pause = takt.NaechsterBeginn - (beginn + SternschnuppenTakt.Dauer + 0.001);
        Assert.InRange(pause, SternschnuppenTakt.PauseMin - 0.01, SternschnuppenTakt.PauseMax + 0.01);
    }

    [Fact]
    public void StartpunktLiegtImFenster()
    {
        var zufallswerte = new Queue<double>(new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0, 0.3, 0.3, 0.3, 0.3 });
        var takt = new SternschnuppenTakt(() => zufallswerte.Count > 0 ? zufallswerte.Dequeue() : 0.5);
        double t = 0;
        for (int i = 0; i < 3; i++)
        {
            t = takt.NaechsterBeginn;
            var s = takt.Aktuell(t);
            Assert.NotNull(s);
            Assert.InRange(s!.Value.StartX, 0.05, 0.85);
            Assert.InRange(s.Value.StartY, 0.0, 0.4);
            takt.Aktuell(t + SternschnuppenTakt.Dauer + 0.1);
        }
    }

    [Fact]
    public void NieZweiSchnuppenGleichzeitig()
    {
        var takt = new SternschnuppenTakt(new Random(3).NextDouble);
        int sichtbar = 0, anfaenge = 0;
        bool vorher = false;
        for (double t = 0; t < 600; t += 0.1)
        {
            bool jetzt = takt.Aktuell(t) != null;
            if (jetzt && !vorher) anfaenge++;
            if (jetzt) sichtbar++;
            vorher = jetzt;
        }
        // In 10 Minuten: höchstens alle 14 s eine, mindestens alle 33 s eine.
        Assert.InRange(anfaenge, 600 / 34, 600 / 14 + 1);
        Assert.True(sichtbar * 0.1 < 600 * 0.15, "Sternschnuppen bleiben selten");
    }

    [Fact]
    public void OhneZufallsquelleFunktioniert()
    {
        var takt = new SternschnuppenTakt();
        Assert.InRange(takt.NaechsterBeginn, SternschnuppenTakt.ErsteMin, SternschnuppenTakt.ErsteMax);
    }
}
