#!/usr/bin/env python3
"""2D角色 x 2.5D街道 画风融合试点预览（不接入游戏）。
背景: diorama_street_prototype.png（先修掉图中旧主角）
角色: Tools/rig2d/sample_output/v4/ 分层部件按 rig.json bbox/order 拼装
产出: fusion_before.png / fusion_after.png / fusion_grayscale.png
"""
import json
from pathlib import Path
from PIL import Image, ImageEnhance, ImageFilter, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = Path(__file__).resolve().parent
BG_SRC = Path.home() / "workspace/your_files/luoxiang2-unity3d/shots/diorama_street_prototype.png"
V4 = ROOT / "Tools/rig2d/sample_output/v4"
GROUND_Y = 614          # 人行道地面线（脚底）
HERO = ("LuoXiang", 545, 345, False)    # 名字, 中心x, 高, 是否镜像
ENEMY = ("HoeFarmer", 935, 305, True)   # 镜像朝左对峙


def assemble(name):
    d = V4 / name
    rig = json.loads((d / "rig.json").read_text())
    canvas = Image.new("RGBA", tuple(rig["canvas"]), (0, 0, 0, 0))
    for part in sorted(rig["parts"].values(), key=lambda p: p["order"]):
        img = Image.open(d / part["file"]).convert("RGBA")
        dy = -20 if part["file"] == "weapon.png" and name == "LuoXiang" else 0
        canvas.alpha_composite(img, (part["bbox"][0], part["bbox"][1] + dy))
    return canvas.crop(canvas.getbbox())


def clean_bg():
    bg = Image.open(BG_SRC).convert("RGB")
    # 修掉原型图里已站着的旧主角 (约 x500-598, y335-615): 用右侧货架区镜像覆盖
    patch = bg.crop((598, 335, 696, 615)).transpose(Image.FLIP_LEFT_RIGHT).convert("RGBA")
    mask = Image.new("L", patch.size, 255)
    mp = mask.load()
    for x in range(patch.width):  # 左右各 14px 羽化, 消接缝
        f = min(1.0, x / 14, (patch.width - 1 - x) / 14)
        for y in range(patch.height):
            mp[x, y] = int(255 * f)
    bg.paste(patch, (500, 335), mask)
    # 地面旧影子: 用左侧干净人行道覆盖
    bg.paste(bg.crop((330, 600, 430, 620)), (500, 600))
    return bg


def place(bg, char, cx, height, flip):
    w = round(char.width * height / char.height)
    c = char.resize((w, height), Image.LANCZOS)
    if flip:
        c = c.transpose(Image.FLIP_LEFT_RIGHT)
    bg.alpha_composite(c, (cx - w // 2, GROUND_Y - height))
    return w


def treat_char(char, sat, bright, warm):
    rgb = ImageEnhance.Color(char.convert("RGB")).enhance(sat)
    rgb = ImageEnhance.Brightness(rgb).enhance(bright)
    r, g, b = rgb.split()
    r = r.point(lambda v: min(255, int(v * warm[0])))
    b = b.point(lambda v: int(v * warm[1]))
    out = Image.merge("RGB", (r, g, b)).convert("RGBA")
    out.putalpha(char.getchannel("A"))
    # 脚部渐暗融入地面: 底部 20% 线性压到 0.68
    px = out.load()
    h = out.height
    start = int(h * 0.80)
    for y in range(start, h):
        f = 1.0 - 0.32 * (y - start) / max(1, h - start)
        for x in range(out.width):
            pr, pg, pb, pa = px[x, y]
            if pa:
                px[x, y] = (int(pr * f), int(pg * f), int(pb * f), pa)
    # 深紫褐描边: alpha 膨胀一圈垫在角色后
    alpha = out.getchannel("A")
    dilated = alpha.filter(ImageFilter.MaxFilter(5))
    outline = Image.new("RGBA", out.size, (58, 36, 46, 255))
    outline.putalpha(dilated)
    outline.alpha_composite(out)
    return outline


def soft_shadow(bg, cx, w):
    layer = Image.new("RGBA", bg.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    d.ellipse([cx - w * 0.48, GROUND_Y - 14, cx + w * 0.48, GROUND_Y + 14],
              fill=(38, 28, 34, 185))
    d.ellipse([cx - w * 0.26, GROUND_Y - 7, cx + w * 0.26, GROUND_Y + 7],
              fill=(30, 22, 28, 170))
    bg.alpha_composite(layer.filter(ImageFilter.GaussianBlur(7)))


def main():
    hero, enemy = assemble(HERO[0]), assemble(ENEMY[0])
    base = clean_bg()

    # before: 原样合成, 无任何融合处理/无影
    before = base.convert("RGBA")
    place(before, hero, HERO[1], HERO[2], HERO[3])
    place(before, enemy, ENEMY[1], ENEMY[2], ENEMY[3])
    before.convert("RGB").save(OUT / "fusion_before.png")

    # after: 背景降饱和25%/降对比15%/傍晚暖橘统一色调; 角色保饱和+描边+贴地影
    bg = ImageEnhance.Color(base).enhance(0.75)
    bg = ImageEnhance.Contrast(bg).enhance(0.85)
    bg = ImageEnhance.Brightness(bg).enhance(0.97)
    r, g, b = bg.split()
    r = r.point(lambda v: min(255, int(v * 1.07)))
    b = b.point(lambda v: int(v * 0.87))
    bg = Image.merge("RGB", (r, g, b))
    warm = Image.new("RGB", bg.size, (255, 166, 88))
    bg = Image.blend(bg, warm, 0.07).convert("RGBA")

    hero_t = treat_char(hero, sat=1.14, bright=1.04, warm=(1.04, 0.94))
    enemy_t = treat_char(enemy, sat=1.02, bright=0.94, warm=(1.02, 0.96))
    for char, (_, cx, h, flip) in [(hero_t, HERO), (enemy_t, ENEMY)]:
        soft_shadow(bg, cx, round(char.width * h / char.height))
    place(bg, hero_t, HERO[1], HERO[2], HERO[3])
    place(bg, enemy_t, ENEMY[1], ENEMY[2], ENEMY[3])
    bg.convert("RGB").save(OUT / "fusion_after.png")

    # grayscale: after 转黑白验明度分层
    bg.convert("L").convert("RGB").save(OUT / "fusion_grayscale.png")
    print("done", [str(OUT / n) for n in
          ("fusion_before.png", "fusion_after.png", "fusion_grayscale.png")])


if __name__ == "__main__":
    main()
