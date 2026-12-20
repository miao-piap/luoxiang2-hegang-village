#!/usr/bin/env python3
"""模板毛病清理 v4（工人2，只产资产/工具脚本，不写 Assets/、不改游戏
脚本/场景、不跑构建、不上传、不比赛、不用付费素材）。

背景：v3 待用户拍板（鞋换回原图纹理方向、主角裤宽/鞋大小、工装杆/锯齿、
农民鞋大小），拍板前不接入。v4 只清 v3 已明确的毛病，不改已定方向
（鞋仍用原图纹理）：
- 夏威松小腿白补丁仍可见 + 裤脚深色横条（v2 cuff 带残段）。
- 农民鞋偏小 + 裤脚深色块（小腿 cuff 方块 + 鞋部件上半深块）。
- 工装马甲镜像锯齿纹 + 肩后杆头（杆头烘在 head 部件里，远腿/远臂也烘着杆）。
- 主角裤偏宽、鞋相对裤腿偏小。

做法（同组一份形状套全部、颜色/纹理从各角色源图/v3 采样，不逐角色手修）：
- 先拷贝 redraw_src_v3 -> redraw_src_v4（v3 保留不动；v3 源缺失时先跑 v3）。
- 夏威松小腿：亮补丁按列上下插值填掉，横条区用上方裤纹纵向拉伸重铺。
- 主角裤腿：大腿+小腿裤区按行向中心收窄（同一收窄比），鞋底条略放大，
  鞋仍是原图纹理。
- 农民：小腿下段用上方裤纹重铺成收口裤脚（去深色方块），鞋纹理放大
  填满鞋部件画布、去鞋部件上半深块与鞋底横线残段。
- 工装：躯干杆带改左侧马甲纹理拉伸填充（代替 v3 镜像，消锯齿缝），
  近前臂同法；head 肩后杆头、远腿杆、远臂杆按模板杆带擦除/横向插值填。

产物：Tools/rig2d/sample_output/redraw_src_v4/ -> 管线跑到 sample_output/v4/
重跑顺序见 sample_output/v4/V4-MANIFEST.md；
注意：重生成名册（make_enemy_roster30 等）后要重跑 fix_all_feet.py，
否则脚部修复被覆盖。
"""
import os, sys, shutil
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import redraw_template_lower as v2

ROOT = v2.ROOT
SRC3 = f"{ROOT}/Tools/rig2d/sample_output/redraw_src_v3"
OUT = f"{ROOT}/Tools/rig2d/sample_output/redraw_src_v4"


def load_out(char, part):
    return Image.open(f"{OUT}/{char}/{part}.png").convert("RGBA")


def save(char, part, im):
    im.save(f"{OUT}/{char}/{part}.png")
    print("v4", char, part, flush=True)


# ---------- 通用填充工具（模板级，颜色/纹理全从图里采样） ----------
def row_spans(a):
    """每行不透明像素的左右界。"""
    spans = []
    for y in range(a.shape[0]):
        xs = np.where(a[y, :, 3] > 128)[0]
        spans.append((xs.min(), xs.max()) if len(xs) else None)
    return spans


