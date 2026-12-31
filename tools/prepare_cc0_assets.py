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
    from PIL import Image, ImageDraw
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
    ("standard", "monsters/goblins/goblin_chief.png"),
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


# Hand-authored siege-engine and banner-bearer accessories, drawn in the same
# 32 px palette as the RPG Pixel Pack.  The two machines are project-original
# pixel art so the pack's character-only roster can act as a complete attacker
# army; all are distributed under the same CC0 dedication.
SIEGE_SIZE = 48
SIEGE_OUTLINE = (28, 22, 38, 255)
SIEGE_DARK_WOOD = (60, 39, 23, 255)
SIEGE_WOOD = (116, 73, 40, 255)
SIEGE_LIGHT_WOOD = (164, 108, 62, 255)
SIEGE_HIGHLIGHT = (210, 154, 91, 255)
SIEGE_METAL_DARK = (58, 68, 86, 255)
SIEGE_METAL = (122, 139, 158, 255)
SIEGE_METAL_LIGHT = (200, 214, 226, 255)
SIEGE_WHEEL = (54, 43, 38, 255)
SIEGE_HUB = (186, 148, 94, 255)
SIEGE_STONE = (156, 169, 184, 255)


def _wheel(draw: ImageDraw.ImageDraw, cx: int, cy: int, phase: int) -> None:
    draw.ellipse((cx - 6, cy - 6, cx + 6, cy + 6), fill=SIEGE_OUTLINE)
    draw.ellipse((cx - 4, cy - 4, cx + 4, cy + 4), fill=SIEGE_WHEEL)
    draw.ellipse((cx - 2, cy - 2, cx + 2, cy + 2), fill=SIEGE_HUB)
    dx = [0, 1, 0, -1][phase % 4]
    dy = [-1, 0, 1, 0][phase % 4]
    draw.line((cx, cy, cx + dx * 4, cy + dy * 4), fill=SIEGE_LIGHT_WOOD, width=1)


def _beam(draw: ImageDraw.ImageDraw, start, end, inner, width: int = 4) -> None:
    draw.line((start[0], start[1], end[0], end[1]), fill=SIEGE_OUTLINE, width=width)
    draw.line((start[0], start[1], end[0], end[1]), fill=inner, width=width - 2)


