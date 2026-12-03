"""Ten icon designs for the launcher (installer/app.ico, the icon Steam shows for the library item).
python tools/steam-art/icons.py -> tools/steam-art/options/icons.html; python tools/steam-art/icons.py --use N writes installer/app.ico."""
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(__file__))
import make_art as m

S = 1024  # drawn large, scaled down
OUT = os.path.join(os.path.dirname(__file__), "options", "icons")
BLUE = (58, 102, 255)
BLUE_D = (30, 52, 150)
BLUE_L = (120, 150, 255)
RED = (222, 40, 40)
RED_D = (130, 18, 22)
BRASS = (214, 168, 74)
BRASS_D = (140, 98, 34)
BRASS_L = (250, 222, 150)
COPPER = (190, 104, 60)
INK = (14, 16, 22)


def P(pts, scale=S, dx=0, dy=0, rot=0.0, cx=0.5, cy=0.5):
    """Normalized points -> pixels, optionally turned about (cx, cy)."""
    c, s = math.cos(rot), math.sin(rot)
    out = []
    for x, y in pts:
        x, y = x - cx, y - cy
        x, y = x * c - y * s, x * s + y * c
        out.append(((x + cx + dx) * scale, (y + cy + dy) * scale))
    return out


def base(top, bottom, radius=0.2, border=None):
    """A rounded square with a top-to-bottom gradient."""
    grad = Image.new("RGB", (1, S))
    for y in range(S):
        t = y / (S - 1)
        grad.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    grad = grad.resize((S, S))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=round(S * radius), fill=255)
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    im.paste(grad, (0, 0), mask)
    if border:
        ImageDraw.Draw(im).rounded_rectangle((14, 14, S - 15, S - 15), radius=round(S * radius) - 14, outline=border, width=28)
    return im


def glow(im, shape_fn, color, blur=40):
    """A soft glow of a shape under what is drawn next."""
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    shape_fn(ImageDraw.Draw(g), color)
    g = g.filter(ImageFilter.GaussianBlur(blur))
    im.alpha_composite(g)


def outlined(im, draw_fn, fill, edge, width):
    """A shape with an outline of its own outer edge."""
    mask = Image.new("L", (S, S), 0)
    draw_fn(ImageDraw.Draw(mask), 255)
    ring = mask.filter(ImageFilter.MaxFilter(width * 2 + 1))
    im.paste(Image.new("RGBA", (S, S), edge + (255,)), (0, 0), ring)
    im.paste(Image.new("RGBA", (S, S), fill + (255,)), (0, 0), mask)


def text(d, s, cx, cy, size, fill, stroke=0, stroke_fill=None):
    f = m.font(size)
    b = d.textbbox((0, 0), s, font=f, stroke_width=stroke)
    d.text((cx * S - (b[2] - b[0]) / 2 - b[0], cy * S - (b[3] - b[1]) / 2 - b[1]), s, font=f, fill=fill,
           stroke_width=stroke, stroke_fill=stroke_fill)


# ---- pieces --------------------------------------------------------------------------------------------