def stretch_rows(im, y0, y1, src_y0, src_y1):
    """把 src_y0..src_y1 的纹理纵向拉伸重铺到 y0..y1（只填原不透明区，
    按行内相对位置采样）。治横条/深块：纹理来自同一条裤子。"""
    a = np.asarray(im).astype(np.float32)
    spans = row_spans(a)
    out = a.copy()
    for y in range(y0, min(y1, a.shape[0])):
        if spans[y] is None:
            continue
        sy = int(src_y0 + (y - y0) * (src_y1 - src_y0) / max(y1 - y0, 1))
        sy = min(max(sy, 0), a.shape[0] - 1)
        if spans[sy] is None:
            continue
        x0, x1 = spans[y]
        sx0, sx1 = spans[sy]
        src_x = np.linspace(sx0, sx1, x1 - x0 + 1)
        for ch in range(3):
            out[y, x0:x1 + 1, ch] = np.interp(src_x, np.arange(a.shape[1]),
                                              a[sy, :, ch])
        out[y, x0:x1 + 1, 3] = 255
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def inpaint_bright(im, y0, y1, lum_min=145):
    """亮色补丁（白膝盖块）：逐列用补丁上下干净像素插值填掉。"""
    a = np.asarray(im).astype(np.float32)
    lum = a[:, :, :3].mean(axis=2)
    sat = a[:, :, :3].max(axis=2) - a[:, :, :3].min(axis=2)
    bad = (a[:, :, 3] > 128) & (lum > lum_min) & (sat < 70)
    bad[:y0] = False
    bad[y1:] = False
    # 补丁边缘一圈也算坏，避免留亮边
    bad = np.asarray(Image.fromarray((bad * 255).astype(np.uint8))
                     .filter(ImageFilter.MaxFilter(5))) > 0
    bad &= a[:, :, 3] > 128
    bad[:y0] = False
    bad[y1:] = False
    out = a.copy()
    for x in range(a.shape[1]):
        col_bad = np.where(bad[:, x])[0]
        if not len(col_bad):
            continue
        good = np.where((a[:, x, 3] > 128) & ~bad[:, x])[0]
        if len(good) < 2:
            continue
        for ch in range(3):
            out[col_bad, x, ch] = np.interp(col_bad, good, a[good, x, ch])
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def squeeze_rows(im, y0, y1, factor, cx=None, blend=6):
    """裤区按行向中心收窄 factor 倍（纹理随形压缩，不平涂）。
    y1 附近 blend 行渐变回原宽，接鞋口不跳变。"""
    a = np.asarray(im).astype(np.float32)
    h, w = a.shape[:2]
    out = a.copy()
    out[y0:y1] = 0
    spans = row_spans(a)
    for y in range(y0, min(y1, h)):
        if spans[y] is None:
            continue
        x0, x1 = spans[y]
        c = cx if cx is not None else (x0 + x1) / 2
        f = factor
        if y > y1 - blend:
            f = factor + (1 - factor) * (y - (y1 - blend)) / blend
        nx0 = int(round(c + (x0 - c) * f))
        nx1 = int(round(c + (x1 - c) * f))
        src_x = np.linspace(x0, x1, nx1 - nx0 + 1)
        for ch in range(4):
            out[y, nx0:nx1 + 1, ch] = np.interp(src_x, np.arange(w), a[y, :, ch])
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def scale_strip(im, y0, factor, anchor_x):
    """鞋底条（y0 以下）横向放大 factor 倍，锚点 anchor_x 不动、底贴地。"""
    w, h = im.size
    strip = im.crop((0, y0, w, h))
    nw = int(round(w * factor))
    strip = strip.resize((nw, h - y0), Image.LANCZOS)
    base = np.asarray(im).copy()
    base[y0:, :, 3] = 0
    out = Image.fromarray(base, "RGBA")
    out.alpha_composite(strip, (int(round(anchor_x - anchor_x * factor)), y0))
    return out


def band_fill_stretch(im, band_fn, src_w=38, gap=4):
    """杆带填充：每行杆带 [x0,x1] 用其左侧 src_w 宽纹理拉伸填满，
    边缘 5px 羽化。代替镜像（镜像会把马甲菱形纹翻成锯齿缝）。"""
    a = np.asarray(im).astype(np.float32)
    h, w = a.shape[:2]
    out = a.copy()
    for y in range(h):
        x0, x1 = band_fn(y)
        x0, x1 = int(x0), int(x1)
        sx1 = x0 - gap
        sx0 = sx1 - src_w
        if sx0 < 0 or x1 >= w or x1 <= x0:
            continue
        if a[y, sx0:sx1, 3].max() < 128:
            continue
        src_x = np.linspace(sx0, sx1, x1 - x0 + 1)
        for ch in range(3):
            fill = np.interp(src_x, np.arange(w), a[y, :, ch])
            # 只在原不透明区填，轮廓外不长肉
            m = a[y, x0:x1 + 1, 3] > 128
            seg = out[y, x0:x1 + 1, ch]
            seg[m] = fill[m]
            out[y, x0:x1 + 1, ch] = seg
        out[y, x0:x1 + 1, 3] = np.maximum(out[y, x0:x1 + 1, 3],
                                          a[y, x0:x1 + 1, 3])
    im2 = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")
    # 轻微纵向平滑消行间锯齿，只动杆带邻域由调用方保证范围小
    return im2


