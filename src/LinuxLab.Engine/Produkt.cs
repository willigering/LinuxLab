namespace LinuxLab.Engine;

/// <summary>Name, Repo und Server-Adressen von LinuxLab an einer Stelle.</summary>
public static class Produkt
{
    public const string Name = "LinuxLab";
    public const string Untertitel = "Der interaktive Linux-Trainer";
    public const string Sprache = "Linux (Bash)";
    /// <summary>Kennung für die KI-Hilfe auf dem Server. Andere Sprachen bleiben unverändert.</summary>
    public const string SprachKennung = "linux";
    public const string Kuerzel = "LX";
    public const string Entwickler = "Willi Gering, Gering Digital";
    public const string Version = "1.0.10";

    public const string DatenOrdner = "LinuxLab";
    public const string SyncUnterordner = "LinuxLab";

    public const string GitHubRepo = "willigering/LinuxLab";
    public const string UpdateZip = Name + "-Windows.zip";
    public const string SetupName = Name + "-Setup.exe";
    public const string ExeName = Name + ".exe";
    public const string UninstallSchluessel = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;
    public const string Webseite = "https://geringdigital.de/linuxlab/";

    public const string FeedbackEndpunkt = "https://geringdigital.de/sharplab/feedback.php";
    public const string KiEndpunkt = "https://geringdigital.de/sharplab/ki.php";
    public const string ClientHeader = "X-SharpLab-Client";
}
