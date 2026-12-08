#!/usr/bin/env bash
# Baut LinuxLab-Windows.zip (portabel, für das Auto-Update) und LinuxLab-Setup.exe samt .sha256.
# Aufruf aus dem Projektordner:  installer/release-bauen.sh <Ausgabeordner>
# Benötigt: .NET 10 SDK (App wird self-contained gebaut, Nutzer brauchen keine Runtime), NSIS (makensis), python3.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$(mkdir -p "${1:-$ROOT/release}" && cd "${1:-$ROOT/release}" && pwd)"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/src/LinuxLab/LinuxLab.csproj")"
PUB="$OUT/publish"; rm -rf "$PUB"
dotnet publish "$ROOT/src/LinuxLab/LinuxLab.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:EnableWindowsTargeting=true -o "$PUB"
rm -f "$PUB"/*.pdb
cp "$ROOT/installer/LIESMICH-App.txt" "$PUB/LIESMICH.txt"
cp "$ROOT/LICENSE" "$ROOT/THIRD-PARTY-NOTICES.txt" "$PUB/"
if python3 -c "import sys" >/dev/null 2>&1; then PY=python3
elif python -c "import sys" >/dev/null 2>&1; then PY=python
else echo "python3 fehlt" >&2; exit 1; fi
"$PY" - "$PUB" "$OUT" <<'PY'
import sys, zipfile, os
pub, out = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(os.path.join(out, 'LinuxLab-Windows.zip'), 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for f in ['LinuxLab.exe', 'LIESMICH.txt', 'LICENSE', 'THIRD-PARTY-NOTICES.txt']:
        z.write(os.path.join(pub, f), 'LinuxLab/' + f)
lic = open(os.path.join(pub, 'LICENSE'), encoding='utf-8').read().replace('\r\n', '\n').replace('\n', '\r\n')
open(os.path.join(pub, 'LICENSE-crlf.txt'), 'w', encoding='utf-8', newline='').write(lic)
PY
cp "$ROOT/src/LinuxLab/Ressourcen/app.ico" "$PUB/"
# NSIS 3.13 findet Dateien unter einem Windows-Pfad mit Leerzeichen nur mit Backslashes.
# Ein Bash-Pfad wie /d/APP DEV GROK/... wird sonst als „no files found“ abgelehnt.
winpfad() {
  if command -v cygpath >/dev/null 2>&1; then cygpath -w "$1"
  else printf '%s\n' "$1"
  fi
}
MAKENSIS="$(command -v makensis || true)"
if [ -z "$MAKENSIS" ]; then
  for kandidat in \
    "/c/Program Files (x86)/NSIS/makensis.exe" \
    "/c/Program Files/NSIS/makensis.exe"
  do
    if [ -f "$kandidat" ]; then MAKENSIS="$kandidat"; break; fi
  done
fi
if [ -z "$MAKENSIS" ]; then echo "makensis fehlt" >&2; exit 1; fi
"$(winpfad "$MAKENSIS")" -WX -V2 -DVERSION="$VERSION" \
  -DSRC="$(winpfad "$PUB")" -DOUT="$(winpfad "$OUT/LinuxLab-Setup.exe")" \
  "$(winpfad "$ROOT/installer/LinuxLab.nsi")"
cd "$OUT"
for f in LinuxLab-Windows.zip LinuxLab-Setup.exe; do sha256sum "$f" > "$f.sha256"; done
cat ./*.sha256
