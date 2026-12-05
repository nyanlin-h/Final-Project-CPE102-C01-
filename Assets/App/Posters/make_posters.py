"""Generate sample AR calibration posters (A4 portrait) for ARCore image tracking.

Design rules (Google's arcoreimg guidance): lots of high-contrast corners,
no repetition, no large flat areas, no symmetric patterns.
Each poster gets a big readable label so people know what it is.
"""
import random
import sys
from PIL import Image, ImageDraw, ImageFont

W, H = 1240, 1754  # A4 at 150 dpi
BOLD = "/usr/share/fonts/liberation-sans-fonts/LiberationSans-Bold.ttf"
REG = "/usr/share/fonts/liberation-sans-fonts/LiberationSans-Regular.ttf"
PALETTE = [(0, 0, 0), (255, 255, 255), (230, 57, 70), (29, 53, 87),
           (255, 183, 3), (42, 157, 143), (120, 40, 140), (250, 120, 30)]


def poster(seed: int, label: str, out: str) -> None:
    rnd = random.Random(seed)
    img = Image.new("RGB", (W, H), (245, 245, 240))
    d = ImageDraw.Draw(img)

    # 1) Dense, random collage of shapes: many distinct corners, no repeating motif.
    for _ in range(420):
        x, y = rnd.randint(-60, W), rnd.randint(-60, H)
        s = rnd.randint(18, 140)
        col = rnd.choice(PALETTE)
        kind = rnd.random()
        if kind < 0.35:
            d.rectangle([x, y, x + s, y + rnd.randint(18, 140)], fill=col)
        elif kind < 0.6:
            pts = [(x + rnd.randint(0, s), y + rnd.randint(0, s)) for _ in range(3)]
            d.polygon(pts, fill=col)
        elif kind < 0.8:
            d.ellipse([x, y, x + s, y + s], outline=col, width=rnd.randint(4, 14))
        else:
            d.line([x, y, x + rnd.randint(-200, 200), y + rnd.randint(-200, 200)],
                   fill=col, width=rnd.randint(4, 16))

    # 2) Scattered random characters: text is excellent for keypoints.
    for _ in range(90):
        f = ImageFont.truetype(rnd.choice([BOLD, REG]), rnd.randint(28, 90))
        txt = "".join(rnd.choice("ABCDEFGHJKLMNPQRSTUVWXYZ0123456789#&@%") for _ in range(rnd.randint(1, 4)))
        d.text((rnd.randint(0, W - 100), rnd.randint(0, H - 100)), txt,
               fill=rnd.choice(PALETTE), font=f)

    # 3) Identity band so humans know what the poster is (also adds features).
    band_y = H - 300
    d.rectangle([0, band_y, W, H], fill=(20, 20, 20))
    d.text((50, band_y + 30), "KMUTT AR NAV", fill=(255, 255, 255), font=ImageFont.truetype(BOLD, 110))
    d.text((50, band_y + 165), f"Calibration point {label}  ·  please do not remove",
           fill=(255, 183, 3), font=ImageFont.truetype(REG, 52))

    img.save(out, quality=95)


if __name__ == "__main__":
    outdir = sys.argv[1]
    # Seeds chosen so every poster scores >= 90 with arcoreimg (seed 1002 for F10-C only scored 35).
    seeds = {"F10-A": 1000, "F10-B": 1001, "F10-C": 2002, "F11-A": 1003, "F11-B": 1004, "F11-C": 1005}
    for label, seed in seeds.items():
        poster(seed, label, f"{outdir}/KMUTT_{label.replace('-', '_')}.jpg")
