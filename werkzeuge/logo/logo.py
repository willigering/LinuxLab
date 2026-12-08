"""LinuxLab-Logo: eckige Doppelrahmen-Kachel mit „LX“ (Linux-Orange außen, Eisblau innen, Anthrazit-Fläche).
Erzeugt: src/LinuxLab/Ressourcen/app.ico (16–256 px), werkzeuge/logo/linuxlab-logo.png (1024, mit Hintergrund)
und werkzeuge/logo/linuxlab-kachel.png (512, transparent).  Aufruf: python werkzeuge/logo/logo.py
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageFont

WURZEL = Path(__file__).resolve().parents[2]
SCHRIFT = WURZEL / "src/LinuxLab/Ressourcen/Schrift/JetBrainsMonoNL-Bold.ttf"
RAHMEN, LINIE, FLAECHE, TEXT, SCHATTEN = (242, 140, 40), (207, 230, 242), (24, 22, 20), (226, 222, 216), (110, 60, 16)
GITTER = (40, 32, 24)


def kachel(groesse, innenlinie=True, schatten=True):
    """Die Kachel allein (transparent), quadratisch, ohne runde Ecken."""
    s = 4  # supersampling
    g = groesse * s
    bild = Image.new("RGBA", (g, g), (0, 0, 0, 0))
    d = ImageDraw.Draw(bild)
    rand = max(1, round(g * 0.075))
    d.rectangle([0, 0, g - 1, g - 1], fill=RAHMEN)
    d.rectangle([rand, rand, g - 1 - rand, g - 1 - rand], fill=FLAECHE)
    if innenlinie:
        abstand = rand + max(1, round(g * 0.035))
        linie = max(1, round(g * 0.022))
        d.rectangle([abstand, abstand, g - 1 - abstand, g - 1 - abstand], outline=LINIE + (180,), width=linie)
    schrift = ImageFont.truetype(str(SCHRIFT), round(g * 0.40))
    text = "LX"
    links, oben, rechts, unten = d.textbbox((0, 0), text, font=schrift)
    x = (g - (rechts - links)) / 2 - links
    y = (g - (unten - oben)) / 2 - oben
    if schatten:
        versatz = max(1, round(g * 0.018))
        d.text((x + versatz, y + versatz), text, font=schrift, fill=SCHATTEN + (255,))
    d.text((x, y), text, font=schrift, fill=TEXT + (255,))
    return bild.resize((groesse, groesse), Image.LANCZOS)


def mit_hintergrund(groesse=1024):
    """Großes Logo wie das Bild der anderen Labs: dunkler Grund mit feinem Raster, leichtes Leuchten, Kachel in der Mitte."""
    bild = Image.new("RGBA", (groesse, groesse), (14, 13, 12, 255))
    d = ImageDraw.Draw(bild)
    schritt = groesse // 32
    for i in range(0, groesse, schritt):
        d.line([(i, 0), (i, groesse)], fill=GITTER + (255,), width=1)
        d.line([(0, i), (groesse, i)], fill=GITTER + (255,), width=1)
    k = round(groesse * 0.56)
    glow = Image.new("RGBA", (groesse, groesse), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    m = (groesse - k) // 2
    gd.rectangle([m - 30, m - 30, m + k + 30, m + k + 30], fill=RAHMEN + (70,))
    glow = glow.filter(ImageFilter.GaussianBlur(groesse * 0.06))
    bild = Image.alpha_composite(bild, glow)
    bild.alpha_composite(kachel(k), (m, m))
    return bild


def main():
    logo = WURZEL / "werkzeuge/logo"
    mit_hintergrund().convert("RGB").save(logo / "linuxlab-logo.png")
    kachel(512).save(logo / "linuxlab-kachel.png")
    groessen = [16, 24, 32, 48, 64, 128, 256]
    bilder = [kachel(n, innenlinie=n >= 32, schatten=n >= 48) for n in groessen]
    bilder[-1].save(WURZEL / "src/LinuxLab/Ressourcen/app.ico", format="ICO", sizes=[(n, n) for n in groessen],
                    append_images=bilder[:-1])
    print("ok")


if __name__ == "__main__":
    main()