def rifle(d, rot, dx=0, dy=0, color=INK, scale=1.0, mirror=False):
    """An M4-like rifle side view, low-poly, centred on (0.5, 0.5) (mirror: the muzzle to the left)."""
    k = scale

    def q(pts):
        return P([(0.5 + ((1 - x if mirror else x) - 0.5) * k, 0.5 + (y - 0.5) * k) for x, y in pts], dx=dx, dy=dy, rot=rot)
    d.polygon(q([(0.06, 0.47), (0.24, 0.45), (0.24, 0.55), (0.10, 0.58), (0.06, 0.56)]), fill=color)   # stock
    d.polygon(q([(0.22, 0.47), (0.56, 0.46), (0.58, 0.53), (0.22, 0.54)]), fill=color)                 # receiver
    d.polygon(q([(0.30, 0.43), (0.50, 0.43), (0.50, 0.46), (0.30, 0.46)]), fill=color)                 # rail / sight
    d.polygon(q([(0.32, 0.53), (0.38, 0.53), (0.36, 0.64), (0.30, 0.63)]), fill=color)                 # grip
    d.polygon(q([(0.42, 0.53), (0.49, 0.53), (0.51, 0.66), (0.45, 0.67)]), fill=color)                 # magazine
    d.polygon(q([(0.56, 0.47), (0.78, 0.47), (0.78, 0.52), (0.56, 0.53)]), fill=color)                 # handguard
    d.polygon(q([(0.78, 0.485), (0.95, 0.485), (0.95, 0.505), (0.78, 0.505)]), fill=color)             # barrel
    d.polygon(q([(0.74, 0.43), (0.76, 0.43), (0.77, 0.47), (0.73, 0.47)]), fill=color)                 # front sight


def cartridge(d, cx, cy, h, rot=0.0):
    """A rifle round standing up: brass case, copper bullet, faceted like the game."""
    w = h * 0.24

    def q(pts):
        return P([(cx + x * w, cy + y * h) for x, y in pts], rot=rot, cx=cx, cy=cy)
    d.polygon(q([(-0.5, 0.5), (0.5, 0.5), (0.5, 0.05), (0.25, -0.08), (0.25, -0.18), (-0.25, -0.18), (-0.25, -0.08), (-0.5, 0.05)]), fill=BRASS)
    d.polygon(q([(0.05, 0.5), (0.5, 0.5), (0.5, 0.05), (0.25, -0.08), (0.25, -0.18), (0.05, -0.18)]), fill=BRASS_D)
    d.polygon(q([(-0.42, 0.45), (-0.25, 0.45), (-0.25, 0.0), (-0.42, 0.03)]), fill=BRASS_L)
    d.polygon(q([(-0.55, 0.5), (0.55, 0.5), (0.55, 0.56), (-0.55, 0.56)]), fill=BRASS_D)                  # rim
    d.polygon(q([(-0.25, -0.18), (0.25, -0.18), (0.22, -0.32), (0.0, -0.5), (-0.22, -0.32)]), fill=COPPER)  # bullet
    d.polygon(q([(0.0, -0.18), (0.25, -0.18), (0.22, -0.32), (0.0, -0.5)]), fill=(140, 70, 40))


def raven(d, dx=0, dy=0, scale=1.0, body=(26, 28, 36), eye=RED):
    """A low-poly raven head facing right, facets in three darks."""
    def q(pts):
        return P([(0.5 + (x - 0.5) * scale, 0.5 + (y - 0.5) * scale) for x, y in pts], dx=dx, dy=dy)
    A, B, C = body, tuple(min(255, v + 22) for v in body), tuple(min(255, v + 44) for v in body)
    d.polygon(q([(0.16, 0.92), (0.22, 0.52), (0.40, 0.56), (0.48, 0.92)]), fill=A)        # neck
    d.polygon(q([(0.22, 0.52), (0.30, 0.26), (0.48, 0.20), (0.40, 0.56)]), fill=B)        # back of head
    d.polygon(q([(0.48, 0.20), (0.62, 0.26), (0.60, 0.50), (0.40, 0.56)]), fill=C)        # crown
    d.polygon(q([(0.40, 0.56), (0.60, 0.50), (0.56, 0.74), (0.48, 0.92)]), fill=A)        # throat
    beak, beak_d = (92, 96, 110), (58, 62, 74)
    d.polygon(q([(0.60, 0.28), (0.98, 0.47), (0.60, 0.47)]), fill=beak)                    # upper beak
    d.polygon(q([(0.60, 0.47), (0.98, 0.47), (0.62, 0.58)]), fill=beak_d)                  # lower beak
    d.line(q([(0.60, 0.47), (0.98, 0.47)]), fill=INK, width=10)
    d.polygon(q([(0.45, 0.30), (0.57, 0.34), (0.51, 0.40), (0.42, 0.355)]), fill=(240, 240, 240))  # eye ring
    d.polygon(q([(0.47, 0.31), (0.55, 0.34), (0.50, 0.38), (0.44, 0.35)]), fill=eye)      # eye


