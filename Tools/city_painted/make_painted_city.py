#!/usr/bin/env python3
"""Original hand-painted-style city street layers for Luo2.

Style reference only: the user liked a hand-painted side-view city
tileset preview (scaffolding, colourful tiled buildings, shop
awnings, sidewalk props). That pack (LudicArts "City - Game
Tileset") is PAID ($9-15), so none of its art is used, traced or
copied here. Everything below is drawn from scratch in code:
original layout, original colours, Chinese street dressing.

Segment contract (matches PaintedCityStreetBuilder):
  canvas 2176x1024 = 17 x 8 world units at 128 PPU
  feet line (world y=0) at image y=819; sprite centre y=+2.4
  buildings base ~y=770, road foreground below the feet line
Layers: far (opaque sky+skyline), mid_a / mid_b (buildings,
transparent), ground (sidewalk+road, transparent above),
awning / scaffold_plank platform sprites.
"""
import math, os, random
from PIL import Image, ImageDraw, ImageFont, ImageFilter

SS = 2                      # supersample
W, H = 2176, 1024
OUT = os.path.join(os.path.dirname(__file__), "..", "..",
                   "Assets/_Project/Art2D/CityPainted")
FONT = "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"
INK = (43, 32, 38, 255)     # warm dark outline, matches characters

def canvas(transparent=True):
    return Image.new("RGBA", (W*SS, H*SS),
                     (0, 0, 0, 0) if transparent else (255, 255, 255, 255))

def S(v): return v * SS

class Pen:
    def __init__(self, img, seed=1):
        self.img = img
        self.d = ImageDraw.Draw(img, "RGBA")
        self.rng = random.Random(seed)
    def rect(self, x, y, w, h, fill, outline=INK, ow=5):
        if fill is not None and len(fill) > 3 and fill[3] == 0:
            fill = None   # outline-only: transparent fill would erase
        self.d.rectangle([S(x), S(y), S(x+w), S(y+h)], fill=fill,
                         outline=outline, width=S(ow) if outline else 1)
    def rrect(self, x, y, w, h, r, fill, outline=INK, ow=5):
        if fill is not None and len(fill) > 3 and fill[3] == 0:
            fill = None
        self.d.rounded_rectangle([S(x), S(y), S(x+w), S(y+h)],
                                 radius=S(r), fill=fill, outline=outline,
                                 width=S(ow) if outline else 1)
    def poly(self, pts, fill, outline=INK, ow=5):
        p = [(S(x), S(y)) for x, y in pts]
        if fill is None or (len(fill) > 3 and fill[3] == 0):
            pass
        else:
            self.d.polygon(p, fill=fill)
        if outline:
            self.d.line(p + [p[0]], fill=outline, width=S(ow), joint="curve")
    def line(self, x1, y1, x2, y2, fill, w=6):
        self.d.line([S(x1), S(y1), S(x2), S(y2)], fill=fill, width=S(w))
    def ellipse(self, x, y, w, h, fill, outline=INK, ow=5):
        if fill is not None and len(fill) > 3 and fill[3] == 0:
            fill = None
        self.d.ellipse([S(x), S(y), S(x+w), S(y+h)], fill=fill,
                       outline=outline, width=S(ow) if outline else 1)
    def grad(self, x, y, w, h, top, bottom):
        strip = Image.new("RGBA", (1, max(2, int(h))))
        strip.putdata([tuple(int(top[k] + (bottom[k]-top[k]) *
                              i / max(1, int(h)-1)) for k in range(3)) + (255,)
                       for i in range(max(2, int(h)))])
        self.img.paste(strip.resize((S(int(w)), S(int(h)))),
                       (S(int(x)), S(int(y))))
    def speckle(self, x, y, w, h, n, colors, rmax=7):
        for _ in range(n):
            cx, cy = x + self.rng.random()*w, y + self.rng.random()*h
            r = 2 + self.rng.random()*rmax
            c = self.rng.choice(colors)
            self.d.ellipse([S(cx-r), S(cy-r*0.5), S(cx+r), S(cy+r*0.5)], fill=c)
    def brush(self, x, y, w, h, n, color):
        """short horizontal painterly strokes inside a box"""
        for _ in range(n):
            cx = x + self.rng.random()*w
            cy = y + self.rng.random()*h
            ln = 24 + self.rng.random()*70
            self.d.line([S(cx), S(cy), S(cx+ln), S(cy+self.rng.uniform(-3, 3))],
                        fill=color, width=S(5))
    def text(self, x, y, s, size, fill, anchor="mm"):
        f = ImageFont.truetype(FONT, S(size))
        self.d.text((S(x), S(y)), s, font=f, fill=fill, anchor=anchor,
                    stroke_width=S(2), stroke_fill=(0, 0, 0, 90))

