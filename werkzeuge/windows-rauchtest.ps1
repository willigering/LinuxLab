# Prüft die gebauten Windows-Pakete auf einem echten Windows: Installation der Vorversion, Update darüber,
# Start, Seitenwechsel, Lernstand, portable Fassung, Deinstallation. Bildschirmfotos landen in -Bilder.
param(
  [Parameter(Mandatory)] [string]$App,
  [Parameter(Mandatory)] [string]$Setup,
  [Parameter(Mandatory)] [string]$Zip,
  [Parameter(Mandatory)] [string]$DatenVariable,
  [string]$AltesSetup = '',
  [string[]]$Seiten = @(),
  [string]$Bilder = 'rauchtest'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
New-Item -ItemType Directory -Force $Bilder | Out-Null
$basis = Join-Path $env:RUNNER_TEMP 'Rauchtest Ordner'   # absichtlich mit Leerzeichen
$ziel = Join-Path $basis $App
$daten = Join-Path $basis 'daten'
New-Item -ItemType Directory -Force $daten | Out-Null
Set-Item "env:$DatenVariable" $daten

function Pruefe($bedingung, $text) {
  if (-not $bedingung) { throw "FEHLER: $text" }
  Write-Host "OK: $text"
}
function Foto($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bild = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($bild); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bild.Save((Join-Path $Bilder "$name.png")); $g.Dispose(); $bild.Dispose()
}
function Installiere($exe, $argumente) {
  $p = Start-Process $exe -ArgumentList $argumente -PassThru -Wait
  Pruefe ($p.ExitCode -eq 0) "$(Split-Path $exe -Leaf) $argumente beendet mit 0"
}
function Starte($exe) {
  $p = Start-Process $exe -PassThru
  for ($i = 0; $i -lt 60; $i++) { Start-Sleep 1; $p.Refresh(); if ($p.HasExited -or $p.MainWindowHandle -ne 0) { break } }
  Pruefe (-not $p.HasExited -and $p.MainWindowHandle -ne 0) "$App zeigt ein Fenster"
  Start-Sleep 8; $p.Refresh()
  Pruefe ($p.Responding) "$App reagiert"
  Write-Host ("Arbeitsspeicher: {0:N0} MB" -f ($p.WorkingSet64 / 1MB))
  return $p
}
function Beende($p) {
  [void]$p.CloseMainWindow()
  $zu = $p.WaitForExit(20000)
  if (-not $zu) { Foto 'schliessen-haengt'; $p.Kill() }
  Pruefe $zu "$App schließt sich"
}
function KeinFehlerprotokoll {
  $log = Join-Path $daten 'fehler.log'
  if (Test-Path $log) { Get-Content $log | Write-Host }
  Pruefe (-not (Test-Path $log)) 'kein Fehlerprotokoll'
}

$stand = Join-Path $daten 'fortschritt.json'
if ($AltesSetup) {
  Installiere $AltesSetup "/S /D=$ziel"
  $p = Starte (Join-Path $ziel "$App.exe"); Beende $p
}
# Ein Lernstand, den Update und Deinstallation nicht verlieren dürfen.
$json = if (Test-Path $stand) { Get-Content $stand -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
$json['ErledigteFreieAufgaben'] = @('fl1', 'fm2')
$json | ConvertTo-Json -Depth 20 | Set-Content $stand -Encoding utf8

if ($AltesSetup) { Installiere $Setup '/S' } else { Installiere $Setup "/S /D=$ziel" }
$exe = Join-Path $ziel "$App.exe"
Pruefe (Test-Path $exe) 'liegt im gewählten Installationsordner (auch nach dem Update)'
Write-Host "Installierte Version: $((Get-Item $exe).VersionInfo.ProductVersion)"

$p = Starte $exe
Foto '1-start'
$fenster = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$n = 2
foreach ($seite in $Seiten) {
  $bedingung = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $seite)
  $element = $fenster.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bedingung)
  Pruefe ($null -ne $element) "Navigation $seite gefunden"
  $muster = $null
  if ($element.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$muster)) { $muster.Select() }
  else { $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
  Start-Sleep 4; $p.Refresh()
  Pruefe (-not $p.HasExited -and $p.Responding) "Seite $seite geöffnet"
  Foto "$n-seite"; $n++
}
Beende $p
KeinFehlerprotokoll
$nachher = Get-Content $stand -Raw | ConvertFrom-Json
Pruefe (($nachher.ErledigteFreieAufgaben -contains 'fl1') -and ($nachher.ErledigteFreieAufgaben -contains 'fm2')) 'Lernstand nach Update erhalten'

$portabel = Join-Path $basis 'portabel'
Expand-Archive $Zip $portabel -Force
$pexe = Get-ChildItem $portabel -Recurse -Filter "$App.exe" | Select-Object -First 1
$p = Starte $pexe.FullName; Beende $p
KeinFehlerprotokoll

Installiere (Join-Path $ziel 'Uninstall.exe') '/S'
for ($i = 0; $i -lt 30 -and (Test-Path $exe); $i++) { Start-Sleep 1 }
Pruefe (-not (Test-Path $exe)) 'Deinstallation entfernt die Anwendung'
Pruefe (Test-Path $stand) 'Lernstand bleibt nach der Deinstallation'

foreach ($f in @($Setup, $Zip)) {
  $soll = ((Get-Content "$f.sha256" -Raw).Trim() -split '\s+')[0]
  Pruefe ((Get-FileHash $f -Algorithm SHA256).Hash -eq $soll) "Prüfsumme von $(Split-Path $f -Leaf) stimmt"
}

# Verkleinerte Fotos ins Protokoll, damit sie ohne Artefakt-Download ansehbar sind.
foreach ($datei in Get-ChildItem $Bilder -Filter *.png) {
  $quelle = [System.Drawing.Image]::FromFile($datei.FullName)
  $klein = New-Object System.Drawing.Bitmap $quelle, 900, ([int](900 * $quelle.Height / $quelle.Width))
  $ms = New-Object System.IO.MemoryStream
  $klein.Save($ms, [System.Drawing.Imaging.ImageFormat]::Jpeg)
  Write-Host "BILD:$($datei.BaseName):$([Convert]::ToBase64String($ms.ToArray()))"
  $quelle.Dispose(); $klein.Dispose()
}
