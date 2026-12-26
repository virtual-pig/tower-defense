"""Copy the art pieces needed by the pixel-art slice into a local, ignored folder.

CraftPix free packs may be used in games, but their source PNG/PSD files may not
be redistributed.  Keep the packs in the ignored ``_work`` folder and put only
the processed runtime sprites under ``game/art/third_party/pixel_art`` (ignored
by git).  The public repository ships code, fonts and screenshots only.

Usage:
    python tools/prepare_pixel_assets.py
    python tools/prepare_pixel_assets.py --source "D:\\downloads\\extracted"
"""

from __future__ import annotations

import argparse
import shutil
import sys
from pathlib import Path

try:
    from PIL import Image
except ImportError as error:  # pragma: no cover - developer convenience
    raise SystemExit("Pillow is required: pip install Pillow") from error

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SOURCE = ROOT / "_work" / "asset_research" / "extracted"
DEST = ROOT / "game" / "art" / "third_party" / "pixel_art"
RESAMPLE = Image.Resampling.NEAREST


def find_pack(root: Path, needle: str) -> Path:
    for child in root.iterdir():
        if child.is_dir() and needle in child.name.lower():
            return child
    raise FileNotFoundError(f"Could not find an extracted pack matching '*{needle}*' in {root}")


def load(path: Path) -> Image.Image:
    return Image.open(path).convert("RGBA")


def crop_to(atlas: Path, box: tuple[int, int, int, int], name: str) -> None:
    load(atlas).crop(box).save(DEST / name)


def copy_png(source: Path, name: str) -> None:
    shutil.copyfile(source, DEST / name)


def crop_frame(sheet: Image.Image, frame_width: int, index: int, count: int | None = None) -> Image.Image:
    frames = count if count is not None else sheet.width // frame_width
    if index >= frames:
        index %= frames
    return sheet.crop((index * frame_width, 0, (index + 1) * frame_width, sheet.height))


def trim(image: Image.Image) -> Image.Image:
    box = image.getbbox()
    return image.crop(box) if box else image


