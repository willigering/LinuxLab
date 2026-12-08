using LinuxLab.Engine;
using LinuxLab.Engine.Simulation;
using Xunit;

namespace LinuxLab.Tests;

public class TerminalTests
{
    static (Terminal t, Func<string, string> ein) Neu()
    {
        var t = new Terminal(Welt.Erstellen());
        return (t, s => t.Eingeben(s).Text);
    }

    [Fact]
    public void Prompt_zeigt_neutralen_Benutzer()
    {
        var (t, ein) = Neu();
        Assert.Equal("user@linuxlab:~$ ", t.Prompt);
        Assert.Equal("user\n", ein("whoami"));
        Assert.Equal("/home/user\n", ein("pwd"));
        Assert.Equal("/home/user\n", ein("echo $HOME"));
    }

    [Fact]
    public void Nirgendwo_im_Dateisystem_steht_der_Name_des_Entwicklers()
    {
        var m = Welt.Erstellen();
        void Pruefe(Knoten k)
        {
            Assert.DoesNotContain("willi", k.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("willi", k.Inhalt, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("willi", k.Besitzer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("willi", k.Gruppe, StringComparison.OrdinalIgnoreCase);
            foreach (var c in k.Kinder.Values) Pruefe(c);
        }
        Pruefe(m.Fs.Wurzel);
        foreach (var f in m.Fernrechner.Values) Pruefe(f.Fs.Wurzel);
        var (t, ein) = Neu();
        foreach (var befehl in new[] { "ls -la ~", "cat /etc/passwd", "id", "ps aux", "hostname", "env", "last", "who", "ls -l /home" })
            Assert.DoesNotContain("willi", ein(befehl), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Dateien_anlegen_und_Rechte_aendern()
    {
        var (t, ein) = Neu();
        ein("mkdir -p projekt/src && touch projekt/src/a.txt");
        Assert.Equal("a.txt\n", ein("ls projekt/src"));
        ein("chmod 640 projekt/src/a.txt");
        Assert.StartsWith("-rw-r----- 1 user user", ein("ls -l projekt/src/a.txt"));
        ein("chmod u+x,g-r projekt/src/a.txt");
        Assert.Equal("700\n", ein("stat -c %a projekt/src/a.txt"));
    }

    [Fact]
    public void Pipes_Umleitung_und_Textwerkzeuge()
    {
        var (t, ein) = Neu();
        ein("printf 'b\\na\\nb\\nc\\n' > liste.txt");
        Assert.Equal("a\nb\nc\n", ein("sort liste.txt | uniq"));
        Assert.Equal("2\n", ein("grep -c b liste.txt"));
        ein("echo d >> liste.txt");
        Assert.Equal("5 liste.txt\n", ein("wc -l liste.txt"));
        Assert.Equal("B\n", ein("head -n 1 liste.txt | tr a-z A-Z"));
    }

    [Fact]
    public void Rechte_werden_durchgesetzt_und_sudo_hilft()
    {
        var (t, ein) = Neu();
        var r = t.Eingeben("cat /etc/shadow");
        Assert.True(r.Status != 0);
        Assert.Contains("Keine Berechtigung", r.Text);
        Assert.Contains("root:", ein("sudo cat /etc/shadow"));
    }

    [Fact]
    public void Sudo_i_wechselt_zu_root_und_exit_zurueck()
    {
        var (t, ein) = Neu();
        ein("sudo -i");
        Assert.Equal("root@linuxlab:~# ", t.Prompt);
        ein("exit");
        Assert.Equal("user@linuxlab:~$ ", t.Prompt);
    }

    [Fact]
    public void Variablen_Schleifen_und_Skripte()
    {
        var (t, ein) = Neu();
        Assert.Equal("1 2 3\n", ein("for i in 1 2 3; do echo -n \"$i \"; done; echo").Replace(" \n", "\n"));
        ein("printf '#!/bin/bash\\necho \"Hallo $1\"\\n' > hallo.sh");
        ein("chmod +x hallo.sh");
        Assert.Equal("Hallo Welt\n", ein("./hallo.sh Welt"));
    }

    [Fact]
    public void Dienste_und_Pakete()
    {
        var (t, ein) = Neu();
        Assert.Contains("inactive", ein("systemctl is-active nginx; true") + ein("systemctl is-active apache2; true"));
        ein("sudo apt install -y nginx");
        Assert.Contains("ii", ein("dpkg -l nginx"));
    }

    [Fact]
    public void Unbekannter_Befehl_meldet_sich_wie_bash()
    {
        var (t, ein) = Neu();
        var r = t.Eingeben("gibtsnicht");
        Assert.Equal(127, r.Status);
        Assert.Contains("Befehl nicht gefunden", r.Text);
    }

    [Fact]
    public void Editor_Eintrag_wird_gespeichert()
    {
        var (t, ein) = Neu();
        var r = t.Eingeben("nano notiz.txt");
        Assert.NotNull(r.Editor);
        t.EditorSpeichern("Hallo\nWelt");
        Assert.Equal("Hallo\nWelt\n", ein("cat notiz.txt"));
    }

    [Fact]
    public void Feedback_und_KI_melden_LinuxLab()
    {
        var json = Feedback.Json(Feedback.Erstellen("Test", "Nachricht", null, "1.0.0"));
        Assert.Contains("\"app\":\"LinuxLab\"", json);
        var ki = KiHilfe.Json(new KiAnfrage("A", "ls", "", "", "", false, "1.0.0"));
        Assert.Contains("\"language\":\"linux\"", ki);
        Assert.Equal("LX", Produkt.Kuerzel);
    }
}
