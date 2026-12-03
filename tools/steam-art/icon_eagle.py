"""The launcher icon: the game's Eagle soldier, flat 2D, wearing a white Quest 3, two M4s crossed behind.
Shapes and colours taken from the soldier as the game draws him (faceted purple-blue helmet, white face (the pink in the game art is the sun),
block nose, thin smile). python tools/steam-art/icon_eagle.py [--use] (--use writes installer/app.ico)."""
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
S = 1024

BG = (122, 150, 196)
BG_DARK = (100, 126, 176)
OUTLINE = (24, 22, 40)
HELMET = (64, 54, 214)
HELMET_LIGHT = (96, 88, 238)
HELMET_TOP = (118, 112, 246)
HELMET_DARK = (44, 36, 160)
BRIM = (34, 26, 110)
SKIN = (236, 236, 241)
SKIN_LIGHT = (252, 252, 254)
SKIN_SIDE = (204, 205, 216)
SKIN_SHADE = (218, 218, 228)
SMILE = (96, 96, 110)
SUIT = (62, 52, 210)
SUIT_LIGHT = (98, 90, 240)
SUIT_DARK = (42, 34, 150)
GUN = (46, 48, 58)
GUN_LIGHT = (78, 82, 96)
QUEST = (246, 246, 250)
QUEST_RIM = (200, 202, 212)
QUEST_PILL = (26, 26, 32)


def P(pts):
    return [(x * S, y * S) for x, y in pts]


def poly(d, pts, color, outline=None, width=0):
    d.polygon(P(pts), fill=color)
    if outline:
        d.line(P(pts + [pts[0]]), fill=outline, width=width, joint="curve")


def rifle(d, mirror):
    """A flat M4 side view, turned 38 degrees, from its corner to the opposite one."""
    import math
    rot = math.radians(38 if mirror else -38)
    c, s = math.cos(rot), math.sin(rot)

    def q(pts):
        out = []
        for x, y in pts:
            if mirror:
                x = 1 - x
            x, y = (x - 0.5) * 1.16, (y - 0.5) * 1.16
            out.append((x * c - y * s + 0.5, x * s + y * c + 0.47))
        return out
    parts = [
        [(0.04, 0.46), (0.22, 0.44), (0.24, 0.47), (0.24, 0.55), (0.12, 0.585), (0.05, 0.575)],
        [(0.22, 0.465), (0.57, 0.455), (0.585, 0.535), (0.22, 0.545)],
        [(0.27, 0.43), (0.53, 0.43), (0.53, 0.455), (0.27, 0.455)],
        [(0.33, 0.535), (0.39, 0.535), (0.37, 0.65), (0.31, 0.64)],
        [(0.425, 0.535), (0.495, 0.535), (0.52, 0.675), (0.455, 0.685)],
        [(0.57, 0.462), (0.80, 0.462), (0.80, 0.528), (0.57, 0.535)],
        [(0.80, 0.482), (0.965, 0.482), (0.965, 0.508), (0.80, 0.508)],
        [(0.755, 0.415), (0.775, 0.415), (0.785, 0.462), (0.745, 0.462)],
    ]
    for p in parts:  # outline first, then the flat fill
        d.polygon(P(q(p)), fill=OUTLINE)
    for p in parts:
        poly(d, q(p), GUN)
    poly(d, q([(0.22, 0.465), (0.57, 0.455), (0.57, 0.48), (0.22, 0.49)]), GUN_LIGHT)
    poly(d, q([(0.57, 0.462), (0.80, 0.462), (0.80, 0.485), (0.57, 0.487)]), GUN_LIGHT)


