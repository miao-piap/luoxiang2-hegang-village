#!/usr/bin/env python3
"""Modify the legally-downloaded CC0 city tileset base for Luo2 maps.

Source: Kenney "Platformer Art Buildings" (CC0, kenney.nl) in
Assets/_Project/Art2D/ThirdParty/KenneyPlatformerBuildings/.
The hand-painted LudicArts "City - Game Tileset" the user liked is a
paid pack (USD 10.50 on itch.io, checked 2026-12-20) and the project
rule is never pay, so it was NOT downloaded; this CC0 pack is the
legal base instead.

Modification: same dusk grade as the modeled diorama (desaturate
25% + warm tint) plus a subtle procedural grain so flat tiles sit
next to the textured 2.5D scenery, alpha preserved. Output tiles in
Assets/_Project/Art2D/CityTilesetModified/ + a contact-sheet preview.
"""
import os
import random

from PIL import Image, ImageEnhance

ROOT = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "Assets/_Project/Art2D/ThirdParty",
                   "KenneyPlatformerBuildings/Tiles")
DST = os.path.join(ROOT, "Assets/_Project/Art2D/CityTilesetModified")
PREVIEW = os.path.expanduser(
    "~/workspace/your_files/luoxiang2-unity3d/shots/"
    "city_tileset_modified_preview.png")


def grade(im, rng):
    im = im.convert("RGBA")
    rgb = ImageEnhance.Color(im.convert("RGB")).enhance(0.75)
    px = rgb.load()
    w, h = rgb.size
    for y in range(h):
        for x in range(w):
            r, g, b = px[x, y]
            grain = rng.uniform(-7, 7)
            px[x, y] = (max(0, min(255, int(r * 1.07 + grain))),
                        max(0, min(255, int(g + grain))),
                        max(0, min(255, int(b * 0.90 + grain))))
    out = rgb.convert("RGBA")
    out.putalpha(im.getchannel("A"))
    return out


def main():
    os.makedirs(DST, exist_ok=True)
    names = sorted(f for f in os.listdir(SRC) if f.endswith(".png"))
    rng = random.Random(20261220)
    tiles = []
    for name in names:
        tile = grade(Image.open(os.path.join(SRC, name)), rng)
        tile.save(os.path.join(DST, name))
        tiles.append((name, tile))
    cols, cell = 10, 76
    rows = (len(tiles) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cell, rows * cell), (58, 66, 78))
    for i, (_, tile) in enumerate(tiles):
        x, y = (i % cols) * cell + 3, (i // cols) * cell + 3
        sheet.paste(tile, (x, y), tile)
    os.makedirs(os.path.dirname(PREVIEW), exist_ok=True)
    sheet.save(PREVIEW)
    print("modified", len(tiles), "tiles ->", DST)
    print("preview", PREVIEW)


if __name__ == "__main__":
    main()
