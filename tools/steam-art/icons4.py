"""Ten flat symbol icons for the launcher (installer/app.ico): geometric, bold, no glows.
python tools/steam-art/icons4.py -> tools/steam-art/options/icons4.html; --use N writes installer/app.ico."""
import math
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "options", "icons4")
S = 1024

BLUE = (58, 102, 255)
NAVY = (14, 22, 52)
RED = (232, 52, 52)
WHITE = (244, 246, 250)
INK = (10, 12, 18)
STEEL = (34, 38, 48)


def P(pts):
    return [(x * S, y * S) for x, y in pts]


def ngon(n, cx, cy, r, rot=0.0):
    return [(cx + r * math.cos(rot + i * 2 * math.pi / n), cy + r * math.sin(rot + i * 2 * math.pi / n)) for i in range(n)]


def font(size, condensed=True):
    f = ImageFont.truetype(r"C:\Windows\Fonts\bahnschrift.ttf", size)
    try:
        f.set_variation_by_name("Bold Condensed" if condensed else "Bold")
    except Exception:
        pass
    return f


def text(d, s, cx, cy, size, fill, condensed=True):
    f = font(size, condensed)
    b = d.textbbox((0, 0), s, font=f)
    d.text((cx * S - (b[2] - b[0]) / 2 - b[0], cy * S - (b[3] - b[1]) / 2 - b[1]), s, font=f, fill=fill)


def canvas(bg):
    im = Image.new("RGBA", (S, S), bg + (255,))
    return im, ImageDraw.Draw(im)


def tile(im, radius=180):
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, S - 1, S - 1), radius=radius, fill=255)
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(im, (0, 0), m)
    return out


def star(cx, cy, r, inner=0.40, rot=-math.pi / 2):
    pts = []
    for i in range(10):
        rr = r if i % 2 == 0 else r * inner
        a = rot + i * math.pi / 5
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    return pts


# ---- the ten ---------------------------------------------------------------------------------------------

def s1():  # Wings: a geometric eagle-wing chevron with a star
    im, d = canvas(NAVY)
    for side in (-1, 1):
        for j in range(4):
            y = 0.40 + j * 0.085
            x0, x1 = 0.5 + side * 0.07, 0.5 + side * (0.44 - j * 0.07)
            d.polygon(P([(x0, y), (x1, y - 0.06 + j * 0.0), (x1 - side * 0.04, y + 0.045), (x0, y + 0.06)]), fill=WHITE if j % 2 == 0 else BLUE)
    d.polygon([(x * 1, y * 1) for x, y in star(S * 0.5, S * 0.42, S * 0.15)], fill=RED)
    d.polygon(P([(0.44, 0.60), (0.56, 0.60), (0.5, 0.78)]), fill=WHITE)
    return tile(im)


def s2():  # Crosshair of four chevrons around a dot
    im, d = canvas(INK)
    for k in range(4):
        a = k * math.pi / 2
        c, s = math.cos(a), math.sin(a)

        def r(x, y):
            return (S * (0.5 + x * c - y * s), S * (0.5 + x * s + y * c))
        d.polygon([r(-0.16, -0.40), r(0.0, -0.24), r(0.16, -0.40), r(0.16, -0.32), r(0.0, -0.16), r(-0.16, -0.32)], fill=BLUE if k % 2 == 0 else WHITE)
    d.ellipse(P([(0.46, 0.46), (0.54, 0.54)])[0] + P([(0.46, 0.46), (0.54, 0.54)])[1], fill=RED)
    return tile(im)


def s3():  # Hexagon badge, VR
    im, d = canvas(STEEL)
    d.polygon(ngon(6, S * 0.5, S * 0.5, S * 0.44, math.pi / 6), fill=BLUE)
    d.polygon(ngon(6, S * 0.5, S * 0.5, S * 0.37, math.pi / 6), fill=NAVY)
    text(d, "VR", 0.5, 0.5, 400, WHITE, condensed=False)
    return tile(im)