def helmet(d, dx=0, dy=0, scale=1.0, shell=BLUE, visor=(80, 230, 255)):
    """The game's low-poly soldier helmet over a glowing VR visor."""
    def q(pts):
        return P([(0.5 + (x - 0.5) * scale, 0.5 + (y - 0.5) * scale) for x, y in pts], dx=dx, dy=dy)
    dark = tuple(round(v * 0.6) for v in shell)
    light = tuple(min(255, round(v * 1.35) + 20) for v in shell)
    skin = (232, 232, 236)
    d.polygon(q([(0.30, 0.50), (0.70, 0.50), (0.68, 0.80), (0.58, 0.88), (0.42, 0.88), (0.32, 0.80)]), fill=skin)   # face
    d.polygon(q([(0.50, 0.50), (0.70, 0.50), (0.68, 0.80), (0.58, 0.88), (0.50, 0.88)]), fill=(196, 196, 204))
    d.polygon(q([(0.14, 0.56), (0.20, 0.34), (0.34, 0.20), (0.50, 0.16), (0.50, 0.56)]), fill=shell)               # helmet
    d.polygon(q([(0.50, 0.16), (0.66, 0.20), (0.80, 0.34), (0.86, 0.56), (0.50, 0.56)]), fill=dark)
    d.polygon(q([(0.34, 0.20), (0.50, 0.16), (0.50, 0.36), (0.30, 0.40)]), fill=light)
    d.polygon(q([(0.10, 0.54), (0.90, 0.54), (0.88, 0.60), (0.12, 0.60)]), fill=dark)                               # brim
    d.polygon(q([(0.24, 0.62), (0.76, 0.62), (0.74, 0.74), (0.58, 0.76), (0.50, 0.71), (0.42, 0.76), (0.26, 0.74)]), fill=INK)  # goggles
    d.polygon(q([(0.28, 0.645), (0.47, 0.645), (0.46, 0.72), (0.29, 0.715)]), fill=visor)
    d.polygon(q([(0.53, 0.645), (0.72, 0.645), (0.71, 0.715), (0.54, 0.72)]), fill=visor)


def shield(d, fill, edge, dx=0, dy=0, scale=1.0):
    def q(pts):
        return P([(0.5 + (x - 0.5) * scale, 0.5 + (y - 0.5) * scale) for x, y in pts], dx=dx, dy=dy)
    pts = [(0.16, 0.14), (0.84, 0.14), (0.84, 0.52), (0.5, 0.92), (0.16, 0.52)]
    d.polygon(q(pts), fill=edge)
    d.polygon(q([(0.5 + (x - 0.5) * 0.86, 0.53 + (y - 0.53) * 0.86) for x, y in pts]), fill=fill)


# ---- the ten ---------------------------------------------------------------------------------------------

def d1():  # Raven head, red eye, blue night
    im = base((40, 62, 150), (10, 14, 34))
    glow(im, lambda d, c: d.polygon(P([(0.47, 0.31), (0.55, 0.34), (0.50, 0.38), (0.44, 0.35)]), fill=c), (255, 40, 40, 255), 30)
    d = ImageDraw.Draw(im)
    raven(d)
    return im


def d2():  # The soldier's helmet with VR goggles
    im = base((24, 30, 48), (8, 10, 16), border=BLUE)
    glow(im, lambda d, c: d.rectangle((260, 640, 760, 760), fill=c), (80, 230, 255, 200), 50)
    helmet(ImageDraw.Draw(im), dy=-0.02)
    return im


