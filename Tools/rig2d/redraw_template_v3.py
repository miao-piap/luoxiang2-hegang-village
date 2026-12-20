#!/usr/bin/env python3
"""模板重画 v3（工人2，只产资产/工具脚本，不写 Assets/、不改游戏脚本/场景、
不跑构建、不上传）。

v2 亲眼问题（qa_before_after + 部件放大）：
- 新鞋平涂成方块/楔子：罗想青色方筒、夏威松尖头楔子+白鞋底厚板、
  保安黑方块靴、农民棕方块鞋；质感比原图鞋更平更矢量。
- 夏威松小腿白膝盖补丁+深色块扭曲后仍在。
- 外卖近前臂成黄色方筒/炮筒，手太小；舞蹈手太小、袖子平涂。
- 工装躯干去杆后横向涂抹成锯齿带，近前臂杆残段还在。

v3 做法（同组一份形状套全部、颜色/纹理从各角色源图采样，不逐角色手修）：
- 先跑 v2 管线到 redraw_src_v3（裤子收窄等保留），再逐模板修复：
- 鞋：用回原图鞋纹理（裁原鞋区缩放进校正后的鞋位，鞋头朝右、平底贴地、
  鞋筒藏进裤脚），不再平涂方块。
- 夏威松小腿：白补丁/深块按行中位裤色软化。
- 舞蹈/外卖前臂：新收窄形状 + 原袖子纹理裁切填充 + 放大带手指的手。
- 工装：躯干杆区用左侧马甲纹理镜像补（代替横向涂抹），近前臂杆残段同法补。

产物：Tools/rig2d/sample_output/redraw_src_v3/ -> 管线跑到 sample_output/v3/
（v2 保留不动）。重跑顺序见 sample_output/v3/V3-MANIFEST.md；
注意：重生成名册后要重跑 fix_all_feet.py，否则脚部修复被覆盖。
"""
import os, sys, shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import redraw_template_lower as v2

ROOT = v2.ROOT
SRC = v2.SRC
OUT = f"{ROOT}/Tools/rig2d/sample_output/redraw_src_v3"
v2.OUT = OUT  # v2 的 save() 写到 v3 源目录


def load_out(char, part):
    return Image.open(f"{OUT}/{char}/{part}.png").convert("RGBA")


def save(char, part, im):
    im.save(f"{OUT}/{char}/{part}.png")
    print("v3", char, part, flush=True)


def paste_shoe(char, part, crop, target, erase_y, leg=None):
    """擦掉 v2 平涂鞋（含裤脚横条），贴原图鞋纹理，再补裤腿柱盖住鞋口。"""
    im = load_out(char, part)
    pants = v2.median_color(im, (10, max(0, erase_y - 26), im.size[0] - 10, erase_y - 4))
    leg_tex_src = im.copy()
    im = v2.erase_below(im, erase_y)
    orig = v2.load(char, part)
    shoe = orig.crop(crop).resize(
        (target[2] - target[0], target[3] - target[1]), Image.LANCZOS)
    im.alpha_composite(shoe, (target[0], target[1]))
    if leg:  # 裤腿柱：从擦除线收到鞋口，盖住鞋筒上沿、无横条
        cx, ht, hb = leg
        big = im.resize((im.size[0] * 4, im.size[1] * 4), Image.LANCZOS)
        d = ImageDraw.Draw(big)
        v2.poly(d, [(cx - ht, erase_y - 2), (cx + ht, erase_y - 2),
                    (cx + hb, target[1] + 14), (cx - hb, target[1] + 14)], pants)
        shape = big.resize(im.size, Image.LANCZOS)
        tex = leg_tex_src.crop((cx - ht, max(0, erase_y - 36), cx + ht, erase_y))
        tex = tex.resize((ht * 2, target[1] + 16 - erase_y), Image.LANCZOS)
        col = Image.new("RGBA", im.size, (0, 0, 0, 0))
        col.alpha_composite(tex, (cx - ht, erase_y - 2))
        a = np.asarray(col).copy()
        a[:, :, 3] = np.minimum(a[:, :, 3], np.asarray(shape)[:, :, 3])
        # 只保留裤腿柱区域，其余恢复鞋图
        mask = np.zeros(a.shape[:2], bool); mask[erase_y - 2:target[1] + 16, :] = True
        base = np.asarray(im).copy(); sel = mask & (a[:, :, 3] > 128); base[sel] = a[sel]
        im = Image.fromarray(base, "RGBA")
        big = im.resize((im.size[0] * 4, im.size[1] * 4), Image.LANCZOS)
        d = ImageDraw.Draw(big)
        v2.line(d, [(cx - hb, target[1] + 13), (cx + hb, target[1] + 13)],
                v2.shade(pants, 0.5), 2, smooth=False)
        im = big.resize(im.size, Image.LANCZOS)
    save(char, part, im)