def s4():  # Round in negative space: a white rifle round cut out of a blue disk
    im, d = canvas(INK)
    d.ellipse((S * 0.08, S * 0.08, S * 0.92, S * 0.92), fill=BLUE)
    w = 0.13
    d.polygon(P([(0.5 - w, 0.82), (0.5 + w, 0.82), (0.5 + w, 0.46), (0.5 + w * 0.6, 0.40), (0.5 + w * 0.6, 0.35),
                 (0.5 + w * 0.5, 0.25), (0.5, 0.15), (0.5 - w * 0.5, 0.25), (0.5 - w * 0.6, 0.35), (0.5 - w * 0.6, 0.40), (0.5 - w, 0.46)]), fill=INK)
    d.rectangle(P([(0.5 - w - 0.02, 0.80), (0.5 + w + 0.02, 0.84)])[0] + P([(0.5 - w - 0.02, 0.80), (0.5 + w + 0.02, 0.84)])[1], fill=INK)
    d.rectangle(P([(0.5 - w, 0.33), (0.5 + w, 0.355)])[0] + P([(0.5 - w, 0.33), (0.5 + w, 0.355)])[1], fill=BLUE)
    return tile(im)


def s5():  # Team shield: blue and red halves, a white star
    im, d = canvas(INK)
    shield = [(0.16, 0.12), (0.84, 0.12), (0.84, 0.50), (0.5, 0.90), (0.16, 0.50)]
    d.polygon(P(shield), fill=WHITE)
    inner = [(0.5 + (x - 0.5) * 0.86, 0.5 + (y - 0.5) * 0.86) for x, y in shield]
    d.polygon(P(inner), fill=BLUE)
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).polygon(P(inner), fill=255)
    half = Image.new("L", (S, S), 0)
    ImageDraw.Draw(half).rectangle((S // 2, 0, S, S), fill=255)
    im.paste(Image.new("RGBA", (S, S), RED + (255,)), (0, 0), ImageChops.multiply(m, half))
    d = ImageDraw.Draw(im)
    d.polygon(star(S * 0.5, S * 0.45, S * 0.18), fill=WHITE)
    return tile(im)


def s6():  # Military star in a ring
    im, d = canvas(BLUE)
    d.ellipse((S * 0.10, S * 0.10, S * 0.90, S * 0.90), outline=WHITE, width=48)
    d.polygon(star(S * 0.5, S * 0.52, S * 0.30), fill=WHITE)
    d.rectangle((S * 0.06, S * 0.47, S * 0.30, S * 0.53), fill=WHITE)
    d.rectangle((S * 0.70, S * 0.47, S * 0.94, S * 0.53), fill=WHITE)
    return tile(im)


def s7():  # Rank chevrons
    im, d = canvas(NAVY)
    for j in range(3):
        y = 0.30 + j * 0.17
        d.polygon(P([(0.16, y + 0.10), (0.5, y - 0.08), (0.84, y + 0.10), (0.84, y + 0.21), (0.5, y + 0.03), (0.16, y + 0.21)]),
                  fill=WHITE if j < 2 else RED)
    return tile(im)


def s8():  # Diamond target
    im, d = canvas(INK)
    d.polygon(P([(0.5, 0.06), (0.94, 0.5), (0.5, 0.94), (0.06, 0.5)]), fill=BLUE)
    d.polygon(P([(0.5, 0.20), (0.80, 0.5), (0.5, 0.80), (0.20, 0.5)]), fill=INK)
    d.polygon(P([(0.5, 0.30), (0.70, 0.5), (0.5, 0.70), (0.30, 0.5)]), fill=WHITE)
    d.polygon(P([(0.5, 0.42), (0.58, 0.5), (0.5, 0.58), (0.42, 0.5)]), fill=RED)
    return tile(im)


def s9():  # Sharp V mark: two blades meeting, the gap a visor slit
    im, d = canvas(INK)
    d.polygon(P([(0.10, 0.18), (0.36, 0.18), (0.52, 0.66), (0.42, 0.86)]), fill=BLUE)
    d.polygon(P([(0.90, 0.18), (0.64, 0.18), (0.48, 0.66), (0.58, 0.86)]), fill=WHITE)
    d.polygon(P([(0.36, 0.18), (0.64, 0.18), (0.5, 0.36)]), fill=RED)
    return tile(im)


def s10():  # Visor: a VR headset reduced to one bar with a red slit, in a ring
    im, d = canvas(NAVY)
    d.ellipse((S * 0.08, S * 0.08, S * 0.92, S * 0.92), fill=BLUE)
    d.rounded_rectangle((S * 0.16, S * 0.36, S * 0.84, S * 0.64), radius=round(S * 0.11), fill=WHITE)
    d.rounded_rectangle((S * 0.26, S * 0.46, S * 0.74, S * 0.54), radius=round(S * 0.04), fill=INK)
    d.rounded_rectangle((S * 0.30, S * 0.48, S * 0.70, S * 0.52), radius=round(S * 0.02), fill=RED)
    d.polygon(P([(0.44, 0.64), (0.56, 0.64), (0.53, 0.58), (0.47, 0.58)]), fill=BLUE)
    return tile(im)


DESIGNS = [
    ("Wings", "Geometric eagle wings, red star", s1),
    ("Crosshair", "Four chevrons closing on a red dot", s2),
    ("Hex VR", "Bold VR in a hexagon", s3),
    ("Round", "A rifle round cut out of a blue disk", s4),
    ("Team shield", "Blue and red halves, white star", s5),
    ("Star", "Military star in a ring", s6),
    ("Chevrons", "Three rank chevrons, the last red", s7),
    ("Diamond", "A diamond target, red centre", s8),
    ("Blade V", "Two blades meeting in a V", s9),
    ("Visor", "A VR visor as one bar with a red slit", s10),
]


def render(i):
    return DESIGNS[i][2]().resize((256, 256), Image.LANCZOS)


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--use":
        im = render(int(sys.argv[2]) - 1)
        ico = os.path.join(ROOT, "installer", "app.ico")
        im.save(ico, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
        im.save(os.path.join(ROOT, "installer", "art", "icon.png"))
        print("wrote", ico)
        return
    os.makedirs(OUT, exist_ok=True)
    cells = []
    for i, (name, what, _) in enumerate(DESIGNS):
        im = render(i)
        im.save(os.path.join(OUT, f"{i + 1}.png"))
        for p in (32, 16):
            im.resize((p, p), Image.LANCZOS).save(os.path.join(OUT, f"{i + 1}_{p}.png"))
        cells.append(f'<div class=c><img class=big src="icons4/{i + 1}.png"><div class=row><img src="icons4/{i + 1}_32.png" width=32>'
                     f'<span class=lib><img src="icons4/{i + 1}_16.png" width=16> Ravenfield VR</span></div>'
                     f'<h2>{i + 1}. {name}</h2><p>{what}</p></div>')
    page = ("<!doctype html><meta charset=utf-8><title>Ravenfield VR symbol icons</title><style>"
            "body{background:#1b2838;color:#dfe3e6;font:15px Segoe UI,sans-serif;margin:24px}"
            ".g{display:grid;grid-template-columns:repeat(5,1fr);gap:28px}.big{width:100%;max-width:220px;display:block}"
            ".row{display:flex;gap:14px;align-items:center;margin:10px 0}.lib{background:#23262e;padding:4px 10px;display:flex;gap:8px;align-items:center}"
            "h2{margin:4px 0;font-size:18px}p{margin:0;color:#9aa4ad}</style>"
            "<h1>Ten symbols. Pick a number.</h1><div class=g>" + "".join(cells) + "</div>")
    open(os.path.join(HERE, "options", "icons4.html"), "w", encoding="utf-8").write(page)
    print("written")


if __name__ == "__main__":
    main()