def d3():  # Crossed rifles over a blue disk
    im = base((30, 36, 52), (10, 12, 18))
    d = ImageDraw.Draw(im)
    d.ellipse((150, 150, S - 150, S - 150), fill=BLUE_D)
    d.ellipse((190, 190, S - 190, S - 190), fill=BLUE)
    outlined(im, lambda d, c: rifle(d, math.radians(-38), color=c, scale=1.0), INK, BLUE_D, 14)
    outlined(im, lambda d, c: rifle(d, math.radians(38), color=c, scale=1.0, mirror=True), INK, BLUE_D, 14)
    return im


def d4():  # Three rounds fanned out
    im = base((70, 30, 24), (16, 8, 8))
    glow(im, lambda d, c: d.ellipse((250, 300, 774, 860), fill=c), (255, 160, 60, 140), 80)
    d = ImageDraw.Draw(im)
    cartridge(d, 0.30, 0.56, 0.62, rot=math.radians(-18))
    cartridge(d, 0.70, 0.56, 0.62, rot=math.radians(18))
    cartridge(d, 0.50, 0.52, 0.70)
    return im


def d5():  # Scope reticle with a red dot
    im = base((22, 26, 34), (6, 8, 12))
    d = ImageDraw.Draw(im)
    d.ellipse((90, 90, S - 90, S - 90), fill=(18, 20, 26), outline=BLUE, width=48)
    d.ellipse((200, 200, S - 200, S - 200), outline=(70, 80, 100), width=10)
    for a, b in (((S / 2, 140), (S / 2, 420)), ((S / 2, 604), (S / 2, S - 140)), ((140, S / 2), (420, S / 2)), ((604, S / 2), (S - 140, S / 2))):
        d.line((a, b), fill=(230, 232, 240), width=26)
    glow(im, lambda d, c: d.ellipse((462, 462, 562, 562), fill=c), (255, 40, 40, 255), 30)
    d = ImageDraw.Draw(im)
    d.ellipse((472, 472, 552, 552), fill=RED)
    return im


def d6():  # Shield badge, blue vs red, VR
    im = base((28, 32, 44), (10, 12, 18))
    d = ImageDraw.Draw(im)
    shield(d, BLUE, (230, 232, 240))
    d.polygon(P([(0.5, 0.2), (0.78, 0.2), (0.78, 0.5), (0.5, 0.84)]), fill=RED)
    text(d, "VR", 0.5, 0.47, 330, (255, 255, 255), stroke=14, stroke_fill=INK)
    return im


def d7():  # VR headset with red and blue lenses
    im = base((50, 54, 66), (12, 14, 20))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((120, 300, S - 120, 720), radius=110, fill=INK)
    d.rounded_rectangle((150, 330, S - 150, 690), radius=90, fill=(40, 44, 56))
    d.polygon(P([(0.40, 0.70), (0.60, 0.70), (0.55, 0.62), (0.45, 0.62)]), fill=INK)  # nose cut
    glow(im, lambda d, c: (d.ellipse((210, 380, 480, 640), fill=(255, 50, 50, 230)), d.ellipse((544, 380, 814, 640), fill=(70, 110, 255, 230))), None, 40)
    d = ImageDraw.Draw(im)
    d.ellipse((220, 390, 470, 630), fill=RED)
    d.ellipse((554, 390, 804, 630), fill=BLUE)
    d.ellipse((260, 420, 340, 480), fill=(255, 170, 170))
    d.ellipse((594, 420, 674, 480), fill=(180, 200, 255))
    d.rectangle((120, 230, S - 120, 270), fill=INK)
    return im


def d8():  # Raven over the shield
    im = base((16, 18, 26), (4, 5, 8))
    d = ImageDraw.Draw(im)
    shield(d, BLUE_D, BLUE)
    raven(d, scale=0.78, dy=0.0, body=(14, 16, 22))
    return im


