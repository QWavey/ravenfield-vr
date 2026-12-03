"""Steam library art for the "Ravenfield VR" library item (installer/SteamLibraryShortcut writes it into each account's grid folder).

Made from the mod's own trailer frames (showcase/clips/20-trailer-v1.mp4) and Ravenfield's own logo as Steam keeps it
(appcache/librarycache/636480/logo.png), with a "VR" mark beside it. Run:  python tools/steam-art/make_art.py
Writes installer/art/{hero,logo,portrait,capsule,icon}.png.
"""
import os
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CLIP = os.path.join(ROOT, "showcase", "clips", "20-trailer-v1.mp4")
V8 = os.path.join(ROOT, "showcase", "clips", "27-trailer-v8-2min.mp4")
STEAM_LOGO = r"C:\Program Files (x86)\Steam\appcache\librarycache\636480\logo.png"
OUT = os.path.join(ROOT, "installer", "art")
BLUE = (58, 102, 255)


def frame(seconds, clip=CLIP):
    path = os.path.join(tempfile.gettempdir(), f"rfvr_art_{os.path.basename(clip)}_{seconds}.png")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(seconds), "-i", clip, "-frames:v", "1", path], check=True)
    return Image.open(path).convert("RGB")


def font(size):
    for name in ("bahnschrift.ttf", "arialbd.ttf"):
        try:
            f = ImageFont.truetype(os.path.join(r"C:\Windows\Fonts", name), size)
            try:
                f.set_variation_by_name("Bold")
            except Exception:
                pass
            return f
        except OSError:
            continue
    return ImageFont.load_default()


def cover(im, w, h, focus_x=0.5, focus_y=0.5):
    """Scaled to fill w x h, cropped around the focus point."""
    k = max(w / im.width, h / im.height)
    im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    x = min(max(0, round(im.width * focus_x - w / 2)), im.width - w)
    y = min(max(0, round(im.height * focus_y - h / 2)), im.height - h)
    return im.crop((x, y, x + w, y + h))


def logo(height):
    """Ravenfield's logo with a blue "VR" beside it, on clear."""
    base = Image.open(STEAM_LOGO).convert("RGBA")
    k = height / base.height
    base = base.resize((round(base.width * k), height), Image.LANCZOS)
    f = font(round(height * 0.95))
    tw = round(f.getlength("VR"))
    gap = round(height * 0.25)
    out = Image.new("RGBA", (base.width + gap + tw + 8, height), (0, 0, 0, 0))
    out.alpha_composite(base, (0, 0))
    d = ImageDraw.Draw(out)
    box = d.textbbox((0, 0), "VR", font=f)
    d.text((base.width + gap - box[0], (height - (box[3] - box[1])) // 2 - box[1]), "VR", font=f, fill=BLUE + (255,))
    return out


def shade(im, bottom=0.55, left=0.0):
    """Darkened toward the bottom (and left) so the logo reads over it."""
    w, h = im.size
    g = Image.new("L", (w, h), 0)
    px = g.load()
    for y in range(h):
        for x in range(0, w, 4):
            a = 0.0
            if y > h * (1 - bottom):
                a = max(a, (y - h * (1 - bottom)) / (h * bottom))
            if left > 0 and x < w * left:
                a = max(a, 1 - x / (w * left))
            v = int(min(1.0, a) * 170)
            for xx in range(x, min(w, x + 4)):
                px[xx, y] = v
    dark = Image.new("RGB", (w, h), (0, 0, 0))
    return Image.composite(dark, im, g)


def main():
    os.makedirs(OUT, exist_ok=True)
    brass = frame(19, V8)  # the canyon, rifle up, brass flying (the user's pick "D" from options.py)
    canyon = frame(45)   # the rifle shouldered in the canyon

    hero = cover(brass, 3840, 1240, 0.5, 0.6)
    hero = shade(ImageEnhance.Contrast(hero).enhance(1.05), bottom=0.4, left=0.35)  # (Steam lays the logo over its lower left)
    hero.save(os.path.join(OUT, "hero.png"), optimize=True)

    lg = logo(240)
    lg.save(os.path.join(OUT, "logo.png"), optimize=True)

    portrait = shade(cover(canyon, 600, 900, 0.62, 0.5), bottom=0.45)
    pl = logo(52)
    if pl.width > 560:
        pl = pl.resize((560, round(pl.height * 560 / pl.width)), Image.LANCZOS)
    portrait = portrait.convert("RGBA")
    portrait.alpha_composite(pl, ((600 - pl.width) // 2, 900 - pl.height - 60))
    portrait.convert("RGB").save(os.path.join(OUT, "portrait.png"), optimize=True)

    capsule = shade(cover(brass, 920, 430, 0.5, 0.6), bottom=0.5)
    cl = logo(64)
    if cl.width > 600:
        cl = cl.resize((600, round(cl.height * 600 / cl.width)), Image.LANCZOS)
    capsule = capsule.convert("RGBA")
    capsule.alpha_composite(cl, (40, 430 - cl.height - 36))
    capsule.convert("RGB").save(os.path.join(OUT, "capsule.png"), optimize=True)

    icon = Image.new("RGBA", (256, 256), (20, 24, 34, 255))
    d = ImageDraw.Draw(icon)
    d.rounded_rectangle((8, 8, 248, 248), radius=40, fill=(24, 30, 44, 255), outline=BLUE + (255,), width=10)
    f = font(130)
    box = d.textbbox((0, 0), "VR", font=f)
    d.text(((256 - (box[2] - box[0])) // 2 - box[0], (256 - (box[3] - box[1])) // 2 - box[1]), "VR", font=f, fill=(240, 240, 240, 255))
    icon.save(os.path.join(OUT, "icon.png"), optimize=True)
    print("art written to", OUT)


if __name__ == "__main__":
    sys.exit(main())
