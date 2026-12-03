"""Ten hand-drawn emblem icons for the launcher (installer/app.ico): lit, outlined, glowing.
python tools/steam-art/icons3.py -> tools/steam-art/options/icons3.html; --use N writes installer/app.ico."""
import math
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "options", "icons3")
S = 1024

BLUE = (58, 102, 255)
RED = (230, 40, 40)
INK = (8, 9, 14)


# ---- drawing kit ---------------------------------------------------------------------------------------

def px(pts, cx=0.5, cy=0.5, k=1.0, rot=0.0, dx=0.0, dy=0.0, mirror=False):
    c, s = math.cos(rot), math.sin(rot)
    out = []
    for x, y in pts:
        if mirror:
            x = 1 - x
        x, y = (x - 0.5) * k, (y - 0.5) * k
        x, y = x * c - y * s, x * s + y * c
        out.append(((x + cx + dx) * S, (y + cy + dy) * S))
    return out


def mask_of(draw_fn):
    m = Image.new("L", (S, S), 0)
    draw_fn(ImageDraw.Draw(m))
    return m


def gradient(c1, c2, angle=90.0, radial=False, center=(0.5, 0.5)):
    """A gradient picture: linear along angle (degrees, 90 = top to bottom) or radial from center."""
    if radial:
        g = Image.radial_gradient("L").resize((S * 2, S * 2))
        g = g.crop((round(S - center[0] * S), round(S - center[1] * S), round(2 * S - center[0] * S), round(2 * S - center[1] * S)))
    else:
        # made twice as big then turned and cut, so no corner is left unfilled by the turn
        g = Image.linear_gradient("L").resize((S * 2, S * 2)).rotate(90 - angle, resample=Image.BICUBIC)
        g = g.crop((S // 2, S // 2, S // 2 + S, S // 2 + S))
    a = Image.new("RGBA", (S, S), c1 + (255,) if len(c1) == 3 else c1)
    b = Image.new("RGBA", (S, S), c2 + (255,) if len(c2) == 3 else c2)
    return Image.composite(b, a, g)


def fill(im, m, paint):
    """Paint (a colour or a picture) through mask m."""
    if isinstance(paint, tuple):
        paint = Image.new("RGBA", (S, S), paint + (255,) if len(paint) == 3 else paint)
    # blended over what is there (a paste would replace it, alpha and all: see-through shading became holes)
    layer = paint.copy()
    layer.putalpha(ImageChops.multiply(paint.getchannel("A"), m))
    im.alpha_composite(layer)


def grow(m, r):
    return m.filter(ImageFilter.MaxFilter(r * 2 + 1)) if r > 0 else m


def shadow(im, m, off=(0, 18), blur=26, alpha=170):
    sh = m.filter(ImageFilter.GaussianBlur(blur)).point(lambda v: v * alpha // 255)
    sh = ImageChops.offset(sh, off[0], off[1])
    fill(im, sh, (0, 0, 0))


def glow(im, m, color, blur=40, strength=1.0):
    g = grow(m, 6).filter(ImageFilter.GaussianBlur(blur)).point(lambda v: min(255, int(v * strength)))
    fill(im, g, color)


def piece(im, m, paint, outline=None, width=0, drop=True):
    """A shape: soft shadow, outline ring, then the paint."""
    if drop:
        shadow(im, grow(m, width))
    if outline:
        fill(im, grow(m, width), outline)
    fill(im, m, paint)


def font(size, name="impact.ttf"):
    for n in (name, "bahnschrift.ttf", "arialbd.ttf"):
        try:
            f = ImageFont.truetype(os.path.join(r"C:\Windows\Fonts", n), size)
            if n == "bahnschrift.ttf":
                try:
                    f.set_variation_by_name("Bold Condensed")
                except Exception:
                    pass
            return f
        except OSError:
            continue
    return ImageFont.load_default()


def text_mask(s, cx, cy, size, name="impact.ttf"):
    f = font(size, name)
    m = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(m)
    b = d.textbbox((0, 0), s, font=f)
    d.text((cx * S - (b[2] - b[0]) / 2 - b[0], cy * S - (b[3] - b[1]) / 2 - b[1]), s, font=f, fill=255)
    return m


def chrome(top=(255, 255, 255), mid=(150, 160, 180), low=(250, 250, 255)):
    """A metal look: bright, a dark band across the middle, bright again."""
    g = Image.new("RGBA", (1, S))
    for y in range(S):
        t = y / (S - 1)
        if t < 0.5:
            c = [round(a + (b - a) * (t / 0.5) ** 1.5) for a, b in zip(top, mid)]
        else:
            c = [round(a + (b - a) * ((t - 0.5) / 0.5)) for a, b in zip((40, 44, 60), low)]
        g.putpixel((0, y), tuple(c) + (255,))
    return g.resize((S, S))


def tile(top, bottom, radial_color=None):
    """The rounded icon tile."""
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    m = mask_of(lambda d: d.rounded_rectangle((0, 0, S - 1, S - 1), radius=190, fill=255))
    bg = gradient(top, bottom)
    if radial_color:
        r = gradient(radial_color, bottom, radial=True, center=(0.5, 0.42))
        bg = Image.blend(bg, r, 0.75)
    fill(im, m, bg)
    # a thin inner bevel
    ring = ImageChops.subtract(m, mask_of(lambda d: d.rounded_rectangle((10, 10, S - 11, S - 11), radius=180, fill=255)))
    fill(im, ring, (255, 255, 255, 60))
    return im, m


def clip(im, m):
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(im, (0, 0), m)
    return out


# ---- shapes --------------------------------------------------------------------------------------------

RAVEN = [(0.18, 0.97), (0.21, 0.66), (0.23, 0.46), (0.30, 0.31), (0.42, 0.22), (0.55, 0.22), (0.64, 0.28),
         (0.78, 0.34), (0.92, 0.42), (0.985, 0.49), (0.95, 0.53), (0.80, 0.535), (0.66, 0.56), (0.62, 0.63),
         (0.585, 0.69), (0.625, 0.735), (0.55, 0.77), (0.59, 0.83), (0.50, 0.85), (0.53, 0.915), (0.44, 0.93), (0.42, 0.97)]
BEAK = [(0.64, 0.28), (0.78, 0.34), (0.92, 0.42), (0.985, 0.49), (0.95, 0.53), (0.80, 0.535), (0.66, 0.56), (0.62, 0.42)]
EYE = (0.50, 0.36)


def raven(im, cx=0.5, cy=0.5, k=1.0, rim=BLUE, eye=RED, mirror=False):
    m = mask_of(lambda d: d.polygon(px(RAVEN, cx, cy, k, mirror=mirror), fill=255))
    piece(im, m, (0, 0, 0), outline=rim, width=14)
    body = gradient((52, 56, 72), (6, 7, 10), angle=70)
    fill(im, m, body)
    # feather facets
    for a, b, c in [((0.30, 0.31), (0.42, 0.22), (0.38, 0.50)), ((0.23, 0.46), (0.30, 0.31), (0.38, 0.50)),
                    ((0.21, 0.66), (0.38, 0.50), (0.50, 0.70)), ((0.42, 0.22), (0.55, 0.22), (0.50, 0.44))]:
        fm = mask_of(lambda d: d.polygon(px([a, b, c], cx, cy, k, mirror=mirror), fill=255))
        fill(im, fm, (255, 255, 255, 22))
    bm = mask_of(lambda d: d.polygon(px(BEAK, cx, cy, k, mirror=mirror), fill=255))
    fill(im, bm, gradient((120, 126, 146), (30, 32, 42), angle=95))
    lip = mask_of(lambda d: d.line(px([(0.66, 0.505), (0.94, 0.49)], cx, cy, k, mirror=mirror), fill=255, width=round(10 * k)))
    fill(im, lip, (0, 0, 0))
    em = mask_of(lambda d: d.ellipse([(x - 22 * k, y - 22 * k) if i == 0 else (x + 22 * k, y + 22 * k)
                                       for i, (x, y) in enumerate(px([EYE, EYE], cx, cy, k, mirror=mirror))], fill=255))
    glow(im, em, eye, blur=30, strength=2.0)
    fill(im, em, eye)
    hl = mask_of(lambda d: d.ellipse([(x - 7 * k, y - 9 * k) if i == 0 else (x + 3 * k, y + 1 * k)
                                       for i, (x, y) in enumerate(px([EYE, EYE], cx, cy, k, mirror=mirror))], fill=255))
    fill(im, hl, (255, 230, 230))


def rifle_mask(cx=0.5, cy=0.5, k=1.0, rot=0.0, mirror=False):
    parts = [
        [(0.04, 0.46), (0.22, 0.44), (0.24, 0.47), (0.24, 0.55), (0.12, 0.585), (0.05, 0.575)],   # stock
        [(0.22, 0.465), (0.57, 0.455), (0.585, 0.535), (0.22, 0.545)],                           # receiver
        [(0.27, 0.43), (0.53, 0.43), (0.53, 0.455), (0.27, 0.455)],                              # rail
        [(0.33, 0.535), (0.39, 0.535), (0.37, 0.65), (0.31, 0.64)],                              # grip
        [(0.425, 0.535), (0.495, 0.535), (0.52, 0.675), (0.455, 0.685)],                         # magazine
        [(0.57, 0.462), (0.80, 0.462), (0.80, 0.528), (0.57, 0.535)],                            # handguard
        [(0.80, 0.482), (0.965, 0.482), (0.965, 0.508), (0.80, 0.508)],                          # barrel
        [(0.755, 0.415), (0.775, 0.415), (0.785, 0.462), (0.745, 0.462)],                        # front sight
        [(0.34, 0.395), (0.46, 0.395), (0.46, 0.43), (0.34, 0.43)],                              # optic
    ]
    return mask_of(lambda d: [d.polygon(px(p, cx, cy, k, rot, mirror=mirror), fill=255) for p in parts])


def rifle(im, cx=0.5, cy=0.5, k=1.0, rot=0.0, mirror=False, outline=(255, 255, 255), width=12):
    m = rifle_mask(cx, cy, k, rot, mirror)
    piece(im, m, gradient((70, 74, 86), (14, 15, 20), angle=90 + math.degrees(rot)), outline=outline, width=width)


def cartridge_mask(cx, cy, h, rot=0.0):
    w = 0.24
    pts_case = [(-0.5, 0.5), (0.5, 0.5), (0.5, 0.04), (0.26, -0.09), (0.26, -0.18), (-0.26, -0.18), (-0.26, -0.09), (-0.5, 0.04)]
    pts_bul = [(-0.26, -0.18), (0.26, -0.18), (0.22, -0.33), (0.10, -0.45), (0.0, -0.5), (-0.10, -0.45), (-0.22, -0.33)]
    pts_rim = [(-0.56, 0.47), (0.56, 0.47), (0.56, 0.56), (-0.56, 0.56)]

    def q(p):
        c, s = math.cos(rot), math.sin(rot)
        return [((cx + (x * w * c - y * s) * h) * S, (cy + (x * w * s + y * c) * h) * S) for x, y in p]
    return (mask_of(lambda d: d.polygon(q(pts_case), fill=255)), mask_of(lambda d: d.polygon(q(pts_bul), fill=255)),
            mask_of(lambda d: d.polygon(q(pts_rim), fill=255)))


def cartridge(im, cx, cy, h, rot=0.0, outline=INK, width=10):
    case, bul, rim = cartridge_mask(cx, cy, h, rot)
    allm = ImageChops.lighter(ImageChops.lighter(case, bul), rim)
    shadow(im, grow(allm, width))
    fill(im, grow(allm, width), outline)
    metal = Image.new("RGBA", (S, S))
    # brass: bright stripe left of centre, dark right
    g = Image.new("L", (S, 1))
    for x in range(S):
        t = x / (S - 1)
        g.putpixel((x, 0), 255 - int(255 * abs(math.sin(t * math.pi * 3))))
    metal = Image.composite(Image.new("RGBA", (S, S), (255, 226, 150, 255)), Image.new("RGBA", (S, S), (150, 104, 36, 255)), g.resize((S, S)))
    metal = metal.rotate(-math.degrees(rot), center=(cx * S, cy * S))
    fill(im, case, gradient((246, 200, 100), (156, 108, 38), angle=0 + math.degrees(rot)))
    fill(im, rim, (120, 84, 30))
    fill(im, bul, gradient((240, 150, 100), (130, 60, 36), angle=0 + math.degrees(rot)))
    # one bright highlight line along the left of the case
    c, s = math.cos(rot), math.sin(rot)
    w = 0.24
    p = [(-0.34, 0.42), (-0.34, 0.0)]
    q = [((cx + (x * w * c - y * s) * h) * S, (cy + (x * w * s + y * c) * h) * S) for x, y in p]
    fill(im, mask_of(lambda d: d.line(q, fill=255, width=round(S * h * 0.035))), (255, 250, 220, 200))


def helmet(im, cx=0.5, cy=0.5, k=1.0, shell=BLUE, visor_top=(255, 170, 60), visor_bottom=(120, 30, 160)):
    dome = [(0.14, 0.58), (0.17, 0.40), (0.26, 0.26), (0.38, 0.18), (0.50, 0.155), (0.62, 0.18), (0.74, 0.26),
            (0.83, 0.40), (0.86, 0.58)]
    brim = [(0.08, 0.56), (0.92, 0.56), (0.90, 0.63), (0.10, 0.63)]
    face = [(0.28, 0.60), (0.72, 0.60), (0.70, 0.82), (0.60, 0.90), (0.40, 0.90), (0.30, 0.82)]
    visor = [(0.20, 0.625), (0.80, 0.625), (0.77, 0.76), (0.58, 0.79), (0.50, 0.73), (0.42, 0.79), (0.23, 0.76)]
    allm = mask_of(lambda d: [d.polygon(px(p, cx, cy, k), fill=255) for p in (dome, brim, face, visor)])
    shadow(im, grow(allm, 14))
    fill(im, grow(allm, 14), INK)
    fill(im, mask_of(lambda d: d.polygon(px(face, cx, cy, k), fill=255)), gradient((236, 232, 228), (170, 160, 156)))
    dm = mask_of(lambda d: d.polygon(px(dome, cx, cy, k), fill=255))
    fill(im, dm, gradient(tuple(min(255, v + 70) for v in shell), tuple(v // 3 for v in shell), angle=60))
    for f in ([(0.26, 0.26), (0.38, 0.18), (0.50, 0.155), (0.46, 0.40), (0.30, 0.44)],
              [(0.62, 0.18), (0.74, 0.26), (0.83, 0.40), (0.86, 0.58), (0.60, 0.56)]):
        fill(im, mask_of(lambda d: d.polygon(px(f, cx, cy, k), fill=255)), (255, 255, 255, 40) if f[0][0] < 0.5 else (0, 0, 0, 70))
    fill(im, mask_of(lambda d: d.polygon(px(brim, cx, cy, k), fill=255)), gradient(tuple(v // 2 for v in shell), tuple(v // 4 for v in shell)))
    vm = mask_of(lambda d: d.polygon(px(visor, cx, cy, k), fill=255))
    glow(im, vm, visor_top, blur=36, strength=1.2)
    fill(im, mask_of(lambda d: d.polygon(px(visor, cx, cy, k), fill=255)), INK)
    inner = mask_of(lambda d: d.polygon(px([(0.5 + (x - 0.5) * 0.92, 0.70 + (y - 0.70) * 0.80) for x, y in visor], cx, cy, k), fill=255))
    fill(im, inner, gradient(visor_top, visor_bottom))
    streak = mask_of(lambda d: d.polygon(px([(0.26, 0.64), (0.36, 0.64), (0.30, 0.75), (0.24, 0.74)], cx, cy, k), fill=255))
    fill(im, ImageChops.multiply(streak, inner), (255, 255, 255, 150))


# ---- the ten ---------------------------------------------------------------------------------------------

def i1():  # Raven, red eye, blue burst
    im, m = tile((30, 50, 140), (4, 6, 16), radial_color=(70, 110, 255))
    raven(im, 0.46, 0.5, 0.98)
    return clip(im, m)


def i2():  # Helmet with a sunset-lit visor
    im, m = tile((60, 30, 20), (8, 6, 10), radial_color=(240, 110, 40))
    helmet(im, 0.5, 0.53, 1.02)
    return clip(im, m)


def i3():  # Raven crest over crossed rifles
    im, m = tile((20, 24, 36), (2, 3, 6), radial_color=(60, 80, 140))
    rifle(im, 0.5, 0.56, 1.12, math.radians(-40), outline=(200, 205, 220), width=10)
    rifle(im, 0.5, 0.56, 1.12, math.radians(40), mirror=True, outline=(200, 205, 220), width=10)
    raven(im, 0.47, 0.44, 0.66)
    return clip(im, m)


def i4():  # One big round with a tracer streak
    im, m = tile((90, 30, 10), (8, 4, 4), radial_color=(255, 120, 30))
    for i, a in enumerate((0.26, 0.38, 0.50)):
        streak = mask_of(lambda d: d.polygon([(S * 0.18, S * (a + 0.30)), (S * 0.62, S * (a - 0.06)), (S * 0.64, S * (a - 0.03)), (S * 0.20, S * (a + 0.34))], fill=255))
        glow(im, streak, (255, 180, 60), blur=30, strength=1.0)
        fill(im, streak, (255, 220, 140, 160))
    cartridge(im, 0.56, 0.48, 0.80, rot=math.radians(40))
    return clip(im, m)


def i5():  # Chrome VR on a red-blue split
    im, m = tile((0, 0, 0), (0, 0, 0))
    left = mask_of(lambda d: d.polygon([(0, 0), (S * 0.62, 0), (S * 0.38, S), (0, S)], fill=255))
    fill(im, ImageChops.multiply(left, m), gradient((80, 120, 255), (16, 30, 110)))
    right = ImageChops.subtract(m, left)
    fill(im, right, gradient((255, 80, 70), (110, 12, 16)))
    bar = mask_of(lambda d: d.polygon([(S * 0.60, 0), (S * 0.64, 0), (S * 0.40, S), (S * 0.36, S)], fill=255))
    fill(im, ImageChops.multiply(bar, m), (255, 255, 255, 230))
    t = text_mask("VR", 0.5, 0.52, 560)
    piece(im, t, chrome(), outline=INK, width=18)
    return clip(im, m)


def i6():  # Gold chevrons with VR
    im, m = tile((26, 30, 44), (4, 5, 8), radial_color=(50, 70, 130))
    for j in range(3):
        y = 0.52 + j * 0.13
        ch = mask_of(lambda d: d.polygon([(S * 0.18, S * (y - 0.02)), (S * 0.5, S * (y - 0.20)), (S * 0.82, S * (y - 0.02)),
                                          (S * 0.82, S * (y + 0.06)), (S * 0.5, S * (y - 0.12)), (S * 0.18, S * (y + 0.06))], fill=255))
        piece(im, ch, gradient((255, 230, 140), (170, 110, 30)), outline=INK, width=10)
    t = text_mask("VR", 0.5, 0.25, 300)
    piece(im, t, chrome(), outline=INK, width=14)
    return clip(im, m)


def i7():  # Frag grenade with a sparking fuse
    im, m = tile((30, 40, 20), (4, 6, 2), radial_color=(110, 140, 60))
    body = mask_of(lambda d: d.ellipse((S * 0.24, S * 0.30, S * 0.76, S * 0.90), fill=255))
    piece(im, body, gradient((140, 160, 80), (30, 40, 14), angle=60), outline=INK, width=14)
    for i in range(1, 5):  # segment grooves
        x = 0.24 + i * 0.104
        fill(im, ImageChops.multiply(mask_of(lambda d: d.line([(S * x, S * 0.30), (S * x, S * 0.90)], fill=255, width=14)), body), (0, 0, 0, 110))
    for j in range(1, 4):
        y = 0.30 + j * 0.15
        fill(im, ImageChops.multiply(mask_of(lambda d: d.line([(S * 0.2, S * y), (S * 0.8, S * y)], fill=255, width=14)), body), (0, 0, 0, 110))
    hl = mask_of(lambda d: d.ellipse((S * 0.32, S * 0.38, S * 0.44, S * 0.52), fill=255))
    fill(im, hl.filter(ImageFilter.GaussianBlur(16)), (255, 255, 230, 120))
    top = mask_of(lambda d: d.rectangle((S * 0.40, S * 0.20, S * 0.60, S * 0.33), fill=255))
    piece(im, top, gradient((190, 195, 205), (80, 84, 96)), outline=INK, width=12)
    lever = mask_of(lambda d: d.polygon([(S * 0.58, S * 0.22), (S * 0.66, S * 0.22), (S * 0.78, S * 0.62), (S * 0.72, S * 0.64)], fill=255))
    piece(im, lever, gradient((200, 205, 215), (90, 94, 106)), outline=INK, width=10)
    ring = mask_of(lambda d: d.ellipse((S * 0.24, S * 0.12, S * 0.42, S * 0.30), outline=255, width=26))
    piece(im, ring, gradient((230, 232, 240), (120, 124, 136)), outline=INK, width=8)
    spark = mask_of(lambda d: d.ellipse((S * 0.70, S * 0.08, S * 0.84, S * 0.22), fill=255))
    glow(im, spark, (255, 200, 80), blur=40, strength=2.0)
    star = []
    for i in range(16):
        r = 0.09 if i % 2 == 0 else 0.03
        a = i * math.pi / 8
        star.append((S * (0.77 + r * math.cos(a)), S * (0.15 + r * math.sin(a))))
    fill(im, mask_of(lambda d: d.polygon(star, fill=255)), (255, 250, 210))
    return clip(im, m)


def i8():  # Reticle over the raven
    im, m = tile((60, 10, 12), (6, 2, 2), radial_color=(170, 30, 30))
    raven(im, 0.47, 0.5, 0.92, rim=(255, 90, 80), eye=(255, 240, 120))
    ring = mask_of(lambda d: d.ellipse((S * 0.10, S * 0.10, S * 0.90, S * 0.90), outline=255, width=30))
    cross = mask_of(lambda d: [d.line(seg, fill=255, width=22) for seg in (
        [(S * 0.5, S * 0.04), (S * 0.5, S * 0.28)], [(S * 0.5, S * 0.72), (S * 0.5, S * 0.96)],
        [(S * 0.04, S * 0.5), (S * 0.28, S * 0.5)], [(S * 0.72, S * 0.5), (S * 0.96, S * 0.5)])])
    rc = ImageChops.lighter(ring, cross)
    glow(im, rc, (255, 255, 255), blur=18, strength=0.6)
    piece(im, rc, (245, 245, 250), outline=INK, width=8, drop=False)
    return clip(im, m)


def i9():  # Dog tag stamped RAVENFIELD VR
    im, m = tile((24, 28, 40), (4, 5, 8), radial_color=(60, 80, 150))
    for i in range(12):  # chain
        a = math.radians(200 + i * 12)
        x, y = 0.5 + 0.40 * math.cos(a), 0.62 + 0.52 * math.sin(a)
        b = mask_of(lambda d: d.ellipse((S * (x - 0.025), S * (y - 0.025), S * (x + 0.025), S * (y + 0.025)), fill=255))
        piece(im, b, gradient((240, 240, 248), (110, 114, 126)), outline=INK, width=4, drop=False)
    tag = mask_of(lambda d: d.rounded_rectangle((S * 0.16, S * 0.26, S * 0.84, S * 0.80), radius=130, fill=255))
    tag = tag.rotate(-8, resample=Image.BICUBIC, center=(S * 0.5, S * 0.53))
    piece(im, tag, gradient((235, 238, 245), (120, 126, 140), angle=70), outline=INK, width=14)
    hole = mask_of(lambda d: d.ellipse((S * 0.22, S * 0.35, S * 0.30, S * 0.43), fill=255)).rotate(-8, center=(S * 0.5, S * 0.53))
    fill(im, hole, (20, 22, 30))
    t1 = text_mask("RAVENFIELD", 0.53, 0.48, 120).rotate(-8, resample=Image.BICUBIC, center=(S * 0.53, S * 0.53))
    t2 = text_mask("VR", 0.53, 0.64, 240).rotate(-8, resample=Image.BICUBIC, center=(S * 0.53, S * 0.53))
    for t in (t1, t2):
        fill(im, ImageChops.offset(t, 0, 5), (255, 255, 255, 180))   # stamped: a light lip below
        fill(im, t, (40, 44, 56))
    return clip(im, m)


def i10():  # Raven head over a blue helmet: the raven soldier
    im, m = tile((14, 20, 50), (2, 3, 8), radial_color=(40, 70, 200))
    helmet(im, 0.5, 0.60, 0.80, visor_top=(120, 240, 255), visor_bottom=(20, 60, 200))
    raven(im, 0.62, 0.30, 0.52, rim=(255, 255, 255))
    return clip(im, m)


def quest3(im, cx=0.5, cy=0.5, k=1.0, shade=0.6):
    """White Quest 3 style goggles, front view: rounded white shell, three dark sensor pills, grey strap."""
    def box(x0, y0, x1, y1):
        return ((cx + (x0 - 0.5) * k) * S, (cy + (y0 - 0.5) * k) * S, (cx + (x1 - 0.5) * k) * S, (cy + (y1 - 0.5) * k) * S)
    strap = mask_of(lambda d: d.rounded_rectangle(box(-0.04, 0.45, 1.04, 0.55), radius=round(30 * k), fill=255))
    piece(im, strap, gradient((150, 154, 164), (70, 74, 84)), outline=INK, width=10)
    body = mask_of(lambda d: d.rounded_rectangle(box(0.04, 0.31, 0.96, 0.69), radius=round(150 * k), fill=255))
    piece(im, body, gradient((255, 255, 255), (196, 200, 210), angle=80), outline=INK, width=14)
    rim = ImageChops.subtract(body, grow(mask_of(lambda d: d.rounded_rectangle(box(0.065, 0.335, 0.935, 0.665), radius=round(130 * k), fill=255)), 0))
    fill(im, rim, (170, 174, 186))
    for x in (0.24, 0.5, 0.76):
        pill = mask_of(lambda d: d.rounded_rectangle(box(x - 0.032, 0.40, x + 0.032, 0.60), radius=round(32 * k), fill=255))
        fill(im, pill, gradient((44, 48, 58), (8, 9, 12)))
        lens = mask_of(lambda d: d.ellipse(box(x - 0.016, 0.425, x + 0.016, 0.455), fill=255))
        fill(im, lens, (90, 110, 150))
    hl = mask_of(lambda d: d.rounded_rectangle(box(0.14, 0.345, 0.60, 0.37), radius=round(14 * k), fill=255))
    fill(im, hl, (255, 255, 255, 170))
    # in the shadow a little: darker toward the lower right
    sh = Image.linear_gradient("L").resize((S, S)).rotate(-35).point(lambda v: int(v * shade))
    fill(im, ImageChops.multiply(sh, grow(body, 14)), (0, 0, 0))


def i11():  # Dog tag over crossed M4s, white Quest 3 goggles behind in the shade
    im, m = tile((24, 28, 40), (4, 5, 8), radial_color=(60, 80, 150))
    rifle(im, 0.5, 0.50, 1.18, math.radians(-38), outline=(190, 196, 212), width=10)
    rifle(im, 0.5, 0.50, 1.18, math.radians(38), mirror=True, outline=(190, 196, 212), width=10)
    quest3(im, 0.5, 0.30, 0.80)
    c = (S * 0.5, S * 0.60)
    tag = mask_of(lambda d: d.rounded_rectangle((S * 0.18, S * 0.36, S * 0.82, S * 0.86), radius=120, fill=255)).rotate(-8, resample=Image.BICUBIC, center=c)
    piece(im, tag, gradient((235, 238, 245), (120, 126, 140), angle=70), outline=INK, width=14)
    hole = mask_of(lambda d: d.ellipse((S * 0.24, S * 0.44, S * 0.31, S * 0.51), fill=255)).rotate(-8, center=c)
    fill(im, hole, (20, 22, 30))
    t1 = text_mask("RAVENFIELD", 0.535, 0.565, 112).rotate(-8, resample=Image.BICUBIC, center=c)
    t2 = text_mask("VR", 0.535, 0.715, 220).rotate(-8, resample=Image.BICUBIC, center=c)
    for t in (t1, t2):
        fill(im, ImageChops.offset(t, 0, 5), (255, 255, 255, 180))
        fill(im, t, (40, 44, 56))
    return clip(im, m)


def quest3_compact(im, cx=0.5, cy=0.5, k=1.0, rot=0.0, shade=0.3):
    """The first, taller Quest 3 shape (the user liked it better than the wide one), optionally turned."""
    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    def box(x0, y0, x1, y1):
        return ((cx + (x0 - 0.5) * k) * S, (cy + (y0 - 0.5) * k) * S, (cx + (x1 - 0.5) * k) * S, (cy + (y1 - 0.5) * k) * S)
    body = mask_of(lambda d: d.rounded_rectangle(box(0.12, 0.22, 0.88, 0.76), radius=round(190 * k), fill=255))
    fill(layer, grow(body, 12), INK)
    fill(layer, body, gradient((255, 255, 255), (200, 204, 214), angle=80))
    inner = mask_of(lambda d: d.rounded_rectangle(box(0.155, 0.255, 0.845, 0.725), radius=round(165 * k), fill=255))
    fill(layer, ImageChops.subtract(body, inner), (172, 176, 188))
    for x in (0.27, 0.5, 0.73):
        pill = mask_of(lambda d: d.rounded_rectangle(box(x - 0.045, 0.36, x + 0.045, 0.62), radius=round(46 * k), fill=255))
        fill(layer, pill, (22, 24, 30))
        fill(layer, mask_of(lambda d: d.ellipse(box(x - 0.02, 0.40, x + 0.02, 0.44), fill=255)), (90, 110, 150))
    fill(layer, mask_of(lambda d: d.rounded_rectangle(box(0.22, 0.285, 0.56, 0.315), radius=round(16 * k), fill=255)), (255, 255, 255, 200))
    sh = Image.linear_gradient("L").resize((S, S)).rotate(-35).point(lambda v: int(v * shade))
    fill(layer, ImageChops.multiply(sh, grow(body, 12)), (0, 0, 0))
    layer = layer.rotate(-math.degrees(rot), resample=Image.BICUBIC, center=(cx * S, cy * S))
    shadow(im, layer.split()[3])
    im.alpha_composite(layer)


def i12():  # The raven wearing a Quest 3, crossed M4s behind
    im, m = tile((26, 34, 60), (5, 6, 10), radial_color=(54, 78, 150))
    rifle(im, 0.5, 0.52, 1.18, math.radians(-38), outline=(190, 196, 212), width=10)
    rifle(im, 0.5, 0.52, 1.18, math.radians(38), mirror=True, outline=(190, 196, 212), width=10)
    cx, cy, k = 0.44, 0.54, 0.92
    raven(im, cx, cy, k, rim=(230, 234, 245))
    # the head strap, round the back of the head, clipped to the head
    head = mask_of(lambda d: d.polygon(px(RAVEN, cx, cy, k), fill=255))
    strap = mask_of(lambda d: d.line(px([(0.18, 0.40), (0.52, 0.35)], cx, cy, k), fill=255, width=round(70 * k)))
    fill(im, ImageChops.multiply(strap, head), (30, 32, 40))
    edge = mask_of(lambda d: d.line(px([(0.18, 0.378), (0.52, 0.328)], cx, cy, k), fill=255, width=round(10 * k)))
    fill(im, ImageChops.multiply(edge, head), (90, 94, 108))
    ex, ey = px([(0.56, 0.355)], cx, cy, k)[0]
    quest3_compact(im, ex / S, ey / S, 0.40, rot=math.radians(8))
    return clip(im, m)


HALF_HEAD = [(0.50, 0.10), (0.62, 0.12), (0.74, 0.20), (0.81, 0.33), (0.83, 0.48), (0.79, 0.62), (0.72, 0.72),
             (0.76, 0.84), (0.66, 0.80), (0.64, 0.93), (0.56, 0.84), (0.50, 0.96)]


def raven_front(im, cx=0.5, cy=0.5, k=1.0, rim=(230, 234, 245)):
    """A raven facing the viewer: dark low-poly head, throat feathers, the beak pointing down at you."""
    full = HALF_HEAD + [(1 - x, y) for x, y in reversed(HALF_HEAD[:-1])]
    m = mask_of(lambda d: d.polygon(px(full, cx, cy, k), fill=255))
    piece(im, m, gradient((58, 62, 80), (8, 9, 12), angle=75), outline=rim, width=12)
    for f, a in (([(0.50, 0.10), (0.38, 0.12), (0.26, 0.20), (0.40, 0.40)], 30), ([(0.50, 0.10), (0.62, 0.12), (0.60, 0.40)], 14),
                 ([(0.19, 0.33), (0.17, 0.48), (0.30, 0.56)], 24), ([(0.81, 0.33), (0.83, 0.48), (0.70, 0.56)], -60),
                 ([(0.28, 0.72), (0.40, 0.66), (0.44, 0.84)], 18), ([(0.72, 0.72), (0.60, 0.66), (0.56, 0.84)], -50)):
        fm = mask_of(lambda d: d.polygon(px(f, cx, cy, k), fill=255))
        fill(im, fm, (255, 255, 255, a) if a > 0 else (0, 0, 0, -a))
    up = [(0.42, 0.55), (0.58, 0.55), (0.53, 0.80), (0.50, 0.90), (0.47, 0.80)]
    bm = mask_of(lambda d: d.polygon(px(up, cx, cy, k), fill=255))
    piece(im, bm, gradient((150, 156, 176), (40, 42, 54)), outline=INK, width=8, drop=True)
    fill(im, mask_of(lambda d: d.polygon(px([(0.50, 0.55), (0.58, 0.55), (0.53, 0.80), (0.50, 0.90)], cx, cy, k), fill=255)), (0, 0, 0, 70))
    fill(im, mask_of(lambda d: d.line(px([(0.50, 0.57), (0.50, 0.86)], cx, cy, k), fill=255, width=round(6 * k))), (230, 234, 245, 120))


def i13():  # The raven facing you in a Quest 3, crossed M4s behind
    im, m = tile((26, 34, 60), (5, 6, 10), radial_color=(54, 78, 150))
    rifle(im, 0.5, 0.55, 1.18, math.radians(-38), outline=(190, 196, 212), width=10)
    rifle(im, 0.5, 0.55, 1.18, math.radians(38), mirror=True, outline=(190, 196, 212), width=10)
    cx, cy, k = 0.5, 0.5, 0.86
    raven_front(im, cx, cy, k)
    head = mask_of(lambda d: d.polygon(px(HALF_HEAD + [(1 - x, y) for x, y in reversed(HALF_HEAD[:-1])], cx, cy, k), fill=255))
    strap = mask_of(lambda d: d.rectangle(px([(0.0, 0.36), (1.0, 0.46)], cx, cy, k)[0] + px([(0.0, 0.36), (1.0, 0.46)], cx, cy, k)[1], fill=255))
    fill(im, ImageChops.multiply(strap, head), (34, 36, 46))
    hx, hy = px([(0.5, 0.41)], cx, cy, k)[0]
    quest3_compact(im, hx / S, hy / S, 0.66)
    return clip(im, m)


def eagle_soldier(im, cx=0.5, cy=0.5, k=1.0):
    """The game's blue Eagle soldier from the front: low-poly helmet, pale face, blue uniform and vest."""
    def P2(pts):
        return px(pts, cx, cy, k)

    def poly(pts):
        return mask_of(lambda d: d.polygon(P2(pts), fill=255))
    torso = [(0.08, 1.02), (0.12, 0.84), (0.24, 0.76), (0.40, 0.72), (0.60, 0.72), (0.76, 0.76), (0.88, 0.84), (0.92, 1.02)]
    neck = [(0.42, 0.62), (0.58, 0.62), (0.60, 0.76), (0.40, 0.76)]
    face = [(0.33, 0.40), (0.67, 0.40), (0.68, 0.58), (0.62, 0.68), (0.54, 0.72), (0.46, 0.72), (0.38, 0.68), (0.32, 0.58)]
    dome = [(0.24, 0.42), (0.27, 0.27), (0.36, 0.17), (0.50, 0.13), (0.64, 0.17), (0.73, 0.27), (0.76, 0.42)]
    brim = [(0.21, 0.40), (0.79, 0.40), (0.77, 0.46), (0.23, 0.46)]
    vest = [(0.32, 1.02), (0.33, 0.84), (0.42, 0.80), (0.45, 0.88), (0.55, 0.88), (0.58, 0.80), (0.67, 0.84), (0.68, 1.02)]
    allm = mask_of(lambda d: [d.polygon(P2(p), fill=255) for p in (torso, neck, face, dome, brim)])
    shadow(im, grow(allm, 14))
    fill(im, grow(allm, 14), INK)
    blue_hi, blue, blue_lo = (110, 140, 255), (52, 82, 230), (24, 36, 130)
    fill(im, poly(torso), gradient(blue, blue_lo))
    fill(im, poly([(0.08, 1.02), (0.12, 0.84), (0.24, 0.76), (0.28, 0.80), (0.26, 1.02)]), (255, 255, 255, 26))
    fill(im, poly(vest), gradient((70, 66, 58), (30, 28, 26)))
    for y in (0.90, 0.96):
        fill(im, poly([(0.35, y), (0.65, y), (0.65, y + 0.025), (0.35, y + 0.025)]), (0, 0, 0, 90))
    fill(im, poly(neck), gradient((210, 206, 204), (150, 144, 142)))
    fill(im, poly(face), gradient((240, 236, 232), (186, 178, 174)))
    fill(im, poly([(0.50, 0.40), (0.67, 0.40), (0.68, 0.58), (0.62, 0.68), (0.54, 0.72), (0.50, 0.72)]), (0, 0, 0, 18))
    fill(im, mask_of(lambda d: d.line(P2([(0.45, 0.645), (0.55, 0.645)]), fill=255, width=round(9 * k))), (120, 100, 96))
    fill(im, poly(dome), gradient(blue_hi, (34, 54, 180), angle=60))
    fill(im, poly([(0.27, 0.27), (0.36, 0.17), (0.50, 0.13), (0.46, 0.30), (0.30, 0.36)]), (255, 255, 255, 50))
    fill(im, poly([(0.64, 0.17), (0.73, 0.27), (0.76, 0.42), (0.58, 0.40)]), (0, 0, 0, 40))
    fill(im, poly(brim), gradient((40, 60, 190), (16, 24, 90)))
    return P2([(0.5, 0.52)])[0]


def i14():  # The Eagle soldier facing you in a Quest 3, crossed M4s behind
    im, m = tile((26, 34, 60), (5, 6, 10), radial_color=(54, 78, 150))
    rifle(im, 0.5, 0.50, 1.18, math.radians(-38), outline=(190, 196, 212), width=10)
    rifle(im, 0.5, 0.50, 1.18, math.radians(38), mirror=True, outline=(190, 196, 212), width=10)
    cx, cy, k = 0.5, 0.50, 0.98
    eagle_soldier(im, cx, cy, k)
    strap = mask_of(lambda d: d.rectangle(px([(0.31, 0.475)], cx, cy, k)[0] + px([(0.69, 0.525)], cx, cy, k)[0], fill=255))
    fill(im, strap, (34, 36, 46))
    hx, hy = px([(0.5, 0.50)], cx, cy, k)[0]
    quest3_compact(im, hx / S, hy / S, 0.40 * k, shade=0.25)
    return clip(im, m)


DESIGNS = [
    ("Raven", "Low-poly raven head, glowing red eye, blue backlight", i1),
    ("Helmet", "The blue soldier helmet, visor lit like a sunset", i2),
    ("Raven crest", "The raven over two crossed M4s", i3),
    ("Tracer", "One big rifle round, tracer streaks behind it", i4),
    ("Chrome VR", "Chrome VR letters on the red-blue team split", i5),
    ("Rank", "Gold sergeant chevrons under chrome VR", i6),
    ("Frag", "A frag grenade, pin ring out, fuse sparking", i7),
    ("Target", "The raven inside a glowing scope reticle", i8),
    ("Dog tag", "A steel dog tag stamped RAVENFIELD VR", i9),
    ("Raven soldier", "The raven perched on a blue VR helmet", i10),
    ("Dog tag 2", "The dog tag without the chain, crossed M4s and white Quest 3 goggles behind it", i11),
    ("Raven VR", "The raven wearing a white Quest 3, crossed M4s behind", i12),
    ("Raven VR front", "The raven facing you in a white Quest 3, crossed M4s behind", i13),
    ("Eagle VR", "The game's blue Eagle soldier facing you in a white Quest 3, crossed M4s behind", i14),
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
        cells.append(f'<div class=c><img class=big src="icons3/{i + 1}.png"><div class=row><img src="icons3/{i + 1}_32.png" width=32>'
                     f'<span class=lib><img src="icons3/{i + 1}_16.png" width=16> Ravenfield VR</span></div>'
                     f'<h2>{i + 1}. {name}</h2><p>{what}</p></div>')
    page = ("<!doctype html><meta charset=utf-8><title>Ravenfield VR icon options 3</title><style>"
            "body{background:#1b2838;color:#dfe3e6;font:15px Segoe UI,sans-serif;margin:24px}"
            ".g{display:grid;grid-template-columns:repeat(5,1fr);gap:28px}.big{width:100%;max-width:220px;display:block}"
            ".row{display:flex;gap:14px;align-items:center;margin:10px 0}.lib{background:#23262e;padding:4px 10px;display:flex;gap:8px;align-items:center}"
            "h2{margin:4px 0;font-size:18px}p{margin:0;color:#9aa4ad}</style>"
            "<h1>Ten hand-drawn emblems. Pick a number.</h1><div class=g>" + "".join(cells) + "</div>")
    open(os.path.join(HERE, "options", "icons3.html"), "w", encoding="utf-8").write(page)
    print("written")


if __name__ == "__main__":
    main()