def d9():  # Explosion behind the helmet
    im = base((255, 170, 50), (150, 30, 10))
    d = ImageDraw.Draw(im)
    star = []
    for i in range(24):
        r = 0.48 if i % 2 == 0 else 0.30
        a = i * math.pi / 12
        star.append((0.5 + r * math.cos(a), 0.5 + r * math.sin(a)))
    d.polygon(P(star), fill=(255, 236, 140))
    d.polygon(P([(0.5 + (x - 0.5) * 0.6, 0.5 + (y - 0.5) * 0.6) for x, y in star]), fill=(255, 255, 230))
    helmet(d, scale=0.86, dy=0.03)
    return im


def d10():  # Red vs blue split with a rifle across
    im = base((0, 0, 0), (0, 0, 0))
    d = ImageDraw.Draw(im)
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=round(S * 0.2), fill=255)
    split = Image.new("RGBA", (S, S), BLUE + (255,))
    ImageDraw.Draw(split).polygon([(S, 0), (S, S), (0, S)], fill=RED + (255,))
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    im.paste(split, (0, 0), mask)
    d = ImageDraw.Draw(im)
    outlined(im, lambda d, c: rifle(d, math.radians(-45), color=c, scale=1.15), INK, (255, 255, 255), 18)
    return im


DESIGNS = [
    ("Raven", "A low-poly raven head with a red eye", d1),
    ("Helmet", "The game's blue helmet with glowing VR goggles", d2),
    ("Crossed rifles", "Two M4s crossed over a blue disk", d3),
    ("Rounds", "Three rifle rounds fanned out, warm glow", d4),
    ("Reticle", "Scope view with a red dot", d5),
    ("Shield", "Blue vs red badge with VR", d6),
    ("Headset", "A VR headset with a red and a blue lens", d7),
    ("Raven shield", "The raven on a blue shield", d8),
    ("Blast", "The helmet in front of an explosion", d9),
    ("Red vs blue", "The teams split, an M4 across", d10),
]


def render(i):
    return DESIGNS[i][2]().resize((256, 256), Image.LANCZOS)


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--use":
        im = render(int(sys.argv[2]) - 1)
        ico = os.path.join(m.ROOT, "installer", "app.ico")
        im.save(ico, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
        im.save(os.path.join(m.ROOT, "installer", "art", "icon.png"))
        print("wrote", ico)
        return
    os.makedirs(OUT, exist_ok=True)
    cells = []
    for i, (name, what, _) in enumerate(DESIGNS):
        im = render(i)
        im.save(os.path.join(OUT, f"{i + 1}.png"))
        for px in (32, 16):
            im.resize((px, px), Image.LANCZOS).save(os.path.join(OUT, f"{i + 1}_{px}.png"))
        cells.append(f'<div class=c><img class=big src="icons/{i + 1}.png"><div class=row><img src="icons/{i + 1}_32.png" width=32>'
                     f'<span class=lib><img src="icons/{i + 1}_16.png" width=16> Ravenfield VR</span></div>'
                     f'<h2>{i + 1}. {name}</h2><p>{what}</p></div>')
    page = ("<!doctype html><meta charset=utf-8><title>Ravenfield VR icon options</title><style>"
            "body{background:#1b2838;color:#dfe3e6;font:15px Segoe UI,sans-serif;margin:24px}"
            ".g{display:grid;grid-template-columns:repeat(5,1fr);gap:28px}.big{width:100%;max-width:220px;display:block}"
            ".row{display:flex;gap:14px;align-items:center;margin:10px 0}.lib{background:#23262e;padding:4px 10px;display:flex;gap:8px;align-items:center}"
            "h2{margin:4px 0;font-size:18px}p{margin:0;color:#9aa4ad}</style>"
            "<h1>Pick a number. Big, then 32 px and 16 px as in Steam's list.</h1><div class=g>" + "".join(cells) + "</div>")
    open(os.path.join(os.path.dirname(__file__), "options", "icons.html"), "w", encoding="utf-8").write(page)
    print("written")


if __name__ == "__main__":
    main()
