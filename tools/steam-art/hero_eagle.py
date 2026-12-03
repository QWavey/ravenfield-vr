"""The library banner (hero, 3840x1240) from the launcher icon's picture: the Eagle soldier in a Meta Quest 3 over the fanned
rounds, on the right; the same warm background runs across, Steam's logo sits over the left.
    python tools/steam-art/hero_eagle.py      (writes installer/art/hero.png; takes a couple of minutes: the soldier is rendered)"""
import math
import os
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
import icons  # noqa: E402

W, H = 3840, 1240
TOP, BOTTOM = (34, 52, 120), (6, 9, 24)  # blue shades (the icon's are red), the same top-to-bottom fade
GLOW = (90, 140, 255, 140)
FIT = ["0", "1.598", "-0.135", "1.22", "180", "-2"]  # the icon's headset fit


def square_art():
    """icons.d4 (the rounds) in the banner's blue, without its rounded tile, at 1024."""
    im = icons.base(TOP, BOTTOM, radius=0.0)
    icons.glow(im, lambda d, c: d.ellipse((250, 300, 774, 860), fill=c), GLOW, 80)
    d = ImageDraw.Draw(im)
    icons.cartridge(d, 0.30, 0.56, 0.62, rot=math.radians(-18))
    icons.cartridge(d, 0.70, 0.56, 0.62, rot=math.radians(18))
    icons.cartridge(d, 0.50, 0.52, 0.70)
    return im


def main():
    side = H
    soldier_png = os.path.join(HERE, "options", "eagle3d_hero_src.png")
    subprocess.run([sys.executable, os.path.join(HERE, "render_eagle.py"), "--size", str(side), "--zoom-out", "1.7", "--fit", *FIT, "--out", soldier_png], check=True)

    bg = Image.new("RGB", (1, H))
    for y in range(H):
        t = y / (H - 1)
        bg.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(TOP, BOTTOM)))
    hero = bg.resize((W, H)).convert("RGBA")

    cx = round(W * 0.66)  # the picture's middle: right of centre, clear of the logo
    sq = square_art().resize((side, side), Image.LANCZOS)
    # soften the square's sides into the banner (its glow is round; the edges are the same gradient)
    fade = Image.new("L", (side, side), 0)
    ImageDraw.Draw(fade).ellipse((side * 0.06, -side * 0.2, side * 0.94, side * 1.2), fill=255)
    fade = fade.filter(ImageFilter.GaussianBlur(side * 0.06))
    sq.putalpha(fade)
    hero.alpha_composite(sq, (cx - side // 2, 0))

    soldier = Image.open(soldier_png).convert("RGBA")
    k = 0.86  # the icon's B: the soldier at 86%, standing on the bottom edge
    s = soldier.resize((round(soldier.width * k), round(soldier.height * k)), Image.LANCZOS)
    # (the wider render: its middle is the head as in the square one; place that square's bottom on the banner's bottom)
    sq_bottom = (soldier.height + side) / 2 * k
    hero.alpha_composite(s, (cx - s.width // 2, round(H - sq_bottom)))

    out = os.path.join(ROOT, "installer", "art", "hero.png")
    hero.convert("RGB").save(out, optimize=True)
    hero.convert("RGB").resize((1920, 620), Image.LANCZOS).save(os.path.join(HERE, "options", "hero-eagle-preview.jpg"), quality=90)
    print("wrote", out)


if __name__ == "__main__":
    main()