def clean_shin_patches(char, part, y0, y1):
    """小腿白补丁/深色块：偏离行中位裤色的像素向中位色靠拢。"""
    im = load_out(char, part)
    a = np.asarray(im).astype(np.float32)
    for y in range(y0, min(y1, a.shape[0])):
        m = a[y, :, 3] > 160
        if m.sum() < 12:
            continue
        med = np.median(a[y, m, :3], axis=0)
        lum, mlum = a[y, :, :3].mean(axis=1), med.mean()
        bad = m & ((lum > mlum * 1.55) | (lum < mlum * 0.42))
        a[y, bad, :3] = a[y, bad, :3] * 0.25 + med * 0.75
    save(char, part, Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA"))


def texture_fill(shape_im, orig, box=None):
    """把原图纹理缩放后只填进 shape_im 的 alpha 形状里。"""
    w, h = shape_im.size
    tex = (orig.crop(box) if box else orig).resize((w, h), Image.LANCZOS)
    out = np.asarray(tex).copy()
    alpha = np.asarray(shape_im)[:, :, 3]
    out[:, :, 3] = alpha
    # 形状边缘压暗一圈，保留描边感
    edge = alpha.astype(np.float32) - np.asarray(
        Image.fromarray(alpha).filter(ImageFilter.MinFilter(5))).astype(np.float32)
    out[:, :, :3] = np.clip(
        out[:, :, :3].astype(np.float32) * (1 - np.clip(edge / 255, 0, 1)[..., None] * 0.45),
        0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def heroes():
    paste_shoe("LuoXiang", "legNearShin", (6, 88, 79, 123), (6, 76, 84, 122), 66, leg=(43, 24, 20))
    paste_shoe("LuoXiang", "legFarShin", (3, 84, 61, 112), (4, 74, 70, 111), 64, leg=(32, 20, 17))
    paste_shoe("XiaWeisong", "legNearShin", (3, 84, 107, 121), (7, 74, 105, 120), 62, leg=(54, 26, 22))
    paste_shoe("XiaWeisong", "legFarShin", (10, 74, 96, 110), (11, 66, 97, 109), 56, leg=(44, 23, 19))
    clean_shin_patches("XiaWeisong", "legNearShin", 30, 80)
    clean_shin_patches("XiaWeisong", "legFarShin", 26, 70)
    clean_shin_patches("LuoXiang", "legNearShin", 20, 84)


def guard():
    for char in v2.GUARD:
        paste_shoe(char, "legNearShin", (3, 132, 67, 165), (8, 118, 80, 164), 106, leg=(34, 21, 18))
        paste_shoe(char, "legFarShin", (3, 122, 54, 155), (5, 110, 60, 154), 98, leg=(26, 17, 15))


def farmer():
    for char in v2.FARMER:
        for part in ("shoeNear", "shoeFar"):
            orig = v2.load(char, part)  # 原布鞋纹理放大贴回，替 v2 方块
            w, h = orig.size
            base = v2.erase_below(orig, h - 39)
            shoe = orig.crop((0, h - 27, w, h)).resize((w, 38), Image.LANCZOS)
            base.alpha_composite(shoe, (0, h - 38))
            orig = base
            big = orig.resize((w * 4, h * 4), Image.LANCZOS)
            d = ImageDraw.Draw(big)
            d.line([(4 * 4, (h - 3) * 4), ((w - 5) * 4, (h - 3) * 4)],
                   fill=(40, 32, 28, 255), width=6)
            save(char, part, big.resize((w, h), Image.LANCZOS))


def dance():
    for char in v2.DANCE:
        shape = load_out(char, "armNearFore")
        sleeve = v2.median_color(v2.load(char, "armNearFore"), (15, 10, 70, 60))
        a = np.asarray(shape).copy(); m = a[:, :, 3] > 128
        yy = np.linspace(0.75, 1.15, a.shape[0])[:, None]
        a[:, :, :3] = np.clip(np.array(sleeve) * yy[..., None], 0, 255).astype(np.uint8)
        im = Image.fromarray(a, "RGBA")
        w, h = im.size
        big = im.resize((w * 4, h * 4), Image.LANCZOS)
        d = ImageDraw.Draw(big)
        skin = (226, 178, 148, 255)  # 放大手+手指，握扇姿势
        v2.poly(d, [(6, 12), (26, 14), (30, 30), (24, 44), (16, 38),
                    (12, 46), (8, 36), (4, 42), (3, 26)], skin[:3])
        for fx in (12, 18, 24):
            v2.line(d, [(fx, 28), (fx - 1, 40)], v2.shade(skin[:3], 0.72), 1.5)
        save(char, "armNearFore", big.resize((w, h), Image.LANCZOS))


def delivery():
    for char in v2.DELIVERY:
        orig = v2.load(char, "armNearFore")
        w, h = orig.size
        big = v2.canvas(w, h)
        d = ImageDraw.Draw(big)
        sleeve = v2.median_color(orig, (8, 25, 55, 80))
        # 收窄前臂：肘粗腕细斜向右上，不再方筒
        v2.poly(d, [(4, 30), (30, 16), (58, 20), (66, 34), (58, 52),
                    (30, 64), (10, 62), (2, 46)], sleeve)
        shape = v2.finish(big, w, h)
        im = texture_fill(shape, orig, (0, 10, 70, 89))
        big = im.resize((w * 4, h * 4), Image.LANCZOS)
        d = ImageDraw.Draw(big)
        v2.poly(d, [(56, 19), (70, 22), (70, 44), (58, 48)],
                v2.shade(sleeve, 0.68))  # 袖口
        skin = (224, 174, 142)
        v2.poly(d, [(68, 22), (86, 18), (97, 28), (95, 44), (84, 54),
                    (71, 50), (67, 38)], skin)  # 手掌放大
        for fx, fy in ((92, 26), (95, 35), (92, 44)):
            v2.line(d, [(84, fy - 3), (fx, fy)], v2.shade(skin, 0.7), 1.8)
        save(char, "armNearFore", big.resize((w, h), Image.LANCZOS))
        # 远臂：v2 形状保留，填原袖子纹理去平涂感
        shape = load_out(char, "armFar")
        save(char, "armFar",
             texture_fill(shape, v2.load(char, "armFar"), (15, 0, 85, 170)))


def mirror_fill(char, part, x0, x1, y0, y1):
    """杆区用左侧等宽纹理镜像补，代替横向涂抹。"""
    im = v2.load(char, part)
    a = np.asarray(im).copy()
    src = a[y0:y1, x0 - (x1 - x0):x0][:, ::-1].copy()
    if src.shape[1] == x1 - x0:
        a[y0:y1, x0:x1] = src
    save(char, part, Image.fromarray(a, "RGBA"))


def work():
    for char in v2.WORK:
        # 躯干杆带 (74,0)->(100,201) 斜带：逐行镜像左侧马甲
        im = v2.load(char, "torso")
        a = np.asarray(im).copy()
        h, w = a.shape[:2]
        for y in range(h):
            cx = int(74 + 26 * y / h)
            half = 16 if 50 <= y <= 90 else 11
            x0, x1 = cx - half, cx + half
            if x0 - (x1 - x0) < 0 or x1 > w:
                continue
            a[y, x0:x1] = a[y, x0 - (x1 - x0):x0][::-1]
        save(char, "torso", Image.fromarray(a, "RGBA"))
        # 近前臂杆残段（手下方竖杆）：镜像左侧袖子补
        mirror_fill(char, "armNearFore", 76, 94, 28, 73)


def main():
    if os.path.isdir(OUT):
        shutil.rmtree(OUT)
    os.makedirs(OUT)
    n = 0
    for name in sorted(os.listdir(SRC)):
        if os.path.isfile(f"{SRC}/{name}/rig.json"):
            shutil.copytree(f"{SRC}/{name}", f"{OUT}/{name}")
            n += 1
    print(f"staged {n} -> {OUT}", flush=True)
    v2.luoxiang(); v2.xiaweisong(); v2.guard_template(); v2.farmer_template()
    v2.dance_template(); v2.delivery_template(); v2.work_template()
    print("v2 base done, applying v3 fixes", flush=True)
    heroes(); guard(); farmer(); dance(); delivery(); work()
    print("done ->", OUT)


if __name__ == "__main__":
    main()