def draw():
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=180, fill=255)
    art = Image.new("RGBA", (S, S), BG + (255,))
    d = ImageDraw.Draw(art)
    poly(d, [(0, 0.62), (1, 0.50), (1, 1), (0, 1)], BG_DARK)  # a flat horizon split

    rifle(d, False)
    rifle(d, True)

    W = 12  # outline width
    # shoulders
    poly(d, [(0.06, 1.02), (0.10, 0.90), (0.26, 0.84), (0.74, 0.84), (0.90, 0.90), (0.94, 1.02)], SUIT, OUTLINE, W)
    poly(d, [(0.10, 0.90), (0.26, 0.84), (0.36, 0.84), (0.30, 1.02), (0.06, 1.02)], SUIT_LIGHT)
    poly(d, [(0.74, 0.84), (0.90, 0.90), (0.94, 1.02), (0.70, 1.02), (0.64, 0.84)], SUIT_DARK)
    # face: a square white block, a cooler left side, the right in shade, a square chin
    face = [(0.28, 0.52), (0.72, 0.52), (0.72, 0.82), (0.68, 0.88), (0.60, 0.91), (0.40, 0.91), (0.32, 0.88), (0.28, 0.82)]
    poly(d, face, SKIN, OUTLINE, W)
    poly(d, [(0.28, 0.52), (0.35, 0.52), (0.36, 0.90), (0.32, 0.88), (0.28, 0.82)], SKIN_SIDE)
    poly(d, [(0.64, 0.52), (0.72, 0.52), (0.72, 0.82), (0.68, 0.88), (0.64, 0.90)], SKIN_SHADE)
    # the block nose: a lit front, a shaded right side, a shadow under it
    poly(d, [(0.455, 0.68), (0.545, 0.68), (0.545, 0.775), (0.455, 0.775)], SKIN_LIGHT, OUTLINE, 5)
    poly(d, [(0.545, 0.68), (0.57, 0.69), (0.57, 0.775), (0.545, 0.775)], SKIN_SIDE)
    poly(d, [(0.45, 0.78), (0.57, 0.78), (0.555, 0.795), (0.465, 0.795)], SKIN_SIDE)
    # the thin, nearly straight smile
    d.line(P([(0.42, 0.835), (0.46, 0.843), (0.54, 0.843), (0.58, 0.833)]), fill=SMILE, width=9, joint="curve")
    # helmet: the game's rounded, faceted dome with a flared rim that comes down low over the eyes
    dome = [(0.17, 0.52), (0.18, 0.40), (0.22, 0.29), (0.30, 0.19), (0.41, 0.135), (0.50, 0.125), (0.59, 0.135),
            (0.70, 0.19), (0.78, 0.29), (0.82, 0.40), (0.83, 0.52)]
    poly(d, dome, HELMET, OUTLINE, W)
    poly(d, [(0.30, 0.19), (0.41, 0.135), (0.50, 0.125), (0.59, 0.135), (0.62, 0.25), (0.38, 0.25)], HELMET_TOP)
    poly(d, [(0.17, 0.52), (0.18, 0.40), (0.22, 0.29), (0.30, 0.19), (0.38, 0.25), (0.33, 0.52)], HELMET_LIGHT)
    poly(d, [(0.38, 0.25), (0.62, 0.25), (0.66, 0.52), (0.34, 0.52)], HELMET)
    poly(d, [(0.62, 0.25), (0.59, 0.135), (0.70, 0.19), (0.78, 0.29), (0.82, 0.40), (0.83, 0.52), (0.66, 0.52)], HELMET_DARK)
    # the flared rim: lit top edge, dark underside
    rim = [(0.13, 0.50), (0.87, 0.50), (0.89, 0.555), (0.84, 0.575), (0.16, 0.575), (0.11, 0.555)]
    poly(d, rim, HELMET_LIGHT, OUTLINE, W)
    poly(d, [(0.11, 0.535), (0.89, 0.535), (0.89, 0.555), (0.84, 0.575), (0.16, 0.575), (0.11, 0.555)], BRIM)
    # the white Quest 3 over the eyes: strap, shell, rim, three camera pills
    st = P([(0.25, 0.585), (0.75, 0.615)])
    d.rectangle(st[0] + st[1], fill=(40, 40, 50))
    box = P([(0.30, 0.52), (0.70, 0.69)])
    d.rounded_rectangle(box[0] + box[1], radius=round(S * 0.075), fill=QUEST, outline=OUTLINE, width=W)
    inner = P([(0.32, 0.54), (0.68, 0.67)])
    d.rounded_rectangle(inner[0] + inner[1], radius=round(S * 0.06), outline=QUEST_RIM, width=8)
    for x in (0.40, 0.5, 0.60):
        bb = P([(x - 0.02, 0.565), (x + 0.02, 0.645)])
        d.rounded_rectangle(bb[0] + bb[1], radius=round(S * 0.02), fill=QUEST_PILL)
    hl = P([(0.35, 0.548), (0.52, 0.561)])
    d.rounded_rectangle(hl[0] + hl[1], radius=6, fill=(255, 255, 255))

    im.paste(art, (0, 0), mask)
    return im.resize((256, 256), Image.LANCZOS)


def main():
    im = draw()
    out = os.path.join(HERE, "options")
    os.makedirs(out, exist_ok=True)
    sheet = Image.new("RGB", (256 + 140, 272), (27, 40, 56))
    sheet.paste(im, (8, 8), im)
    s32 = im.resize((32, 32), Image.LANCZOS)
    sheet.paste(s32, (284, 40), s32)
    s16 = im.resize((16, 16), Image.LANCZOS)
    sheet.paste(s16, (334, 48), s16)
    sheet.save(os.path.join(out, "eagle-preview.png"))
    if "--use" in sys.argv:
        ico = os.path.join(ROOT, "installer", "app.ico")
        im.save(ico, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
        im.save(os.path.join(ROOT, "installer", "art", "icon.png"))
        print("wrote", ico)


if __name__ == "__main__":
    main()
