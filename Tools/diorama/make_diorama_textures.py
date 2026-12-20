#!/usr/bin/env python3
"""Procedural tileable detail textures for the 2.5D diorama.

Textures are near-neutral luminance maps (mean ~0.82) multiplied by the
material base colour in DioramaTriplanar.shader, so the unified dusk
palette is preserved while flat plastic surfaces gain brick courses,
roof tiles, stone slabs, wood grain, asphalt speckle etc.

All patterns wrap seamlessly (periodic value noise + aligned courses).
Output: Assets/_Project/Art3D/Diorama/Textures/<name>.png (256x256).
"""
import math
import os
import random

from PIL import Image

SIZE = 256
OUT = os.path.join(os.path.dirname(__file__), "..", "..",
                   "Assets/_Project/Art3D/Diorama/Textures")


def periodic_noise(rng, cells):
    grid = [[rng.random() for _ in range(cells)] for _ in range(cells)]

    def sample(x, y):
        fx, fy = x / SIZE * cells, y / SIZE * cells
        ix, iy = int(fx) % cells, int(fy) % cells
        jx, jy = (ix + 1) % cells, (iy + 1) % cells
        tx, ty = fx - int(fx), fy - int(fy)
        tx = tx * tx * (3 - 2 * tx)
        ty = ty * ty * (3 - 2 * ty)
        a = grid[iy][ix] * (1 - tx) + grid[iy][jx] * tx
        b = grid[jy][ix] * (1 - tx) + grid[jy][jx] * tx
        return a * (1 - ty) + b * ty
    return sample


def fbm(rng, base=4, octaves=4):
    layers = [(periodic_noise(rng, base << i), 0.5 ** i)
              for i in range(octaves)]
    total = sum(w for _, w in layers)
    return lambda x, y: sum(f(x, y) * w for f, w in layers) / total


def render(name, fn):
    img = Image.new("L", (SIZE, SIZE))
    px = img.load()
    for y in range(SIZE):
        for x in range(SIZE):
            v = max(0.0, min(1.0, fn(x, y)))
            px[x, y] = int(v * 255)
    path = os.path.normpath(os.path.join(OUT, name + ".png"))
    img.save(path)
    print("wrote", path)


def brick(rng):
    noise = fbm(rng, 4)
    bh, bw, mortar = 32, 64, 4

    def fn(x, y):
        row = y // bh
        xx = (x + (bw // 2 if row % 2 else 0)) % SIZE
        if y % bh < mortar or xx % bw < mortar:
            base = 0.55
        else:
            cell = ((row * 7 + xx // bw * 13) % 5) / 5.0
            base = 0.78 + cell * 0.16
            # per-brick top light / bottom shade
            base += (1 - (y % bh) / bh) * 0.06
        return base + (noise(x, y) - 0.5) * 0.22
    return fn


def plaster(rng):
    noise, fine = fbm(rng, 4), fbm(rng, 32, 3)
    stain = fbm(rng, 2, 2)
    return lambda x, y: (0.84 + (noise(x, y) - 0.5) * 0.16
                         + (fine(x, y) - 0.5) * 0.10
                         - max(0.0, stain(x, y) - 0.62) * 0.35)


def concrete(rng):
    noise, fine = fbm(rng, 4), fbm(rng, 32, 3)
    return lambda x, y: (0.82 + (noise(x, y) - 0.5) * 0.18
                         + (fine(x, y) - 0.5) * 0.14)


def roof_tile(rng):
    noise = fbm(rng, 8)
    tw, th = 32, 42

    def fn(x, y):
        row = y // th
        xx = (x + (tw // 2 if row % 2 else 0)) % SIZE
        u = (xx % tw) / tw
        v = (y % th) / th
        # curved tile: bright centre ridge, dark grooves + shadow lip
        base = 0.62 + math.sin(u * math.pi) * 0.30
        if v > 0.88:
            base *= 0.55
        elif v < 0.08:
            base *= 1.08
        return base + (noise(x, y) - 0.5) * 0.14
    return fn


def stone_slab(rng):
    noise = fbm(rng, 4)
    fine = fbm(rng, 32, 3)
    sw, sh, gap = 128, 85, 5

    def fn(x, y):
        row = y // sh
        xx = (x + (sw // 2 if row % 2 else 0)) % SIZE
        if y % sh < gap or xx % sw < gap:
            return 0.48 + (fine(x, y) - 0.5) * 0.1
        cell = ((row * 11 + xx // sw * 7) % 4) / 4.0
        return (0.76 + cell * 0.14 + (noise(x, y) - 0.5) * 0.16
                + (fine(x, y) - 0.5) * 0.10)
    return fn


def sidewalk(rng):
    noise, fine = fbm(rng, 4), fbm(rng, 32, 3)

    def fn(x, y):
        if x % 128 < 4 or y % 128 < 4:
            return 0.52
        return (0.82 + (noise(x, y) - 0.5) * 0.14
                + (fine(x, y) - 0.5) * 0.16)
    return fn


def asphalt(rng):
    noise, fine = fbm(rng, 8), fbm(rng, 64, 2)
    return lambda x, y: (0.78 + (noise(x, y) - 0.5) * 0.20
                         + (fine(x, y) - 0.5) * 0.30)


def dirt(rng):
    noise, fine = fbm(rng, 4), fbm(rng, 32, 3)
    return lambda x, y: (0.80 + (noise(x, y) - 0.5) * 0.30
                         + (fine(x, y) - 0.5) * 0.20)


def wood(rng):
    noise = fbm(rng, 4)
    plank = 64

    def fn(x, y):
        if y % plank < 3:
            return 0.45
        grain = math.sin((y + noise(x, y) * 26) * 0.55) * 0.5 + 0.5
        return 0.74 + grain * 0.18 + (noise(x, y) - 0.5) * 0.12
    return fn


def fabric(rng):
    noise = fbm(rng, 8)
    return lambda x, y: (0.84 + ((x + y) % 4 < 2) * 0.05
                         + (noise(x, y) - 0.5) * 0.12)


def leaf(rng):
    noise, fine = fbm(rng, 8), fbm(rng, 32, 3)
    return lambda x, y: (0.72 + (noise(x, y) - 0.5) * 0.30
                         + (fine(x, y) - 0.5) * 0.28)


def hay(rng):
    noise = fbm(rng, 8)

    def fn(x, y):
        strand = math.sin((x + y * 2 + noise(x, y) * 30) * 0.9)
        return 0.80 + strand * 0.10 + (noise(x, y) - 0.5) * 0.16
    return fn


def metal(rng):
    noise = fbm(rng, 4)
    return lambda x, y: (0.86 + math.sin(y * 2.2) * 0.03
                         + (noise(x, y) - 0.5) * 0.10)


def clay(rng):
    noise = fbm(rng, 4)
    return lambda x, y: (0.84 + math.sin(y * 0.35) * 0.04
                         + (noise(x, y) - 0.5) * 0.14)


def main():
    os.makedirs(os.path.normpath(OUT), exist_ok=True)
    makers = {
        "tex_brick": brick, "tex_plaster": plaster,
        "tex_concrete": concrete, "tex_roof_tile": roof_tile,
        "tex_stone_slab": stone_slab, "tex_sidewalk": sidewalk,
        "tex_asphalt": asphalt, "tex_dirt": dirt, "tex_wood": wood,
        "tex_fabric": fabric, "tex_leaf": leaf, "tex_hay": hay,
        "tex_metal": metal, "tex_clay": clay,
    }
    for i, (name, maker) in enumerate(sorted(makers.items())):
        render(name, maker(random.Random(20261220 + i)))


if __name__ == "__main__":
    main()