def shade(c, f):
    return tuple(max(0, min(255, int(v*f))) for v in c[:3]) + (255,)

def window(p, x, y, w, h, lit=False, frame=(240, 236, 224, 255)):
    p.rect(x, y, w, h, frame, ow=5)
    glass = (255, 205, 120, 255) if lit else (140, 185, 200, 255)
    p.grad(x+7, y+7, w-14, h-14, shade(glass, 1.12), shade(glass, 0.72))
    p.rect(x+7, y+7, w-14, h-14, (0, 0, 0, 0), ow=4)
    p.line(x+w/2, y+7, x+w/2, y+h-7, frame, 6)
    p.line(x+7, y+h*0.45, x+w-7, y+h*0.45, frame, 5)
    # diagonal sheen
    p.poly([(x+12, y+h-12), (x+w*0.45, y+12), (x+w*0.62, y+12),
            (x+30, y+h-12)], (255, 255, 255, 60), outline=None)
    p.rect(x-6, y+h, w+12, 12, shade(frame, 0.82), ow=4)   # sill

def ac_unit(p, x, y, s=1.0):
    w, h = 92*s, 70*s
    p.rrect(x, y, w, h, 8, (206, 212, 214, 255), ow=5)
    p.ellipse(x+w*0.18, y+h*0.16, w*0.52, h*0.68, (150, 160, 164, 255), ow=4)
    cx, cy = x+w*0.44, y+h*0.5
    for a in range(0, 360, 60):
        p.line(cx, cy, cx+math.cos(math.radians(a))*w*0.22,
               cy+math.sin(math.radians(a))*h*0.3, (90, 100, 104, 255), 5)
    for i in range(3):
        p.line(x+w*0.78, y+14+i*16*s, x+w-10, y+14+i*16*s,
               (120, 130, 134, 255), 5)