def erase_rod(im, p0, p1, half_w, fill_left=False):
    """擦模板杆带：杆内像素横向插值（左右都有肉）或变透明（贴背景侧）。"""
    a = np.asarray(im).astype(np.float32)
    h, w = a.shape[:2]
    out = a.copy()
    for y in range(h):
        t = (y - p0[1]) / max(p1[1] - p0[1], 1)
        if t < -0.05 or t > 1.05:
            continue
        cx = p0[0] + (p1[0] - p0[0]) * min(max(t, 0), 1)
        x0, x1 = int(cx - half_w), int(cx + half_w)
        x0, x1 = max(x0, 0), min(x1, w - 1)
        left = a[y, x0 - 3] if x0 >= 3 else None
        right = a[y, x1 + 3] if x1 + 3 < w else None
        for x in range(x0, x1 + 1):
            if left is not None and left[3] > 128 and \
                    right is not None and right[3] > 128:
                f = (x - x0) / max(x1 - x0, 1)
                out[y, x, :3] = left[:3] * (1 - f) + right[:3] * f
                out[y, x, 3] = 255
            elif right is not None and right[3] > 128 and \
                    (left is None or left[3] <= 128):
                out[y, x, 3] = 0          # 背景侧：杆头直接擦掉
            elif left is not None and left[3] > 128 and \
                    (right is None or right[3] <= 128):
                if fill_left:
                    out[y, x, :3] = left[:3] * 0.92
                    out[y, x, 3] = 255
                else:
                    out[y, x, 3] = 0
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


# ---------- 主角：白补丁/横条清理 + 裤收窄 + 鞋略放大（同一方法） ----------
# part: (裤区收窄行范围, 鞋底条起始行, 鞋放大锚点)
HERO_LEGS = {
    "LuoXiang": {
        "legNearThigh": ((0, 145), None, None),
        "legFarThigh": ((0, 135), None, None),
        "legNearShin": ((0, 78), 70, 12),
        "legFarShin": ((0, 72), 66, 10),
    },
    "XiaWeisong": {
        "legNearThigh": ((0, 133), None, None),
        "legFarThigh": ((0, 131), None, None),
        "legNearShin": ((0, 76), 68, 14),
        "legFarShin": ((0, 68), 60, 16),
    },
}
PANTS_SQUEEZE = 0.87
SHOE_SCALE = 1.05


def heroes():
    # 夏威松小腿先清白补丁+横条，再统一收窄
    for part, (band_y0, band_y1, src_y0, src_y1) in {
            "legNearShin": (44, 66, 14, 44),
            "legFarShin": (40, 60, 12, 40)}.items():
        im = load_out("XiaWeisong", part)
        im = inpaint_bright(im, 0, band_y1)
        im = stretch_rows(im, band_y0, band_y1, src_y0, src_y1)
        a = np.asarray(im).copy()
        # 裤脚横条凸出裤腿轮廓的残段 + 鞋口上方平板深色块：按裤腿轮廓裁掉
        cx = 54 if part == "legNearShin" else 46
        for y in range(band_y0, band_y1 + 12):
            half = 31 - (y - band_y0) // 6
            a[y, :max(cx - half, 0), 3] = 0
            a[y, cx + half:, 3] = 0
        lum = a[:, :, :3].astype(np.float32).mean(axis=2)
        bar = (lum < 34) & (a[:, :, 3] > 128)
        bar[:band_y1 + 8] = False
        bar[band_y1 + 38:] = False
        a[bar, 3] = 0
        save("XiaWeisong", part, Image.fromarray(a, "RGBA"))
    for char, parts in HERO_LEGS.items():
        for part, ((y0, y1), shoe_y, anchor) in parts.items():
            im = load_out(char, part)
            im = squeeze_rows(im, y0, y1, PANTS_SQUEEZE)
            if shoe_y is not None:
                im = scale_strip(im, shoe_y, SHOE_SCALE, anchor)
            save(char, part, im)


