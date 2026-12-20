#!/usr/bin/env python3
"""手机 UI v2 设计稿（2400x1080 长屏）— 只出图，不接入游戏。
风格：哑光纯色 炭黑/旧米白/警示黄，硬描边+硬偏移阴影，无渐变高光。
字体：Noto Sans CJK（开源）。
"""
from PIL import Image, ImageDraw, ImageFont
import math, os

W, H = 2400, 1080
OUT = os.path.dirname(os.path.abspath(__file__))
FONT = "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"
FONT_R = "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"

CHARCOAL = (35, 35, 38)
CREAM = (242, 234, 216)
YELLOW = (255, 196, 0)
RED = (196, 52, 44)
GREEN = (122, 168, 74)   # 罗想兽人绿（哑光）
SKIN = (201, 160, 122)

def font(sz, bold=True):
    return ImageFont.truetype(FONT if bold else FONT_R, sz)

def shadow_circle(d, cx, cy, r, fill, outline=CREAM, ow=4):
    d.ellipse([cx-r+6, cy-r+6, cx+r+6, cy+r+6], fill=(0, 0, 0, 160))
    d.ellipse([cx-r, cy-r, cx+r, cy+r], fill=fill, outline=outline, width=ow)

def shadow_rrect(d, box, rad, fill, outline=CREAM, ow=4):
    x0, y0, x1, y1 = box
    d.rounded_rectangle([x0+6, y0+6, x1+6, y1+6], rad, fill=(0, 0, 0, 160))
    d.rounded_rectangle(box, rad, fill=fill, outline=outline, width=ow)

def label(d, cx, cy, text, sz=30, color=CREAM):
    d.text((cx, cy), text, font=font(sz), fill=color, anchor="mm")

# ---------------- 背景：哑光街道示意（只为衬托 UI，不是场景稿） ----------------
def background():
    img = Image.new("RGB", (W, H), (168, 178, 182))
    d = ImageDraw.Draw(img, "RGBA")
    # 天空纯色块（无渐变）
    d.rectangle([0, 0, W, 620], fill=(176, 186, 188))
    # 远景楼块（哑光灰，硬边）
    blocks = [(0, 180, 420, 700, (140, 148, 150)), (460, 120, 900, 700, (128, 138, 142)),
              (940, 220, 1400, 700, (148, 154, 152)), (1440, 140, 1900, 700, (132, 140, 146)),
              (1940, 200, 2400, 700, (144, 150, 148))]
    for x0, y0, x1, y1, c in blocks:
        d.rectangle([x0, y0, x1, y1], fill=c)
        for wy in range(y0 + 50, y1 - 60, 110):
            for wx in range(x0 + 40, x1 - 70, 110):
                d.rectangle([wx, wy, wx + 56, wy + 70], fill=(104, 114, 118))
    # 店招色块
    d.rectangle([500, 520, 860, 600], fill=(150, 64, 52))
    d.rectangle([1500, 500, 1860, 580], fill=(70, 96, 110))
    # 人行道 + 路面
    d.rectangle([0, 700, W, 800], fill=(158, 152, 140))
    d.rectangle([0, 800, W, H], fill=(92, 92, 96))
    for x in range(60, W, 260):  # 车道线
        d.rectangle([x, 930, x + 130, 948], fill=(220, 214, 196))
    d.line([(0, 700), (W, 700)], fill=(60, 60, 62), width=5)
    d.line([(0, 800), (W, 800)], fill=(60, 60, 62), width=5)

    # 角色示意剪影（胖兽人主角 + 村民敌人），只标位置/遮挡
    # 主角：大肚子兽人
    cx, gy = 1080, 950
    d.ellipse([cx-95, gy-300, cx+95, gy-60], fill=GREEN, outline=CHARCOAL, width=5)      # 身体
    d.ellipse([cx-62, gy-420, cx+62, gy-296], fill=GREEN, outline=CHARCOAL, width=5)      # 头
    d.polygon([(cx-62, gy-380), (cx-118, gy-410), (cx-58, gy-330)], fill=GREEN, outline=CHARCOAL)  # 耳
    d.polygon([(cx+62, gy-380), (cx+118, gy-410), (cx+58, gy-330)], fill=GREEN, outline=CHARCOAL)
    d.rectangle([cx-80, gy-90, cx-28, gy], fill=(58, 58, 66), outline=CHARCOAL, width=4)   # 腿
    d.rectangle([cx+28, gy-90, cx+80, gy], fill=(58, 58, 66), outline=CHARCOAL, width=4)
    d.ellipse([cx-70, gy-16, cx-8, gy+8], fill=CHARCOAL)                                   # 鞋
    d.ellipse([cx+8, gy-16, cx+70, gy+8], fill=CHARCOAL)
    d.line([(cx+80, gy-260), (cx+185, gy-170)], fill=GREEN, width=44)                      # 手臂
    # 锤子（武器在手）
    d.line([(cx+175, gy-185), (cx+245, gy-300)], fill=(110, 78, 48), width=20)
    d.rectangle([cx+205, gy-345, cx+300, gy-275], fill=(120, 124, 130), outline=CHARCOAL, width=5)
    # 敌人村民
    ex, ey = 1520, 950
    d.rectangle([ex-55, ey-260, ex+55, ey-70], fill=(128, 96, 70), outline=CHARCOAL, width=5)
    d.ellipse([ex-48, ey-370, ex+48, ey-274], fill=SKIN, outline=CHARCOAL, width=5)
    d.rectangle([ex-50, ey-80, ex-10, ey], fill=(70, 70, 80), outline=CHARCOAL, width=4)
    d.rectangle([ex+10, ey-80, ex+50, ey], fill=(70, 70, 80), outline=CHARCOAL, width=4)
    d.ellipse([ex-22, ey-330, ex-8, ey-316], fill=RED)  # 被控红眼
    d.ellipse([ex+8, ey-330, ex+22, ey-316], fill=RED)
    return img