def _catapult_frame(phase: int, attack: bool) -> Image.Image:
    image = Image.new("RGBA", (SIEGE_SIZE, SIEGE_SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    _wheel(draw, 14, 40, phase)
    _wheel(draw, 35, 40, phase)
    draw.rectangle((6, 32, 42, 39), fill=SIEGE_OUTLINE)
    draw.rectangle((8, 33, 40, 37), fill=SIEGE_WOOD)
    draw.line((9, 35, 39, 35), fill=SIEGE_DARK_WOOD, width=1)
    draw.line((21, 33, 21, 37), fill=SIEGE_DARK_WOOD, width=1)
    draw.line((31, 33, 31, 37), fill=SIEGE_DARK_WOOD, width=1)
    _beam(draw, (20, 33), (24, 17), SIEGE_LIGHT_WOOD)
    _beam(draw, (31, 33), (25, 17), SIEGE_WOOD)
    draw.line((21, 29, 29, 29), fill=SIEGE_OUTLINE, width=2)
    if attack:
        end = [(14, 15), (21, 10), (38, 15), (42, 28)][phase]
        loaded = phase == 0
    else:
        end = (14, 15)
        loaded = True
    bx, by = end
    if loaded:
        draw.rectangle((bx - 4, by - 4, bx + 4, by + 2), fill=SIEGE_OUTLINE)
        draw.rectangle((bx - 3, by - 3, bx + 3, by), fill=SIEGE_WOOD)
        draw.rectangle((bx - 2, by - 4, bx + 2, by - 1), fill=SIEGE_OUTLINE)
        draw.ellipse((bx - 2, by - 5, bx + 2, by - 1), fill=SIEGE_STONE)
        draw.point((bx - 1, by - 4), fill=SIEGE_METAL_LIGHT)
    _beam(draw, (25, 31), end, SIEGE_HIGHLIGHT if loaded else SIEGE_LIGHT_WOOD)
    if attack and phase == 1:
        draw.ellipse((bx + 7, by - 9, bx + 11, by - 5), fill=SIEGE_OUTLINE)
        draw.ellipse((bx + 8, by - 8, bx + 10, by - 6), fill=SIEGE_STONE)
    return image


def _ram_frame(phase: int, attack: bool) -> Image.Image:
    image = Image.new("RGBA", (SIEGE_SIZE, SIEGE_SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    _wheel(draw, 13, 40, phase)
    _wheel(draw, 36, 40, phase)
    draw.rectangle((5, 33, 43, 39), fill=SIEGE_OUTLINE)
    draw.rectangle((7, 34, 41, 37), fill=SIEGE_WOOD)
    draw.line((8, 36, 40, 36), fill=SIEGE_DARK_WOOD, width=1)
    for x in (10, 35):
        draw.rectangle((x, 25, x + 3, 35), fill=SIEGE_OUTLINE)
        draw.rectangle((x + 1, 26, x + 2, 34), fill=SIEGE_LIGHT_WOOD)
    offset = [0, 1, 2, 1][phase] if attack else 0
    log_left, log_right = 12 + offset, 39 + offset
    draw.rectangle((log_left, 31, log_right, 35), fill=SIEGE_OUTLINE)
    draw.rectangle((log_left + 1, 32, log_right - 1, 34), fill=SIEGE_LIGHT_WOOD)
    draw.line((log_left + 2, 33, log_right - 2, 33), fill=SIEGE_HIGHLIGHT, width=1)
    hx = log_right
    draw.polygon([(hx, 29), (hx + 5, 30), (hx + 8, 33), (hx + 5, 36), (hx, 37)], fill=SIEGE_OUTLINE)
    draw.polygon([(hx + 1, 30), (hx + 4, 31), (hx + 6, 33), (hx + 4, 35), (hx + 1, 36)], fill=SIEGE_METAL)
    draw.line((hx + 2, 31, hx + 4, 32), fill=SIEGE_METAL_LIGHT, width=1)
    draw.rectangle((hx - 2, 31, hx, 35), fill=SIEGE_METAL_DARK)
    draw.polygon([(7, 29), (41, 29), (35, 18), (13, 18)], fill=SIEGE_OUTLINE)
    draw.polygon([(11, 27), (37, 27), (33, 20), (15, 20)], fill=SIEGE_DARK_WOOD)
    for y in (22, 24, 26):
        draw.line((14, y, 35, y), fill=SIEGE_WOOD if y == 24 else SIEGE_DARK_WOOD, width=1)
    draw.line((21, 20, 19, 27), fill=SIEGE_DARK_WOOD, width=1)
    draw.line((28, 20, 30, 27), fill=SIEGE_DARK_WOOD, width=1)
    draw.line((16, 21, 34, 21), fill=SIEGE_LIGHT_WOOD, width=1)
    return image


def _siege_strip(frames: list[Image.Image]) -> Image.Image:
    strip = Image.new("RGBA", (SIEGE_SIZE * len(frames), SIEGE_SIZE), (0, 0, 0, 0))
    for index, frame in enumerate(frames):
        strip.alpha_composite(frame, (index * SIEGE_SIZE, 0))
    return strip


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

    # The stone golem boss uses a 64x64, 5-column creature sheet: idle, move,
    # attack, hurt and death rows.  Reuse its four move/attack frames for all
    # three game facings; the golem itself is front-facing.
    boss_sheet = read("monsters/bosses/boss_stone_golem.png")
    def boss_strip(row: int) -> Image.Image:
        strip = boss_sheet.crop((0, row * 64, 4 * 64, (row + 1) * 64))
        return strip.resize((4 * 48, 48), NEAREST)

    boss_walk = boss_strip(1)
    boss_attack = boss_strip(2)
    for direction in DIRECTIONS:
        boss_walk.save(dest / f"boss_{direction}_walk.png")
        boss_attack.save(dest / f"boss_{direction}_attack.png")

    # Custom siege machines with four walk and four attack frames.
    catapult_frames = [_catapult_frame(phase, attack=False) for phase in range(4)]
    catapult_attack = [_catapult_frame(phase, attack=True) for phase in range(4)]
    ram_frames = [_ram_frame(phase, attack=False) for phase in range(4)]
    ram_attack = [_ram_frame(phase, attack=True) for phase in range(4)]
    for prefix, walk_frames, attack_frames in [
        ("catapult", catapult_frames, catapult_attack),
        ("ram", ram_frames, ram_attack),
    ]:
        walk_strip = _siege_strip(walk_frames)
        attack_strip = _siege_strip(attack_frames)
        for direction in DIRECTIONS:
            walk_strip.save(dest / f"{prefix}_{direction}_walk.png")
            attack_strip.save(dest / f"{prefix}_{direction}_attack.png")

    # A banner accessory so the goblin chief reads as a standard bearer in
    # battle.  The card icon combines the same two pack images into one badge.
    copy("animations/props/flag_red.png", "flag_red.png")
    chief_sheet = read("monsters/goblins/goblin_chief.png")
    standard_icon = Image.new("RGBA", (40, 32), (0, 0, 0, 0))
    state_banner = read("furniture/decorations/banner_red.png")
    standard_icon.alpha_composite(state_banner.resize((22, 22), NEAREST), (0, 2))
    standard_icon.alpha_composite(row_strip(chief_sheet, 2, 1), (8, 0))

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

    # Attacker icons for the attack picker and the unit encyclopedia.
    attacker_icon_sources = {
        "raider": "monsters/goblins/goblin_grunt.png",
        "shield": "monsters/orcs/orc_warrior.png",
        "torch": "monsters/goblins/goblin_shaman.png",
        "engineer": "monsters/goblins/goblin_bomber.png",
    }
    for enemy_id, relative in attacker_icon_sources.items():
        fit_icon(row_strip(read(relative), 0, 1)).save(dest / f"icon_enemy_{enemy_id}.png")
    fit_icon(standard_icon).save(dest / "icon_enemy_standard_bearer.png")
    fit_icon(boss_sheet.crop((0, 0, 64, 64))).save(dest / "icon_enemy_boss_vanguard.png")
    fit_icon(catapult_frames[0]).save(dest / "icon_enemy_catapult.png")
    fit_icon(ram_frames[0]).save(dest / "icon_enemy_ram.png")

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
        "  monsters/goblins/goblin_shaman.png, monsters/goblins/goblin_bomber.png,\n"
        "  monsters/goblins/goblin_chief.png, monsters/bosses/boss_stone_golem.png\n"
        "- attacker icons and 48 px enemy sheets: generated from the same monster\n"
        "  frames; goblin_chief is the standard-bearer base\n"
        "- catapult and ram sprites/icons: project-original pixel art drawn in the\n"
        "  pack's palette (tools/prepare_cc0_assets.py)\n"
        "- flag_red: animations/props/flag_red.png (carried by the standard bearer)\n"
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