def awning(p, x, y, w, c1, c2, drop=64):
    """striped shop awning with scalloped front edge"""
    stripes = max(4, int(w // 56))
    sw = w / stripes
    for i in range(stripes):
        c = c1 if i % 2 == 0 else c2
        p.poly([(x+i*sw, y), (x+(i+1)*sw, y),
                (x+(i+1)*sw+10, y+drop), (x+i*sw+10, y+drop)],
               c, outline=None)
        p.ellipse(x+i*sw+8, y+drop-16, sw, 30, c, outline=None)
    p.line(x, y, x+w, y, INK, 6)
    for i in range(stripes+1):
        p.line(x+i*sw, y, x+i*sw+10, y+drop, (0, 0, 0, 70), 3)
    p.line(x+10, y+drop+12, x+w+10, y+drop+12, INK, 5)
    p.brush(x, y+6, w, drop-16, 14, (255, 255, 255, 36))

def sign(p, x, y, w, h, bg, fg, txt, size=44):
    p.rrect(x, y, w, h, 10, bg, ow=6)
    p.rrect(x+8, y+8, w-16, h-16, 7, (0, 0, 0, 0),
            outline=(255, 255, 255, 120), ow=3)
    p.text(x+w/2, y+h/2+2, txt, size, fg)

def tree(p, x, base, s=1.0, hue=(74, 138, 72)):
    p.poly([(x-16*s, base), (x-7*s, base-150*s), (x+9*s, base-150*s),
            (x+18*s, base)], (110, 76, 52, 255))
    p.line(x, base-130*s, x-58*s, base-205*s, (96, 64, 44, 255), int(13*s))
    p.line(x+2*s, base-140*s, x+64*s, base-215*s, (96, 64, 44, 255), int(12*s))
    blobs = [(-95, -235, 120), (-35, -300, 140), (45, -285, 130),
             (95, -220, 105), (0, -215, 150)]
    for dx, dy, r in blobs:
        c = shade(hue + (255,), p.rng.uniform(0.82, 1.12))
        p.ellipse(x+(dx-r/2)*s, base+(dy-r/2)*s, r*s, r*0.86*s, c, ow=5)
    p.speckle(x-120*s, base-330*s, 240*s, 170*s, 90,
              [(255, 230, 150, 70), (30, 80, 40, 80), (150, 205, 110, 70)], 9)

def scaffold(p, x, base, w, h, levels=3):
    steel = (96, 108, 118, 255); dark = (62, 72, 82, 255)
    lh = h / levels
    for lv in range(levels):
        y0 = base - (lv+1)*lh
        # plank deck
        p.rect(x-8, y0, w+16, 20, (196, 152, 96, 255), ow=5)
        for i in range(1, 6):
            p.line(x-8+i*(w+16)/6, y0+2, x-8+i*(w+16)/6, y0+18,
                   (150, 112, 66, 255), 3)
        # X braces
        p.line(x+8, y0+lh-6, x+w-8, y0+24, steel, 9)
        p.line(x+w-8, y0+lh-6, x+8, y0+24, steel, 9)
    for px in (x+6, x+w/2, x+w-6):
        p.line(px, base, px, base-h-6, dark, 13)
        p.line(px-4, base, px-4, base-h-6, (170, 182, 190, 255), 4)
    # hazard-striped feet + top rail
    for px in (x-16, x+w-26):
        for i in range(4):
            c = (245, 190, 40, 255) if i % 2 == 0 else (40, 40, 44, 255)
            p.poly([(px+i*12, base), (px+i*12+12, base),
                    (px+i*12+20, base-30), (px+i*12+8, base-30)], c, ow=3)
    p.line(x+6, base-h-44, x+w-6, base-h-44, steel, 9)
    p.line(x+6, base-h-44, x+6, base-h, steel, 9)
    p.line(x+w-6, base-h-44, x+w-6, base-h, steel, 9)

def barrel(p, x, base, c=(214, 120, 52, 255), s=1.0):
    w, h = 74*s, 96*s
    p.poly([(x, base-h), (x+w, base-h), (x+w-7*s, base), (x+7*s, base)], c)
    p.ellipse(x, base-h-11*s, w, 22*s, shade(c, 1.18))
    for t in (0.3, 0.62):
        p.line(x+4*s, base-h*t, x+w-4*s, base-h*t, shade(c, 0.7), 7)
    p.line(x+14*s, base-h+8*s, x+16*s, base-8*s, (255, 255, 255, 70), 8)

def crate(p, x, base, s=1.0, c=(172, 128, 78, 255)):
    w = 86*s
    p.rect(x, base-w, w, w, c, ow=6)
    p.line(x, base-w, x+w, base, shade(c, 0.72), 8)
    p.line(x+w, base-w, x, base, shade(c, 0.72), 8)
    p.rect(x, base-w, w, w, (0, 0, 0, 0), ow=6)

def vending(p, x, base):
    p.rrect(x, base-230, 118, 230, 12, (206, 52, 58, 255), ow=6)
    p.rrect(x+14, base-214, 62, 150, 8, (40, 52, 66, 255), ow=4)
    cols = [(250, 200, 60), (90, 200, 160), (90, 160, 250), (250, 130, 90)]
    for r in range(3):
        for i in range(3):
            c = cols[(r*3+i) % 4] + (255,)
            p.rrect(x+22+i*19, base-202+r*48, 14, 34, 4, c, outline=None)
        p.line(x+16, base-162+r*48, x+74, base-162+r*48,
               (220, 230, 235, 255), 4)
    p.rrect(x+86, base-200, 20, 44, 5, (240, 240, 235, 255), ow=3)
    p.rrect(x+14, base-52, 90, 34, 6, (60, 40, 44, 255), ow=4)
    p.text(x+59, base-228+8, "饮料", 26, (255, 255, 255, 255))

def building(p, x, base, w, h, wall, roof=(96, 84, 96, 255), tile=False):
    p.grad(x, base-h, w, h, shade(wall, 1.1), shade(wall, 0.86))
    p.rect(x, base-h, w, h, (0, 0, 0, 0), ow=6)
    if tile:
        for ty in range(int(base-h)+26, int(base)-8, 34):
            p.line(x+6, ty, x+w-6, ty, (0, 0, 0, 42), 3)
            off = 28 if (ty // 34) % 2 else 0
            for tx in range(int(x)+off+30, int(x+w)-10, 56):
                p.line(tx, ty, tx, ty+32, (0, 0, 0, 34), 3)
    p.brush(x+10, base-h+12, w-20, h-24, 26, (255, 255, 255, 26))
    p.brush(x+10, base-h+12, w-20, h-24, 18, (0, 0, 0, 22))
    # parapet + side shade (painted depth, not flat)
    p.rect(x-8, base-h-26, w+16, 30, roof, ow=6)
    p.rect(x+w-34, base-h, 34, h, (0, 0, 0, 46), outline=None)
    p.rect(x, base-26, w, 26, (0, 0, 0, 60), outline=None)  # ground shadow band

def shopfront(p, x, base, w, glass_lit=True):
    p.rect(x, base-208, w, 208, (58, 66, 78, 255), ow=6)
    gw = (w-90)/2
    for i in range(2):
        gx = x+16+i*(gw+14)
        p.grad(gx, base-192, gw, 150,
               (255, 216, 150, 255) if glass_lit else (150, 190, 205, 255),
               (232, 160, 92, 255) if glass_lit else (96, 140, 160, 255))
        p.rect(gx, base-192, gw, 150, (0, 0, 0, 0), ow=5)
        # shelves / goods silhouettes
        for r in range(2):
            sy = base-140+r*52
            p.line(gx+8, sy, gx+gw-8, sy, (120, 78, 50, 200), 7)
            for j in range(4):
                c = [(214, 92, 80), (96, 170, 120), (240, 196, 84),
                     (110, 150, 220)][(r+j) % 4] + (235,)
                p.rrect(gx+14+j*(gw-28)/4, sy-30, 20, 30, 4, c, outline=None)
    p.rect(x+w-58, base-192, 44, 192, (92, 64, 52, 255), ow=5)
    p.ellipse(x+w-48, base-104, 12, 12, (245, 205, 110, 255), ow=3)

BASE = 772   # building base line

def mid_a():
    img = canvas(); p = Pen(img, 11)
    # left scaffolding tower in front of a purple block
    building(p, 150, BASE, 330, 470, (128, 104, 168, 255))
    window(p, 205, 360, 86, 110); window(p, 345, 360, 86, 110, lit=True)
    window(p, 205, 520, 86, 100)
    scaffold(p, 26, BASE, 190, 560, levels=3)
    barrel(p, 238, BASE); barrel(p, 306, BASE, (70, 140, 180, 255), 0.9)
    # tree + vending + no-parking sign
    tree(p, 560, BASE, 1.05)
    vending(p, 648, BASE)
    p.line(806, BASE, 806, BASE-238, (90, 96, 104, 255), 10)
    p.ellipse(762, BASE-330, 88, 88, (250, 250, 248, 255), ow=7)
    p.ellipse(776, BASE-316, 60, 60, (0, 0, 0, 0),
              outline=(214, 52, 58, 255), ow=11)
    p.line(782, BASE-262, 832, BASE-312, (214, 52, 58, 255), 11)
    # centre pink tiled two-storey with balcony
    building(p, 872, BASE, 520, 520, (232, 168, 158, 255),
             roof=(150, 96, 92, 255), tile=True)
    window(p, 930, 318, 104, 128, lit=True)
    window(p, 1210, 318, 104, 128)
    # balcony
    p.rect(1096, 452, 150, 18, (150, 104, 84, 255), ow=5)
    for i in range(7):
        p.line(1106+i*22, 452, 1106+i*22, 402, (90, 70, 62, 255), 6)
    p.line(1096, 402, 1246, 402, (90, 70, 62, 255), 8)
    ac_unit(p, 1330, 470)
    # lower roof with barrels (platform dressing)
    p.poly([(852, 560), (1412, 560), (1388, 596), (876, 596)],
           (168, 116, 96, 255))
    barrel(p, 952, 562, (214, 120, 52, 255), 0.95)
    barrel(p, 1032, 562, (90, 150, 170, 255), 0.85)
    crate(p, 1240, 562, 0.9)
    shopfront(p, 902, BASE, 460)
    sign(p, 922, 528, 300, 58, (250, 244, 226, 255), (176, 64, 56, 255),
         "何岗小卖部", 40)
    awning(p, 892, 592, 480, (214, 84, 72, 255), (250, 240, 220, 255))
    # right bakery, green awning
    building(p, 1460, BASE, 470, 430, (238, 220, 186, 255),
             roof=(110, 128, 104, 255))
    window(p, 1530, 408, 96, 116); window(p, 1710, 408, 96, 116, lit=True)
    ac_unit(p, 1852, 430, 0.9)
    shopfront(p, 1492, BASE, 410)
    sign(p, 1512, 540, 260, 56, (58, 122, 88, 255), (255, 246, 220, 255),
         "面包房", 42)
    awning(p, 1482, 602, 430, (66, 150, 104, 255), (246, 240, 214, 255))
    crate(p, 1960, BASE); crate(p, 1968, BASE-84, 0.85)
    barrel(p, 2064, BASE, (96, 160, 110, 255))
    # dumpster far right edge (wraps into next segment visually)
    p.poly([(2110, BASE-118), (2176, BASE-118), (2176, BASE), (2122, BASE)],
           (72, 110, 92, 255))
    return img

def mid_b():
    img = canvas(); p = Pen(img, 23)
    # teal convenience store
    building(p, 40, BASE, 470, 450, (150, 196, 196, 255),
             roof=(70, 110, 116, 255))
    window(p, 110, 392, 96, 114, lit=True); window(p, 270, 392, 96, 114)
    shopfront(p, 72, BASE, 410)
    sign(p, 92, 540, 280, 56, (36, 120, 150, 255), (255, 255, 255, 255),
         "便利店", 42)
    awning(p, 62, 602, 430, (52, 150, 180, 255), (244, 244, 236, 255))
    tree(p, 600, BASE, 0.95, hue=(86, 150, 84))
    # orange walk-up with hanging laundry
    building(p, 712, BASE, 430, 540, (236, 172, 110, 255),
             roof=(146, 96, 70, 255), tile=True)
    window(p, 772, 300, 92, 116); window(p, 950, 300, 92, 116, lit=True)
    window(p, 772, 470, 92, 104)
    p.line(930, 452, 1130, 442, (70, 60, 58, 255), 5)
    for i, c in enumerate([(240, 240, 235), (120, 180, 230), (245, 150, 140)]):
        cx = 946 + i*62
        p.poly([(cx, 450-i*3), (cx+48, 448-i*3), (cx+44, 512-i*3),
                (cx+4, 514-i*3)], c + (255,), ow=4)
    ac_unit(p, 1052, 560, 0.9)
    shopfront(p, 742, BASE, 380)
    sign(p, 762, 574, 240, 54, (176, 64, 56, 255), (255, 240, 210, 255),
         "面馆", 42)
    # red lanterns
    for lx in (760, 850, 940, 1030):
        p.line(lx, 632, lx, 652, INK, 4)
        p.ellipse(lx-24, 650, 48, 56, (222, 64, 56, 255), ow=4)
        p.line(lx-16, 658, lx-16, 698, (160, 40, 40, 160), 3)
        p.line(lx+16, 658, lx+16, 698, (160, 40, 40, 160), 3)
    # alley arch between buildings
    building(p, 1210, BASE, 300, 400, (196, 178, 160, 255))
    p.poly([(1286, BASE), (1286, 560), (1360, 512), (1434, 560),
            (1434, BASE)], (52, 48, 58, 255))
    p.poly([(1286, BASE), (1286, 560), (1360, 512), (1434, 560),
            (1434, BASE)], (0, 0, 0, 0), ow=7)
    sign(p, 1296, 452, 128, 46, (250, 244, 226, 255), (90, 70, 60, 255),
         "老巷", 34)
    barrel(p, 1470, BASE, (180, 90, 70, 255), 0.9)
    crate(p, 1552, BASE, 0.9)
    # right scaffolding + half-built wall
    building(p, 1680, BASE, 420, 380, (206, 196, 182, 255),
             roof=(120, 112, 104, 255))
    window(p, 1760, 462, 92, 108)
    for i in range(5):   # exposed brick courses on the right edge
        for j in range(3):
            p.rect(1988+j*58+(28 if i % 2 else 0), 430+i*34, 52, 28,
                   (188, 110, 88, 255), ow=3)
    scaffold(p, 1830, BASE, 300, 500, levels=3)
    barrel(p, 1706, BASE, (70, 140, 180, 255))
    return img

def far():
    img = canvas(False); p = Pen(img, 7)
    p.grad(0, 0, W, H, (104, 158, 178), (246, 196, 150))
    p.grad(0, 560, W, 464, (246, 196, 150), (238, 172, 132))
    # sun glow + clouds
    for r in range(190, 40, -30):
        p.ellipse(1740-r, 210-r, r*2, r*2, (255, 226, 170, 26), outline=None)
    p.ellipse(1692, 162, 96, 96, (255, 238, 196, 255), outline=None)
    for cx, cy, s in [(320, 150, 1.2), (900, 105, 0.9), (1380, 185, 1.0),
                      (2050, 120, 0.8)]:
        for dx, dy, r in [(-90, 10, 62), (-30, -16, 80), (45, -8, 72),
                          (105, 14, 52)]:
            p.ellipse(cx+(dx-r/2)*s, cy+(dy-r/2)*s, r*s, r*0.55*s,
                      (255, 244, 228, 215), outline=None)
    # hazy skyline, two depths, buildings kept off the seam
    rng = random.Random(5)
    for depth, (col, base, hmin, hmax) in enumerate([
            ((126, 158, 176, 255), 790, 260, 560),
            ((96, 130, 156, 255), 800, 180, 420)]):
        x = 30 + depth*70
        while x < W-160:
            bw = rng.uniform(120, 230); bh = rng.uniform(hmin, hmax)
            p.rect(x, base-bh, bw, bh, col, outline=None)
            if rng.random() < 0.5:
                p.rect(x+bw*0.3, base-bh-34, bw*0.4, 34, col, outline=None)
            for wy in range(int(base-bh)+36, int(base)-40, 52):
                for wx in range(int(x)+22, int(x+bw)-30, 44):
                    if rng.random() < 0.55:
                        lit = rng.random() < 0.3
                        p.rect(wx, wy, 22, 30,
                               (255, 214, 150, 200) if lit
                               else (210, 228, 238, 150), outline=None)
            x += bw + rng.uniform(24, 70)
    return img

def ground():
    img = canvas(); p = Pen(img, 31)
    # sidewalk slab: top edge behind feet, surface down to curb
    p.grad(0, 748, W, 118, (216, 198, 172), (196, 176, 150))
    p.line(0, 748, W, 748, INK, 6)
    for x in range(0, W+1, 272):          # paving joints (tileable)
        p.line(x, 752, x-26, 862, (150, 132, 108, 255), 5)
    p.line(0, 806, W, 806, (170, 150, 122, 160), 4)
    p.speckle(0, 756, W, 100, 260, [(255, 246, 226, 60), (120, 100, 78, 55)], 6)
    # curb with painted blocks
    for x in range(0, W, 136):
        c = (240, 196, 72, 255) if (x//136) % 2 == 0 else (70, 70, 76, 255)
        p.poly([(x, 866), (x+136, 866), (x+128, 896), (x-8, 896)], c, ow=4)
    # asphalt foreground + dashes
    p.grad(0, 896, W, 128, (86, 88, 98), (58, 60, 70))
    p.speckle(0, 900, W, 118, 320, [(255, 255, 255, 40), (20, 20, 26, 70)], 5)
    for x in range(60, W, 340):
        p.poly([(x, 962), (x+150, 962), (x+142, 984), (x-8, 984)],
               (246, 214, 110, 235), ow=3)
    # manhole
    p.ellipse(1560, 922, 150, 44, (66, 68, 76, 255), ow=5)
    p.ellipse(1582, 930, 106, 28, (0, 0, 0, 0),
              outline=(120, 124, 132, 255), ow=4)
    return img

def platform_awning():
    img = Image.new("RGBA", (512*SS, 160*SS), (0, 0, 0, 0))
    p = Pen(img, 41)
    awning(p, 16, 18, 470, (214, 84, 72, 255), (250, 240, 220, 255), drop=78)
    for bx in (60, 440):   # wall brackets under the deck line
        p.poly([(bx, 96), (bx+16, 96), (bx+16, 148)], (70, 62, 60, 255), ow=4)
    return img.resize((512, 160), Image.LANCZOS)

def platform_plank():
    img = Image.new("RGBA", (512*SS, 160*SS), (0, 0, 0, 0))
    p = Pen(img, 43)
    p.rect(10, 22, 492, 34, (200, 156, 100, 255), ow=6)
    for i in range(1, 7):
        p.line(10+i*70, 26, 10+i*70, 52, (152, 114, 68, 255), 4)
    p.brush(20, 28, 470, 22, 16, (120, 86, 50, 90))
    steel = (96, 108, 118, 255)
    for px in (52, 452):
        p.line(px, 56, px, 150, steel, 13)
    p.line(52, 140, 452, 62, steel, 9)
    p.line(452, 140, 52, 62, steel, 9)
    return img.resize((512, 160), Image.LANCZOS)

def save(img, name):
    os.makedirs(OUT, exist_ok=True)
    path = os.path.normpath(os.path.join(OUT, name))
    img.resize((W, H), Image.LANCZOS).save(path)
    print("wrote", path)

if __name__ == "__main__":
    save(far(), "painted_far.png")
    save(mid_a(), "painted_mid_a.png")
    save(mid_b(), "painted_mid_b.png")
    save(ground(), "painted_ground.png")
    os.makedirs(OUT, exist_ok=True)
    platform_awning().save(os.path.normpath(os.path.join(OUT, "painted_awning.png")))
    platform_plank().save(os.path.normpath(os.path.join(OUT, "painted_plank.png")))
    print("done")
