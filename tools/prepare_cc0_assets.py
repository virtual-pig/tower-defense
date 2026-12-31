"""Prepare the tracked CC0 runtime sprites from JaiGod's RPG Pixel Pack.

The generated PNGs are committed to ``game/art/cc0/pixel_art`` so a fresh clone
already has everything the game displays.  This script is only needed when the
runtime set should be regenerated or adjusted.

Source: https://github.com/JaiGod/rpg-pixel-pack (art: CC0 1.0 Universal)
Usage:
    python tools/prepare_cc0_assets.py
    python tools/prepare_cc0_assets.py --source "D:\\packs\\rpg-pixel-pack"
"""

from __future__ import annotations

import argparse
import re
import shutil
import sys
from pathlib import Path

try:
    from PIL import Image
except ImportError as error:  # pragma: no cover - developer convenience
    raise SystemExit("Pillow is required: pip install Pillow") from error

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SOURCE = ROOT / "_work" / "cc0_research" / "rpg_pixel_pack"
DEST = ROOT / "game" / "art" / "cc0" / "pixel_art"
CELL = 32
NEAREST = Image.Resampling.NEAREST
LAYER = "characters/layers/male"

# The spearmen are assembled from the pack's own 32x32 animation layers.  Each
# source list contains (folder, style) pairs under characters/layers/male.
SPEAR_WOOD = [
    ("body", "skin_tan"), ("legs", "pants"), ("torso", "leather"),
    ("hair", "short"), ("weapon", "spear"), ("offhand", "buckler"),
]
SPEAR_STONE = [
    ("body", "skin_light"), ("legs", "greaves"), ("torso", "chainmail"),
    ("head", "knight_helm"), ("weapon", "spear"), ("offhand", "kite_shield"),
]
SPEAR_IRON = [
    ("body", "skin_light"), ("legs", "greaves"), ("torso", "plate"),
    ("head", "viking_helm"), ("weapon", "spear"), ("offhand", "round_shield"),
]
ARCHER_PRESET = "characters/presets/ranger/ranger_woodland_male.png"

# Enemy sheets: (runtime prefix, source PNG under monsters/).  The pack uses the
# same 6-column x 18-row layout for every creature, so the same row table works.
ENEMIES = [
    ("goblin", "monsters/goblins/goblin_grunt.png"),
    ("orc", "monsters/orcs/orc_warrior.png"),
    ("shaman", "monsters/goblins/goblin_shaman.png"),
    ("bomber", "monsters/goblins/goblin_bomber.png"),
]
# direction suffix -> (walk row, attack row)
DIRECTIONS = {"s": (5, 11), "d": (3, 9), "u": (4, 10)}


def load(path: Path) -> Image.Image:
    return Image.open(path).convert("RGBA")


def crop_cell(sheet: Image.Image, col: int, row: int) -> Image.Image:
    return sheet.crop((col * CELL, row * CELL, (col + 1) * CELL, (row + 1) * CELL))


def trim_alpha(image: Image.Image) -> Image.Image:
    box = image.getchannel("A").getbbox()
    return image.crop(box) if box else image


def remove_green_screen(image: Image.Image) -> Image.Image:
    """Turn the grass-colored pixels of an atlas obstacle tile transparent.

    The pack's biome atlases include grass under the single-tile obstacles.  Its
    green ramp is unmistakably G-dominant; the wood, stone and metal of the fence
    and rock keep their own colors.  This is only used for those two tiles.
    """
    result = image.convert("RGBA")
    pixels = result.load()
    for y in range(result.height):
        for x in range(result.width):
            r, g, b, a = pixels[x, y]
            if a and g > r + 8 and g > b + 8:
                pixels[x, y] = (r, g, b, 0)
    return trim_alpha(result)


