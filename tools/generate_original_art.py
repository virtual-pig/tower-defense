"""Create original pixel-art pieces used by the prototype.

Everything written here is drawn from simple polygons by this project, not taken
from a third-party pack. The generated PNG files are committed to the repository.
"""

from __future__ import annotations

import sys
from pathlib import Path

try:
    from PIL import Image, ImageDraw
except ImportError as error:  # pragma: no cover - developer convenience
    raise SystemExit("Pillow is required: pip install Pillow") from error

ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "game" / "art" / "original"
DEST.mkdir(parents=True, exist_ok=True)


def polygon(draw: ImageDraw.ImageDraw, points, fill):
    draw.polygon(points, fill=fill)


def crystal() -> None:
    """A faceted azure crystal, 48x64, with hard one-pixel outlines."""
    size = (48, 64)
    image = Image.new("RGBA", size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)

    outline = (11, 43, 74, 255)
    faces = [
        # (points, colour)
        ([(24, 2), (12, 14), (24, 20)], (112, 222, 255, 255)),          # top-left
        ([(24, 2), (24, 20), (36, 14)], (190, 249, 255, 255)),          # top-right
        ([(12, 14), (7, 38), (24, 20)], (41, 126, 197, 255)),           # upper-left
        ([(24, 20), (7, 38), (17, 43)], (63, 174, 231, 255)),           # left core
        ([(24, 20), (17, 43), (31, 43)], (87, 207, 248, 255)),          # centre
        ([(24, 20), (31, 43), (36, 14)], (55, 154, 213, 255)),          # right core
        ([(36, 14), (31, 43), (42, 38)], (31, 100, 165, 255)),          # upper-right
        ([(7, 38), (24, 62), (17, 43)], (26, 88, 151, 255)),            # lower-left
        ([(17, 43), (24, 62), (31, 43)], (38, 132, 199, 255)),          # lower-centre
        ([(31, 43), (42, 38), (24, 62)], (21, 73, 131, 255)),           # lower-right
    ]
    silhouette = [(24, 1), (37, 14), (43, 38), (24, 64), (5, 38), (11, 14)]
    polygon(draw, silhouette, outline)

    # Keep a one-pixel dark rim by pulling every face slightly toward the centre.
    cx, cy = 24.0, 31.5
    shrink = 0.91

    def inset(points):
        return [(round(cx + (x - cx) * shrink), round(cy + (y - cy) * shrink)) for x, y in points]

    for points, color in faces:
        polygon(draw, inset(points), color)

    # Crisp facet separators.
    inner = [(24, 20), (17, 43), (31, 43), (36, 14), (12, 14), (7, 38)]
    edges = [
        ((24, 20), (12, 14)), ((24, 20), (36, 14)), ((24, 20), (17, 43)),
        ((24, 20), (31, 43)), ((17, 43), (7, 38)), ((17, 43), (24, 62)),
        ((31, 43), (36, 14)), ((31, 43), (42, 38)), ((31, 43), (24, 62)),
    ]
    for a, b in edges:
        draw.line([a, b], fill=(20, 70, 116, 210), width=1)

    # White-hot highlights.
    for x, y in [(24, 4), (25, 5), (26, 6), (27, 7), (28, 8), (29, 9), (30, 10)]:
        image.putpixel((x, y), (234, 255, 255, 255))
    for x, y in [(25, 23), (25, 24), (26, 25), (26, 26), (27, 27), (27, 28)]:
        image.putpixel((x, y), (211, 250, 255, 255))
    for x, y in [(14, 16), (13, 17), (12, 18), (11, 19), (10, 20)]:
        image.putpixel((x, y), (167, 235, 255, 230))
    # Sparkle.
    for x, y in [(41, 8), (41, 9), (41, 10), (40, 9), (42, 9)]:
        if 0 <= x < size[0] and 0 <= y < size[1]:
            image.putpixel((x, y), (223, 252, 255, 255))

    image.save(DEST / "crystal_core.png")


def coin() -> None:
    image = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    draw.ellipse((2, 2, 21, 21), fill=(83, 51, 23, 255))
    draw.ellipse((4, 4, 19, 19), fill=(227, 174, 66, 255))
    draw.ellipse((6, 6, 17, 17), fill=(248, 211, 111, 255), outline=(145, 98, 34, 255), width=1)
    draw.rectangle((11, 8, 12, 15), fill=(145, 98, 34, 255))
    draw.rectangle((9, 10, 14, 11), fill=(145, 98, 34, 255))
    draw.rectangle((9, 13, 14, 14), fill=(145, 98, 34, 255))
    draw.point((8, 7), fill=(255, 248, 201, 255))
    draw.point((9, 6), fill=(255, 248, 201, 255))
    image.save(DEST / "icon_coin.png")


def heart() -> None:
    image = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    mask = [
        "................",
        "...###....###...",
        "..#####..#####..",
        ".##############.",
        ".##############.",
        ".##############.",
        "..############..",
        "...##########...",
        "....########....",
        ".....######.....",
        "......####......",
        ".......##.......",
    ]
    for y, row in enumerate(mask):
        for x, char in enumerate(row):
            if char == "#":
                draw.rectangle((x + 4, y + 6, x + 4, y + 6), fill=(126, 42, 42, 255))
    # Redraw the inner fill a little smaller, then highlights.
    for y, row in enumerate(mask):
        for x, char in enumerate(row):
            if char == "#" and 1 <= y <= 9 and 2 <= x <= 13:
                draw.point((x + 4, y + 6), fill=(194, 67, 60, 255))
    for x, y in [(8, 9), (9, 8), (10, 8), (9, 9), (10, 9), (8, 10)]:
        draw.point((x, y), fill=(246, 149, 128, 255))
    image.save(DEST / "icon_heart.png")


def shield() -> None:
    image = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    draw.polygon([(4, 4), (19, 4), (19, 13), (15, 18), (11, 21), (7, 18), (4, 13)], fill=(59, 47, 34, 255))
    draw.polygon([(6, 6), (17, 6), (17, 13), (14, 17), (11, 19), (8, 17), (6, 13)], fill=(196, 151, 68, 255))
    draw.polygon([(8, 8), (15, 8), (15, 12), (12, 16), (8, 12)], fill=(43, 89, 120, 255))
    draw.line([(11, 8), (11, 16)], fill=(224, 203, 133, 255))
    draw.line([(8, 11), (14, 11)], fill=(224, 203, 133, 255))
    image.save(DEST / "icon_shield.png")


if __name__ == "__main__":
    crystal()
    coin()
    heart()
    shield()
    print(f"Wrote original art to {DEST}")
    for path in sorted(DEST.glob("*.png")):
        print(" ", path.relative_to(ROOT))
    sys.exit(0)