def fit_icon(image: Image.Image, size: int = 32) -> Image.Image:
    image = trim(image)
    scale = min(size / image.width, size / image.height)
    width = max(1, round(image.width * scale))
    height = max(1, round(image.height * scale))
    resized = image.resize((width, height), RESAMPLE)
    if width <= size and height <= size and size % 2 == 0:
        canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        canvas.alpha_composite(resized, ((size - width) // 2, (size - height) // 2))
        return canvas
    return resized.resize((size, size), RESAMPLE)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=DEFAULT_SOURCE, help="folder holding the three extracted packs")
    parser.add_argument("--dest", type=Path, default=DEST)
    args = parser.parse_args()

    source: Path = args.source.resolve()
    dest: Path = args.dest.resolve()
    if not source.is_dir():
        raise SystemExit(f"Source folder does not exist: {source}")

    fortress = find_pack(source, "medieval-fortress")
    archers = find_pack(source, "archer-towers")
    enemies = find_pack(source, "field-enemies")

    dest.mkdir(parents=True, exist_ok=True)
    atlas = fortress / "Tileset" / "Tiled_Map.png"

    # Environment pieces, cut from the 16 px atlas.  Wall/floor pieces are kept
    # at their native size; runtime code applies the x3 tile scale.
    atlas_crops = {
        "keep.png": (16, 32, 80, 144),
        "wall_stone.png": (160, 176, 208, 224),
        "fence.png": (160, 113, 181, 144),
        "tree_broad.png": (160, 49, 192, 94),
        "tree_round.png": (193, 65, 223, 96),
        "tree_pine.png": (241, 48, 288, 96),
        "tree_small.png": (224, 72, 240, 95),
        "rock.png": (208, 18, 240, 47),
        "barrel.png": (256, 107, 272, 128),
        "crate.png": (256, 139, 272, 160),
        "flowers.png": (208, 160, 272, 176),
    }
    for name, box in atlas_crops.items():
        crop_to(atlas, box, name)

    # 16x16 ground patches.  They get drawn x3 into the 48 px cells.
    for index, (x, y) in enumerate([(176, 240), (192, 240), (176, 256), (192, 256)]):
        crop_to(atlas, (x, y, x + 16, y + 16), f"ground_grass_{index}.png")
    for index, (x, y) in enumerate([(247, 198), (251, 203)]):
        crop_to(atlas, (x, y, x + 16, y + 16), f"ground_dirt_{index}.png")
    for index, (x, y) in enumerate([(96, 80), (112, 80), (128, 80), (128, 96)]):
        crop_to(atlas, (x, y, x + 16, y + 16), f"ground_stone_{index}.png")

    # Animated campfire / torch sheets.
    copy_png(fortress / "Tileset" / "Fire.png", "fire.png")
    copy_png(fortress / "Tileset" / "Torch.png", "torch.png")

    # Two spearman variants: yellow tunic (wood) and steel armour (stone).
    for folder, prefix in [("Character_5", "spear_wood"), ("Character_6", "spear_stone")]:
        copy_png(fortress / "Characters" / folder / "Idle.png", f"{prefix}_idle.png")
        copy_png(fortress / "Characters" / folder / "Attack_1.png", f"{prefix}_attack.png")

    # Tower bodies and their archers.
    copy_png(archers / "2 Idle" / "2.png", "tower_wood_idle.png")
    copy_png(archers / "2 Idle" / "6.png", "tower_stone_idle.png")
    copy_png(archers / "3 Units" / "2" / "S_Idle.png", "archer_idle.png")
    copy_png(archers / "3 Units" / "2" / "S_Attack.png", "archer_attack.png")

    # Green goblin raider, with four-ish top-down directions.
    for facing in ["S", "D", "U"]:
        copy_png(enemies / "2" / f"{facing}_Walk.png", f"goblin_{facing.lower()}_walk.png")
        copy_png(enemies / "2" / f"{facing}_Attack.png", f"goblin_{facing.lower()}_attack.png")

    # Small button icons, generated from the same runtime sprites.
    fence_icon = load(fortress / "Tileset" / "Tiled_Map.png").crop((160, 113, 181, 144))
    fit_icon(fence_icon).save(dest / "icon_wall_wood.png")
    wall_icon = load(fortress / "Tileset" / "Tiled_Map.png").crop((160, 176, 208, 224))
    fit_icon(wall_icon).save(dest / "icon_wall_stone.png")

    spear_wood = load(fortress / "Characters" / "Character_5" / "Idle.png")
    spear_stone = load(fortress / "Characters" / "Character_6" / "Idle.png")
    fit_icon(crop_frame(spear_wood, 32, 0)).save(dest / "icon_spear_wood.png")
    fit_icon(crop_frame(spear_stone, 32, 0)).save(dest / "icon_spear_stone.png")

    tower_wood = crop_frame(load(archers / "2 Idle" / "2.png"), 70, 0)
    tower_stone = crop_frame(load(archers / "2 Idle" / "6.png"), 70, 0)
    fit_icon(tower_wood).save(dest / "icon_bow_wood.png")
    fit_icon(tower_stone).save(dest / "icon_bow_stone.png")

    # Human-readable manifest for local license checks.
    (dest / "SOURCES.txt").write_text(
        "Local runtime sprites prepared from CraftPix free packs.\n"
        "Not for redistribution as source assets.\n\n"
        "Medieval Fortress Top-Down Pixel Minigame Kit\n"
        "  https://craftpix.net/freebies/free-medieval-fortress-top-down-pixel-minigame-kit/\n"
        "Archer Towers Pixel Art for Tower Defense\n"
        "  https://craftpix.net/freebies/free-archer-towers-pixel-art-for-tower-defense/\n"
        "Field Enemies Pixel Art for Tower Defense\n"
        "  https://craftpix.net/freebies/free-field-enemies-pixel-art-for-tower-defense/\n"
        "License summary: https://craftpix.net/file-licenses/\n",
        encoding="utf-8",
    )

    print(f"Prepared {len(list(dest.glob('*.png')))} runtime sprites in {dest}")
    for path in sorted(dest.glob("*.png")):
        print(f"  {path.name:28s} {path.stat().st_size / 1024:6.1f} KB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
