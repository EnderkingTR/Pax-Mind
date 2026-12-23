"""Draws the icon of the game: the initials in the interface's own type on its olive plate.

Usage (from the project root):  tools/mapgen/.venv/Scripts/python.exe tools/package/icon.py
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

GAME = Path(__file__).resolve().parents[2] / "game"
PLATE, INK, TRIM, RED = "#232822", "#dfdfca", "#a39c6c", "#a5281c"  # Look.cs, karargah


def draw(size: int) -> Image.Image:
    n = size * 4  # drawn large, then reduced
    im = Image.new("RGB", (n, n), PLATE)
    d = ImageDraw.Draw(im)
    if size >= 32:
        d.rectangle([0, 0, n - 1, n - 1], outline=TRIM, width=max(4, n // 40))
    d.rectangle([n * 0.14, n * 0.76, n * 0.86, n * 0.82], fill=RED)
    font = ImageFont.truetype(str(GAME / "assets/fonts/PTSerif-Bold.ttf"), int(n * 0.50))
    d.text((n / 2, n * 0.68), "PM", font=font, fill=INK, anchor="ms")
    return im.resize((size, size), Image.LANCZOS)


out = GAME / "assets/icon"
out.mkdir(exist_ok=True)
draw(256).save(out / "icon.png")
sizes = [256, 128, 64, 48, 32, 16]
images = [draw(s) for s in sizes]
images[0].save(out / "icon.ico", sizes=[(s, s) for s in sizes], append_images=images[1:])
print("wrote icon.png, icon.ico")