# ---------------- UI 层 ----------------
def draw_ui(img):
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    btn_fill = CHARCOAL + (196,)      # 战斗半透明炭黑
    btn_fill_ready = CHARCOAL + (235,)

    # ===== 左上：头像 + 血条（安全区内缩：左170 上56，避挖孔） =====
    ax, ay, ar = 278, 140, 80          # 头像直径160，左缘170
    shadow_circle(d, ax, ay, ar, GREEN + (255,), outline=CREAM, ow=5)
    # 头像内：兽人脸（耳+獠牙）
    d.polygon([(ax-58, ay-30), (ax-94, ay-58), (ax-52, ay+6)], fill=GREEN, outline=CHARCOAL)
    d.polygon([(ax+58, ay-30), (ax+94, ay-58), (ax+52, ay+6)], fill=GREEN, outline=CHARCOAL)
    d.ellipse([ax-30, ay-26, ax-12, ay-8], fill=CHARCOAL)
    d.ellipse([ax+12, ay-26, ax+30, ay-8], fill=CHARCOAL)
    d.arc([ax-34, ay+2, ax+34, ay+48], 15, 165, fill=CHARCOAL, width=6)
    d.polygon([(ax-26, ay+34), (ax-16, ay+34), (ax-21, ay+16)], fill=CREAM)  # 獠牙
    d.polygon([(ax+16, ay+34), (ax+26, ay+34), (ax+21, ay+16)], fill=CREAM)

    # 血条 560x46，紧贴头像右侧
    bx0, by0, bx1, by1 = 384, 82, 944, 128
    shadow_rrect(d, [bx0, by0, bx1, by1], 10, CHARCOAL + (220,), outline=CREAM, ow=4)
    d.rounded_rectangle([bx0+6, by0+6, bx0+6+int((bx1-bx0-12)*0.72), by1-6], 6, fill=RED + (255,))
    label(d, (bx0+bx1)//2, (by0+by1)//2 + 1, "72 / 100", 30)
    # 支援点：菱形排（替代旧铃铛，不像武器格），血条下方
    for i in range(6):
        cx = 414 + i * 62; cy = 166; s = 20
        pts = [(cx, cy-s), (cx+s, cy), (cx, cy+s), (cx-s, cy)]
        if i < 3:
            d.polygon(pts, fill=YELLOW + (255,), outline=CHARCOAL)
        else:
            d.polygon(pts, fill=CHARCOAL + (160,), outline=CREAM)
    label(d, 788, 166, "支援点", 28, CREAM)

    # ===== 武器栏：只有一个格，放大到 140x140，头像下方，旁边无任何图标 =====
    wx0, wy0, wx1, wy1 = 208, 252, 348, 392
    shadow_rrect(d, [wx0, wy0, wx1, wy1], 14, btn_fill_ready, outline=YELLOW, ow=5)
    # 锤子图标
    hx, hy = 278, 310
    d.line([(hx-34, hy+40), (hx+22, hy-16)], fill=(196, 150, 96, 255), width=17)
    d.rectangle([hx-6, hy-52, hx+58, hy-8], fill=CREAM + (255,), outline=CHARCOAL, width=4)
    label(d, 278, 366, "铁锤", 30, YELLOW)

    # ===== 右上：暂停 直径148（旧版110不达标→放大） =====
    px, py, pr = 2252, 130, 74
    shadow_circle(d, px, py, pr, btn_fill, outline=CREAM, ow=4)
    d.rectangle([px-26, py-32, px-8, py+10], fill=CREAM + (255,))
    d.rectangle([px+8, py-32, px+26, py+10], fill=CREAM + (255,))
    label(d, px, py+44, "暂停", 28)

    # ===== 左下：浮动摇杆 底座320 / 头140，无胶囊轨道 =====
    jx, jy, jr = 360, 800, 160
    d.ellipse([jx-jr+6, jy-jr+6, jx+jr+6, jy+jr+6], fill=(0, 0, 0, 120))
    d.ellipse([jx-jr, jy-jr, jx+jr, jy+jr], fill=CHARCOAL + (120,), outline=CREAM + (220,), width=4)
    # 方向刻度（四个短线，不是轨道）
    for ang in (0, 90, 180, 270):
        a = math.radians(ang)
        x1, y1 = jx + 128*math.cos(a), jy + 128*math.sin(a)
        x2, y2 = jx + 148*math.cos(a), jy + 148*math.sin(a)
        d.line([(x1, y1), (x2, y2)], fill=CREAM + (200,), width=7)
    kx, ky, kr = jx + 52, jy - 18, 70   # 摇杆头偏移示意（正在推）
    shadow_circle(d, kx, ky, kr, CHARCOAL + (225,), outline=CREAM, ow=4)
    d.ellipse([kx-14, ky-14, kx+14, ky+14], fill=YELLOW + (255,))

    # ===== 右下按钮簇（全部可见直径≥140，间隙≥70） =====
    # 换人 160，就绪高亮（黄环）
    sx, sy, sr = 2055, 470, 80
    d.ellipse([sx-sr-13, sy-sr-13, sx+sr+13, sy+sr+13], outline=YELLOW + (255,), width=7)
    shadow_circle(d, sx, sy, sr, btn_fill_ready, outline=CREAM, ow=4)
    # 矮人脸（眼镜）示意夏威松
    d.ellipse([sx-44, sy-52, sx+44, sy+22], fill=SKIN + (255,), outline=CHARCOAL, width=4)
    d.rectangle([sx-46, sy-30, sx-6, sy+2], outline=CHARCOAL, width=6)
    d.rectangle([sx+6, sy-30, sx+46, sy+2], outline=CHARCOAL, width=6)
    d.line([(sx-6, sy-16), (sx+6, sy-16)], fill=CHARCOAL, width=6)
    d.rectangle([sx-46, sy-64, sx+46, sy-44], fill=(96, 64, 40, 255))  # 头发
    label(d, sx, sy+52, "换人", 30, YELLOW)

    # 闪避 160
    dx, dy, dr = 1855, 640, 80
    shadow_circle(d, dx, dy, dr, btn_fill, outline=CREAM, ow=4)
    for off in (-30, 8):
        d.line([(dx+off, dy-42), (dx+off+34, dy-8), (dx+off, dy+26)], fill=CREAM + (255,), width=15, joint="curve")
    label(d, dx, dy+52, "闪避", 30)

    # 跳 168（与闪避间隙226，防误触）
    jpx, jpy, jpr = 2245, 640, 84
    shadow_circle(d, jpx, jpy, jpr, btn_fill, outline=CREAM, ow=4)
    d.line([(jpx-38, jpy+6), (jpx, jpy-40), (jpx+38, jpy+6)], fill=CREAM + (255,), width=17, joint="curve")
    d.line([(jpx, jpy-40), (jpx, jpy+22)], fill=CREAM + (255,), width=15)
    label(d, jpx, jpy+54, "跳", 32)

    # 武器切换 152（旧版120不达标→放大）
    wpx, wpy, wpr = 1785, 860, 76
    shadow_circle(d, wpx, wpy, wpr, btn_fill, outline=CREAM, ow=4)
    d.line([(wpx-26, wpy+22), (wpx+16, wpy-20)], fill=CREAM + (255,), width=14)
    d.rectangle([wpx+2, wpy-46, wpx+48, wpy-14], fill=CREAM + (255,), outline=CHARCOAL, width=3)
    d.arc([wpx-44, wpy-44, wpx+44, wpy+44], 100, 210, fill=YELLOW + (255,), width=8)  # 切换弧箭头
    d.polygon([(wpx-48, wpy+18), (wpx-24, wpy+8), (wpx-30, wpy+34)], fill=YELLOW + (255,))
    label(d, wpx, wpy+50, "换武器", 28)

    # 攻击 220（最大，就绪黄描边）
    atx, aty, atr = 2055, 825, 110
    shadow_circle(d, atx, aty, atr, btn_fill_ready, outline=YELLOW, ow=5)
    # 爪痕三道
    for i, off in enumerate((-44, 0, 44)):
        d.line([(atx+off-24, aty-58), (atx+off+16, aty+30)], fill=CREAM + (255,), width=17)
        d.polygon([(atx+off+16, aty+30), (atx+off+2, aty+58), (atx+off+30, aty+40)], fill=CREAM + (255,))
    label(d, atx, aty+82, "攻击", 34, YELLOW)

    img.paste(Image.alpha_composite(img.convert("RGBA"), ov).convert("RGB"), (0, 0))
    return img

def punch_hole_version(img):
    """带挖孔+圆角模拟：左上挖孔圆、屏幕四角圆角、安全区虚线。"""
    out = img.copy()
    d = ImageDraw.Draw(out, "RGBA")
    # 安全区虚线框（左170 上56 右64 下56）
    x0, y0, x1, y1 = 170, 56, W-64, H-56
    for x in range(x0, x1, 36):
        d.line([(x, y0), (min(x+20, x1), y0)], fill=YELLOW, width=4)
        d.line([(x, y1), (min(x+20, x1), y1)], fill=YELLOW, width=4)
    for y in range(y0, y1, 36):
        d.line([(x0, y), (x0, min(y+20, y1))], fill=YELLOW, width=4)
        d.line([(x1, y), (x1, min(y+20, y1))], fill=YELLOW, width=4)
    label(d, 1200, 30, "黄色虚线 = 安全区（UI 不出框）", 30, YELLOW)
    # 挖孔（横屏左上，模拟 Redmi Note 12 Pro 前摄位置量级）
    hx, hy, hr = 82, 82, 56
    d.ellipse([hx-hr, hy-hr, hx+hr, hy+hr], fill=(0, 0, 0), outline=(70, 70, 70), width=4)
    d.ellipse([hx-18, hy-18, hx+18, hy+18], fill=(28, 34, 52))
    label(d, 82, 176, "挖孔", 28, CREAM)
    # 四角圆角遮罩
    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([0, 0, W, H], 90, fill=255)
    black = Image.new("RGB", (W, H), (0, 0, 0))
    out = Image.composite(out, black, mask)
    return out

if __name__ == "__main__":
    img = draw_ui(background())
    p1 = os.path.join(OUT, "mobile_ui_v2_mockup.png")
    img.save(p1)
    p2 = os.path.join(OUT, "mobile_ui_v2_mockup_punchhole.png")
    punch_hole_version(img).save(p2)
    print(p1, img.size)
    print(p2)