def fit_icon(image: Image.Image, size: int = 32) -> Image.Image:
    image = trim_alpha(image)
    scale = min((size - 4) / image.width, (size - 4) / image.height)
    width = max(1, round(image.width * scale))
    height = max(1, round(image.height * scale))
    resized = image.resize((width, height), NEAREST)
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.alpha_composite(resized, ((size - width) // 2, (size - height) // 2))
    return canvas


def compose(pack: Path, layers: list[tuple[str, str]]) -> Image.Image:
    sheet = Image.new("RGBA", (192, 576), (0, 0, 0, 0))
    for folder, style in layers:
        path = pack / LAYER / folder / f"{style}.png"
        if not path.exists():
            raise FileNotFoundError(f"Missing character layer: {path}")
        image = load(path)
        if folder == "hair":
            # Layer sheets use a neutral two-channel palette so the engine can
            # swap it.  No runtime palette swapper exists here, so map the raw
            # grey ramp to brown for a simple coloured wood-tier spearman.
            ramp = {
                (60, 60, 60): (64, 39, 23, 255),
                (110, 110, 110): (116, 73, 40, 255),
                (165, 165, 165): (164, 108, 62, 255),
                (220, 220, 220): (210, 154, 91, 255),
            }
            pixels = image.load()
            for y in range(image.height):
                for x in range(image.width):
                    r, g, b, a = pixels[x, y]
                    if a and (r, g, b) in ramp:
                        pixels[x, y] = ramp[(r, g, b)]
        sheet.alpha_composite(image)
    return sheet


def make_iron_wall(stone: Image.Image) -> Image.Image:
    """Derive the iron wall from the same castle masonry, cooled to steel and
    fitted with brass rivets.  No second art pack is introduced."""
    image = stone.copy()
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if not a:
                continue
            luminance = (r * 299 + g * 587 + b * 114) // 1000
            pixels[x, y] = (
                max(0, min(255, int(luminance * 0.58 + 10))),
                max(0, min(255, int(luminance * 0.76 + 18))),
                max(0, min(255, int(luminance * 0.98 + 28))),
                a,
            )
    for cx, cy in [(8, 8), (39, 8), (8, 39), (39, 39), (24, 8), (8, 24), (39, 24), (24, 39)]:
        pixels[cx, cy] = (225, 177, 84, 255)
        pixels[cx + 1, cy] = (145, 100, 44, 255)
        pixels[cx, cy + 1] = (145, 100, 44, 255)
    return image


def row_strip(sheet: Image.Image, row: int, frames: int) -> Image.Image:
    """Cut one animation row, e.g. side-facing idle (row 2, four frames)."""
    return sheet.crop((0, row * CELL, frames * CELL, (row + 1) * CELL))


def scale_frames(strip: Image.Image, destination_cell: int) -> Image.Image:
    count = strip.width // CELL
    return strip.resize((count * destination_cell, destination_cell), NEAREST)


def find_pack(source: Path) -> Path:
    if (source / "pack_manifest.json").exists():
        return source
    for child in source.iterdir():
        if child.is_dir() and (child / "pack_manifest.json").exists():
            return child
    raise FileNotFoundError(
        f"Could not find an extracted RPG Pixel Pack (pack_manifest.json) under {source}"
    )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=DEFAULT_SOURCE,
                        help="extracted RPG Pixel Pack folder or its parent")
    parser.add_argument("--dest", type=Path, default=DEST)
    args = parser.parse_args()

    source = args.source.resolve()
    dest = args.dest.resolve()
    pack = find_pack(source)

    def read(relative: str) -> Image.Image:
        path = pack / relative
        if not path.exists():
            raise FileNotFoundError(path)
        return load(path)

    def copy(relative: str, name: str) -> None:
        path = pack / relative
        target = dest / name
        if not path.exists():
            raise FileNotFoundError(path)
        shutil.copyfile(path, target)

    dest.mkdir(parents=True, exist_ok=True)
    for old in dest.glob("*.png"):
        old.unlink()

    # Terrain, one biome per role: calm forest grass, forest dirt path, castle
    # flagstones.  The village grass tile is much busier and made the 44 px board
    # visually noisy, so it is intentionally not used for the full-board fill.
    village = load(pack / "environments/tilesets/village.png")
    forest = load(pack / "environments/tilesets/forest.png")
    castle = load(pack / "environments/tilesets/castle.png")
    for index in range(4):
        crop_cell(forest, index, 0).save(dest / f"ground_grass_{index}.png")
    for index in range(2):
        crop_cell(forest, index, 3).save(dest / f"ground_dirt_{index}.png")
    for index in range(4):
        crop_cell(castle, index, 0).save(dest / f"ground_stone_{index}.png")

    # Environment pieces and the base fortress.
    shutil.copyfile(pack / "buildings/castles/castle_royal.png", dest / "keep.png")
    stone_wall = remove_green_screen(crop_cell(castle, 4, 3)).resize((48, 48), NEAREST)
    stone_wall.save(dest / "wall_stone.png")
    make_iron_wall(stone_wall).save(dest / "wall_iron.png")
    remove_green_screen(crop_cell(village, 5, 3)).save(dest / "fence.png")
    remove_green_screen(crop_cell(village, 6, 3)).save(dest / "rock.png")
    crop_cell(forest, 5, 0).save(dest / "flowers.png")
    copy("environments/props/tree_oak.png", "tree_broad.png")
    copy("environments/props/tree_willow.png", "tree_round.png")
    copy("environments/props/tree_pine.png", "tree_pine.png")
    copy("environments/props/well.png", "tree_small.png")
    copy("furniture/barrels/barrel_wood.png", "barrel.png")
    copy("furniture/crates/crate_wood.png", "crate.png")
    copy("animations/fire/campfire.png", "fire.png")
    copy("animations/torches/torch_stand.png", "torch.png")

    # Three tower bodies and their ranger crew (four-frame side idle/attack).
    copy("buildings/wizard_towers/tower_druid.png", "tower_wood_idle.png")
    copy("buildings/wizard_towers/tower_arcane.png", "tower_stone_idle.png")
    copy("buildings/wizard_towers/tower_frost.png", "tower_iron_idle.png")
    archer = read(ARCHER_PRESET)
    scale_frames(row_strip(archer, 2, 4), 48).save(dest / "archer_idle.png")
    scale_frames(row_strip(archer, 11, 4), 48).save(dest / "archer_attack.png")

    # Spearmen: actual spear layers from the pack across wood/stone/iron tiers.
    wood_spear = compose(pack, SPEAR_WOOD)
    stone_spear = compose(pack, SPEAR_STONE)
    iron_spear = compose(pack, SPEAR_IRON)
    row_strip(wood_spear, 2, 4).save(dest / "spear_wood_idle.png")
    row_strip(wood_spear, 11, 4).save(dest / "spear_wood_attack.png")
    row_strip(stone_spear, 2, 4).save(dest / "spear_stone_idle.png")
    row_strip(stone_spear, 11, 4).save(dest / "spear_stone_attack.png")
    row_strip(iron_spear, 2, 4).save(dest / "spear_iron_idle.png")
    row_strip(iron_spear, 11, 4).save(dest / "spear_iron_attack.png")

    # Enemies keep the engine's 48 px runtime cell (the renderer draws them at
    # different scales); the pack's 32 px frames are scaled 1.5x with nearest.
    for prefix, relative in ENEMIES:
        sheet = read(relative)
        for direction, (walk_row, attack_row) in DIRECTIONS.items():
            scale_frames(row_strip(sheet, walk_row, 6), 48).save(dest / f"{prefix}_{direction}_walk.png")
            scale_frames(row_strip(sheet, attack_row, 4), 48).save(dest / f"{prefix}_{direction}_attack.png")

    # Blueprint icons from the same sprites.
    fence_tile = remove_green_screen(crop_cell(village, 5, 3))
    fit_icon(fence_tile).save(dest / "icon_wall_wood.png")
    fit_icon(load(dest / "wall_stone.png")).save(dest / "icon_wall_stone.png")
    fit_icon(load(dest / "wall_iron.png")).save(dest / "icon_wall_iron.png")
    fit_icon(row_strip(wood_spear, 2, 1)).save(dest / "icon_spear_wood.png")
    fit_icon(row_strip(stone_spear, 2, 1)).save(dest / "icon_spear_stone.png")
    fit_icon(row_strip(iron_spear, 2, 1)).save(dest / "icon_spear_iron.png")
    fit_icon(load(dest / "tower_wood_idle.png")).save(dest / "icon_bow_wood.png")
    fit_icon(load(dest / "tower_stone_idle.png")).save(dest / "icon_bow_stone.png")
    fit_icon(load(dest / "tower_iron_idle.png")).save(dest / "icon_bow_iron.png")

    # License copies and a short provenance note travel with the runtime art.
    license_source = pack / "LICENSE"
    if not license_source.exists():
        raise FileNotFoundError(license_source)
    shutil.copyfile(license_source, dest.parent / "LICENSE-rpg-pixel-pack.txt")

    match = re.search(r"-([0-9a-f]{7,40})$", pack.name)
    revision = match.group(1) if match else "see repository"
    (dest / "SOURCES.txt").write_text(
        "RPG Pixel Pack runtime sprites — CC0 1.0 Universal (public domain)\n"
        "Author: Jaineil Ran (JaKing)\n"
        "Source: https://github.com/JaiGod/rpg-pixel-pack\n"
        f"Source revision: {revision}\n"
        "License: game/art/cc0/LICENSE-rpg-pixel-pack.txt and LICENSE-CC0-1.0.txt\n\n"
        "Prepared by tools/prepare_cc0_assets.py from one pack:\n"
        "- ground_grass_*: environments/tilesets/forest.png (row 0, columns 0-3)\n"
        "- ground_dirt_*: environments/tilesets/forest.png (row 3, columns 0-1)\n"
        "- ground_stone_*: environments/tilesets/castle.png (row 0, columns 0-3)\n"
        "- keep: buildings/castles/castle_royal.png\n"
        "- towers: buildings/wizard_towers/tower_druid.png, tower_arcane.png,\n"
        "  tower_frost.png\n"
        "- archer: characters/presets/ranger/ranger_woodland_male.png\n"
        "- spearmen: characters/layers/male composed from body, legs, torso, hair,\n"
        "  head, weapon and offhand layers; see SPEAR_* in the prep script\n"
        "- enemies: monsters/goblins/goblin_grunt.png, monsters/orcs/orc_warrior.png,\n"
        "  monsters/goblins/goblin_shaman.png, monsters/goblins/goblin_bomber.png\n"
        "- trees, well, barrel, crate: environments/props and furniture\n"
        "- fire and torch: animations/fire/campfire.png, animations/torches/torch_stand.png\n"
        "- wall_stone, fence, rock: village/castle tile atlases; green screens keyed\n"
        "  out and wall tiles resized for the 44 px game grid\n"
        "- wall_iron: wall_stone cooled to steel and given brass rivets\n"
        "- flowers: environments/tilesets/forest.png (decorated base tile with mushrooms)\n"
        "\n"
        "All modifications of the CC0 art remain public domain.\n",
        encoding="utf-8",
    )

    pngs = sorted(dest.glob("*.png"))
    print(f"Prepared {len(pngs)} CC0 runtime sprites in {dest}")
    for path in pngs:
        with Image.open(path) as image:
            print(f"  {path.name:28s} {image.width:4d}x{image.height:<4d} {path.stat().st_size / 1024:6.1f} KB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
