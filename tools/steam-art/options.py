"""Option sheet for the banner (hero) and the wide capsule: python tools/steam-art/options.py, then open
tools/steam-art/options/index.html. Pick a letter; make_art.py takes it with --hero X --capsule Y."""
import os, sys, html
sys.path.insert(0, os.path.dirname(__file__))
import make_art as m
from PIL import Image, ImageEnhance

V8 = os.path.join(m.ROOT, "showcase", "clips", "27-trailer-v8-2min.mp4")
CAR = os.path.join(m.ROOT, "showcase", "gameplay", "1109.mp4")  # the jeep with the M4 (its left HUD edge cut off)
OFFICIAL = r"C:\Program Files (x86)\Steam\appcache\librarycache\636480\library_hero.jpg"
# letter: (source, seconds, focus x, focus y, what)
OPTIONS = {
    "A": (m.CLIP, 8, 0.55, 0.45, "Desert, HK416 in hand, cases in the air (now)"),
    "B": (V8, 7, 0.5, 0.55, "Desert base, firing at a red, plane parked"),
    "C": (V8, 10, 0.5, 0.45, "Face to face with a red soldier"),
    "D": (V8, 19, 0.5, 0.6, "Canyon, rifle up, brass flying"),
    "E": (V8, 31, 0.5, 0.55, "Canyon vista over the shoulder"),
    "F": (V8, 70, 0.5, 0.5, "Blue soldier aiming, forest"),
    "G": (V8, 79, 0.5, 0.5, "Coast path, MP5 in hand"),
    "H": (V8, 97, 0.5, 0.6, "Helicopter over the desert, RPG up"),
    "I": (V8, 100, 0.5, 0.55, "Helicopter hit"),
    "J": (V8, 112, 0.5, 0.6, "Grenade out, three reds in the canyon"),
    "K": (None, 0, 0.5, 0.5, "Ravenfield's own official banner"),
    "L": (CAR, 0.3, 0.5, 0.35, "Jeep: through the windshield, rocks ahead"),
    "M": (CAR, 1.4, 0.45, 0.25, "Jeep: scoped M4 up over the dash, a red on the hill"),
    "N": (CAR, 1.7, 0.5, 0.3, "Jeep: M4 swung across the dash, red behind the post"),
    "O": (CAR, 2.0, 0.45, 0.3, "Jeep: M4 at the windshield"),
    "P": (CAR, 2.3, 0.45, 0.35, "Jeep: M4 firing, muzzle glow"),
    "Q": (CAR, 2.7, 0.5, 0.2, "Jeep: M4 hits, red going down"),
}

def grab(src, t):
    if src is None:
        return Image.open(OFFICIAL).convert("RGB")
    p = os.path.join(m.tempfile.gettempdir(), f"rfvr_opt_{os.path.basename(src)}_{t}.png")
    m.subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(t), "-i", src, "-frames:v", "1", p], check=True)
    im = Image.open(p).convert("RGB")
    if src == CAR:  # the game's HUD strip on the left edge
        im = im.crop((80, 0, im.width, im.height))
    return im

def hero(img, fx, fy, light=False):
    h = m.cover(img, 3840, 1240, fx, fy)
    # (the jeep's gun sits on the left, where the shade for Steam's logo goes: lighter there)
    return m.shade(ImageEnhance.Contrast(h).enhance(1.05), bottom=0.3 if light else 0.4, left=0.15 if light else 0.35)

def capsule(img, fx, fy):
    c = m.shade(m.cover(img, 920, 430, fx, fy), bottom=0.5)
    lg = m.logo(64)
    if lg.width > 600:
        lg = lg.resize((600, round(lg.height * 600 / lg.width)), Image.LANCZOS)
    c = c.convert("RGBA"); c.alpha_composite(lg, (40, 430 - lg.height - 36))
    return c.convert("RGB")

def main():
    out = os.path.join(os.path.dirname(__file__), "options"); os.makedirs(out, exist_ok=True)
    logo = m.logo(240); logo.save(os.path.join(out, "logo.png"))
    rows = []
    for k, (src, t, fx, fy, what) in OPTIONS.items():
        img = grab(src, t)
        hero(img, fx, fy, src == CAR).resize((1920, 620), Image.LANCZOS).save(os.path.join(out, f"{k}_hero.jpg"), quality=88)
        capsule(img, fx, fy).save(os.path.join(out, f"{k}_capsule.jpg"), quality=90)
        rows.append(f'<section><h2>{k}</h2><p>{html.escape(what)}</p><div class="hero"><img src="{k}_hero.jpg"><img class="lg" src="logo.png"></div>'
                    f'<img class="cap" src="{k}_capsule.jpg"></section>')
        print(k, "done")
    page = ("<!doctype html><meta charset=utf-8><title>Ravenfield VR library art options</title><style>"
            "body{background:#1b2838;color:#dfe3e6;font:15px Segoe UI,sans-serif;margin:24px}"
            "section{margin:0 0 40px;display:grid;grid-template-columns:1fr 460px;gap:16px;align-items:start}"
            "h2,p{grid-column:1/3;margin:0}h2{font-size:26px}.hero{position:relative}.hero img{width:100%;display:block}"
            ".hero .lg{position:absolute;left:4%;bottom:14%;width:28%}.cap{width:460px;display:block}</style>"
            "<h1>Pick a letter for the banner (left, logo laid on like Steam does) and one for the wide capsule (right)</h1>"
            + "".join(rows))
    open(os.path.join(out, "index.html"), "w", encoding="utf-8").write(page)

if __name__ == "__main__":
    main()