# ---------- 农民模板：裤脚深块重铺 + 鞋放大（惠及 6 个） ----------
def farmer():
    for char in v2.FARMER:
        for part in ("legNearShin", "legFarShin"):
            im = load_out(char, part)
            # 下段深色方块区用上方裤纹纵向拉伸重铺，再收窄成裤脚
            im = stretch_rows(im, 54, 96, 16, 54)
            im = squeeze_rows(im, 54, 98, 0.82, blend=4)
            a = np.asarray(im).copy()
            a[98:, :, 3] = 0      # 鞋部件盖住脚踝以下，不留深块尾巴
            save(char, part, Image.fromarray(a, "RGBA"))
        for part, shoe_y0 in (("shoeNear", 24), ("shoeFar", 13)):
            im = load_out(char, part)
            w, h = im.size
            shoe = im.crop((0, shoe_y0, w, h - 4))      # 原布鞋纹理(去鞋底横线)
            shoe = shoe.resize((w, h - 6), Image.LANCZOS)  # 放大填满画布
            out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
            out.alpha_composite(shoe, (0, 6))
            # 窄脚踝柱：裤纹采样自本角色小腿上段，不再是深色方块
            shin = load_out(char, "legNearShin")
            pants = v2.median_color(shin, (14, 10, 54, 48))
            a = np.asarray(out).astype(np.float32)
            for y in range(0, 16):
                half = 9 - y // 6
                cx = w // 2 - 4
                shade_f = np.linspace(0.72, 1.05, half * 2)
                for i, x in enumerate(range(cx - half, cx + half)):
                    if 0 <= x < w and a[y, x, 3] < 128:
                        a[y, x, :3] = np.array(pants) * shade_f[i]
                        a[y, x, 3] = 255
            save(char, part, Image.fromarray(
                np.clip(a, 0, 255).astype(np.uint8), "RGBA"))


# ---------- 工装模板：马甲去锯齿 + 杆头/杆残段擦除（惠及 5 个） ----------
def work():
    for char in v2.WORK:
        # 躯干：从原图重做杆带（v3 镜像已污染带内纹理），左侧纹理拉伸填
        orig = v2.load(char, "torso")
        h = orig.size[1]

        def torso_band(y, h=h):
            cx = 74 + 26 * y / h
            half = 20 if 50 <= y <= 92 else 15
            return cx - half, cx + half

        save(char, "torso", band_fill_stretch(orig, torso_band))
        # 近前臂杆残段：同法从原图重做
        orig = v2.load(char, "armNearFore")
        save(char, "armNearFore",
             band_fill_stretch(orig, lambda y: (79, 95) if 24 <= y <= 73
                               else (0, 0), src_w=34))
        # 肩后杆头烘在 head 系部件里：模板杆带擦除（同组几何相同）
        for part in sorted(os.listdir(f"{OUT}/{char}")):
            if part.startswith("head") and part.endswith(".png"):
                name = part[:-4]
                save(char, name,
                     erase_rod(load_out(char, name), (8, 28), (27, 114), 9))
        # 远腿/远臂烘着的杆：模板杆带横向插值/擦除
        save(char, "legFarThigh",
             erase_rod(load_out(char, "legFarThigh"), (47, 4), (71, 130), 6, fill_left=True))
        save(char, "armFar",
             erase_rod(load_out(char, "armFar"), (27, 168), (15, 227), 6))


def main():
    if not os.path.isdir(SRC3):
        print("redraw_src_v3 missing, running v3 first", flush=True)
        import redraw_template_v3 as v3
        v3.main()
    if os.path.isdir(OUT):
        shutil.rmtree(OUT)
    shutil.copytree(SRC3, OUT)
    print(f"staged v3 -> {OUT} (v3 kept untouched)", flush=True)
    heroes(); farmer(); work()
    print("done ->", OUT)


if __name__ == "__main__":
    main()
