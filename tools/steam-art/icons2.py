"""Ten more icon designs, cut from the game's own footage (tools/steam-art/icon-src: trailer and take frames).
python tools/steam-art/icons2.py -> tools/steam-art/options/icons2.html; --use N writes installer/app.ico."""
import os
import sys

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SRC = os.path.join(HERE, "icon-src")
OUT = os.path.join(HERE, "options", "icons2")
OFFICIAL = r"C:\Program Files (x86)\Steam\appcache\librarycache\636480\library_hero.jpg"

# (file, centre x, centre y as parts of the frame, side as a part of the frame's height, name, what)
DESIGNS = [
    ("v70.png", 0.30, 0.47, 0.80, "Aim", "Blue soldier shouldering his rifle in the forest"),
    ("v10.png", 0.46, 0.36, 0.62, "Face off", "A red soldier right in your face"),
    ("v19.png", 0.62, 0.60, 0.62, "Brass", "Rifle up in the canyon, brass flying past"),
    ("v105.png", 0.33, 0.52, 0.96, "Air support", "Blue soldier with an RPG, the gunship behind"),
    ("v58.png", 0.36, 0.60, 0.78, "Duel", "A red soldier aiming at a blue one by the cliff"),
    ("tank.jpg", 0.52, 0.48, 0.60, "Tank kill", "A tank going up in flames"),
    ("v100.png", 0.50, 0.50, 0.42, "Chopper down", "The helicopter hit by your rocket"),
    ("car.png", 0.17, 0.42, 0.74, "Jeep M4", "Scoped M4 over the jeep's dash"),
    ("v51.png", 0.20, 0.47, 0.84, "Night sights", "Pistol with glowing sights in your gloved hand"),
    (OFFICIAL, 0.47, 0.42, 0.78, "Squad", "The two blue soldiers from Ravenfield's own art"),
]


def make(i, size=256):
    f, cx, cy, side, _, _ = DESIGNS[i]
    im = Image.open(f if os.path.isabs(f) else os.path.join(SRC, f)).convert("RGB")
    if f == "car.png":
        im = im.crop((80, 0, im.width, im.height))  # the game's HUD on the left edge
    s = round(im.height * side)
    x = min(max(0, round(im.width * cx - s / 2)), im.width - s)
    y = min(max(0, round(im.height * cy - s / 2)), im.height - s)
    im = im.crop((x, y, x + s, y + s)).resize((size * 2, size * 2), Image.LANCZOS)
    im = ImageEnhance.Color(im).enhance(1.25)
    im = ImageEnhance.Contrast(im).enhance(1.15)
    im = im.filter(ImageFilter.UnsharpMask(radius=2, percent=60, threshold=2))
    # vignette, so the edge reads against Steam's dark list
    v = Image.new("L", im.size, 0)
    ImageDraw.Draw(v).ellipse((-size * 0.35, -size * 0.35, size * 2.35, size * 2.35), fill=255)
    v = v.filter(ImageFilter.GaussianBlur(size * 0.25))
    im = Image.composite(im, Image.new("RGB", im.size, (0, 0, 0)), v)
    return im.resize((size, size), Image.LANCZOS)


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--use":
        im = make(int(sys.argv[2]) - 1)
        ico = os.path.join(ROOT, "installer", "app.ico")
        im.save(ico, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
        im.save(os.path.join(ROOT, "installer", "art", "icon.png"))
        print("wrote", ico)
        return
    os.makedirs(OUT, exist_ok=True)
    cells = []
    for i, (_, _, _, _, name, what) in enumerate(DESIGNS):
        im = make(i)
        im.save(os.path.join(OUT, f"{i + 1}.png"))
        for px in (32, 16):
            im.resize((px, px), Image.LANCZOS).save(os.path.join(OUT, f"{i + 1}_{px}.png"))
        cells.append(f'<div class=c><img class=big src="icons2/{i + 1}.png"><div class=row><img src="icons2/{i + 1}_32.png" width=32>'
                     f'<span class=lib><img src="icons2/{i + 1}_16.png" width=16> Ravenfield VR</span></div>'
                     f'<h2>{i + 1}. {name}</h2><p>{what}</p></div>')
    page = ("<!doctype html><meta charset=utf-8><title>Ravenfield VR icon options 2</title><style>"
            "body{background:#1b2838;color:#dfe3e6;font:15px Segoe UI,sans-serif;margin:24px}"
            ".g{display:grid;grid-template-columns:repeat(5,1fr);gap:28px}.big{width:100%;max-width:220px;display:block}"
            ".row{display:flex;gap:14px;align-items:center;margin:10px 0}.lib{background:#23262e;padding:4px 10px;display:flex;gap:8px;align-items:center}"
            "h2{margin:4px 0;font-size:18px}p{margin:0;color:#9aa4ad}</style>"
            "<h1>Ten more, cut from the game itself. Pick a number.</h1><div class=g>" + "".join(cells) + "</div>")
    open(os.path.join(HERE, "options", "icons2.html"), "w", encoding="utf-8").write(page)
    print("written")


if __name__ == "__main__":
    main()
