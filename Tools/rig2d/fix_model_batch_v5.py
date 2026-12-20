#!/usr/bin/env python3
"""Model batch fix v5 per Docs/MODEL-REPAIR-ARCHIVE-20261220.md.
Redraws 25 variant props (weapon layer) with volume/material, fixes block
hands, shoe finish, adds per-variant torso accessory. Keeps canvas/pivot.
Idempotent: always generates from backup_model_v5_20261220/ sources.
"""
import colorsys, json, math, os, random, shutil
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.join(os.path.dirname(__file__), '..', '..')
LAYERED = os.path.join(ROOT, 'Assets/_Project/Art2D/Layered')
BACKUP = os.path.join(os.path.dirname(__file__), 'backup_model_v5_20261220')
SS = 4
INK = (40, 32, 30, 255)
random.seed(20261220)

def shade(c, f):
    return tuple(max(0, min(255, int(v * f))) for v in c[:3]) + (255,)

def grad_poly(img, pts, top, bottom, outline=INK, ow=3):
    x0 = min(p[0] for p in pts); x1 = max(p[0] for p in pts)
    y0 = min(p[1] for p in pts); y1 = max(p[1] for p in pts)
    if x1 <= x0 or y1 <= y0: return
    g = Image.new('RGBA', (int(x1-x0)+1, int(y1-y0)+1))
    gd = ImageDraw.Draw(g)
    for y in range(g.height):
        t = y / max(1, g.height-1)
        col = tuple(int(top[i] + (bottom[i]-top[i]) * t) for i in range(3)) + (255,)
        gd.line([(0, y), (g.width, y)], fill=col)
    mask = Image.new('L', g.size, 0)
    ImageDraw.Draw(mask).polygon([(p[0]-x0, p[1]-y0) for p in pts], fill=255)
    img.paste(g, (int(x0), int(y0)), mask)
    if outline:
        ImageDraw.Draw(img).polygon(pts, outline=outline, width=ow)

def grad_ellipse(img, box, top, bottom, outline=INK, ow=3):
    x0, y0, x1, y1 = [int(v) for v in box]
    g = Image.new('RGBA', (max(1, x1-x0), max(1, y1-y0)))
    gd = ImageDraw.Draw(g)
    for y in range(g.height):
        t = y / max(1, g.height-1)
        col = tuple(int(top[i] + (bottom[i]-top[i]) * t) for i in range(3)) + (255,)
        gd.line([(0, y), (g.width, y)], fill=col)
    mask = Image.new('L', g.size, 0)
    ImageDraw.Draw(mask).ellipse([0, 0, g.width-1, g.height-1], fill=255)
    img.paste(g, (x0, y0), mask)
    if outline:
        ImageDraw.Draw(img).ellipse(box, outline=outline, width=ow)

def speckle(img, box, n=90, alpha=36):
    d = ImageDraw.Draw(img, 'RGBA')
    x0, y0, x1, y1 = box
    for _ in range(n):
        x = random.uniform(x0, x1); y = random.uniform(y0, y1); r = random.uniform(1, 3.2)
        c = (255, 240, 210, alpha) if random.random() < .5 else (20, 15, 10, alpha)
        d.ellipse([x-r, y-r, x+r, y+r], fill=c)

def hi(img, box, a=90):
    ImageDraw.Draw(img, 'RGBA').ellipse(box, fill=(255, 246, 220, int(a*.45)))

# ---------- prop painters: box = (x0,y0,x1,y1) supersampled ----------
def p_fanunit(im, b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.08,y0+h*.06),(x1-w*.04,y0+h*.06),(x1-w*.04,y1-h*.10),(x0+w*.08,y1-h*.10)],(196,204,208),(120,132,140))
    grad_poly(im,[(x0+w*.08,y0+h*.06),(x0,y0+h*.16),(x0,y1),(x0+w*.08,y1-h*.10)],(140,150,156),(84,94,102))
    cx,cy,r=x0+w*.56,y0+h*.5,w*.30
    grad_ellipse(im,[cx-r,cy-r,cx+r,cy+r],(70,80,88),(34,42,48))
    for i in range(5):
        a=i*math.tau/5+.4
        grad_poly(im,[(cx,cy),(cx+math.cos(a)*r*.92,cy+math.sin(a)*r*.92),
                      (cx+math.cos(a+.55)*r*.55,cy+math.sin(a+.55)*r*.55)],(210,218,222),(140,152,160),ow=2)
    grad_ellipse(im,[cx-r*.22,cy-r*.22,cx+r*.22,cy+r*.22],(230,235,238),(150,160,168))
    for i in range(4):
        yy=y0+h*(.14+i*.2); d.line([(x0+w*.14,yy),(x0+w*.24,yy)],fill=INK,width=3)
    speckle(im,b,50,26)

def p_grillfan(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.5,y1),(x0+w*.06,y0+h*.30),(x0+w*.16,y0+h*.08),(x0+w*.5,y0),
                  (x0+w*.84,y0+h*.08),(x0+w*.94,y0+h*.30)],(232,196,140),(176,128,74))
    for i in range(-3,4):
        d.line([(x0+w*.5,y1-h*.06),(x0+w*(.5+i*.13),y0+h*.10)],fill=(146,102,54,255),width=3)
    for t in (.35,.55,.75):
        d.arc([x0+w*(.5-t*.42),y0+h*(1-t)*.8,x0+w*(.5+t*.42),y1],200,340,fill=(160,114,62,255),width=3)
    grad_poly(im,[(x0+w*.44,y1),(x0+w*.56,y1),(x0+w*.53,y1-h*.22),(x0+w*.47,y1-h*.22)],(120,78,40),(74,46,22))
    speckle(im,b,70,30)

def p_potlid(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_ellipse(im,b,(222,228,232),(138,150,160))
    grad_ellipse(im,[x0+w*.16,y0+h*.16,x1-w*.16,y1-h*.16],(198,206,212),(116,128,140))
    grad_ellipse(im,[x0+w*.34,y0+h*.34,x1-w*.34,y1-h*.34],(226,232,236),(150,162,174))
    hi(im,[x0+w*.18,y0+h*.10,x0+w*.52,y0+h*.34],110)
    cx,cy=x0+w*.5,y0+h*.5
    grad_ellipse(im,[cx-w*.09,cy-h*.09,cx+w*.09,cy+h*.09],(96,66,40),(52,34,20))
    d.arc([cx-w*.09,cy-h*.13,cx+w*.09,cy+h*.05],180,360,fill=INK,width=4)
    for i in range(6):
        a=i*math.tau/6; px,py=cx+math.cos(a)*w*.40,cy+math.sin(a)*h*.40
        d.ellipse([px-4,py-4,px+4,py+4],fill=(90,100,110,255),outline=INK,width=2)

def p_jar(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.30,y0+h*.16),(x0+w*.70,y0+h*.16),(x0+w*.88,y0+h*.42),
                  (x0+w*.82,y1-h*.04),(x0+w*.18,y1-h*.04),(x0+w*.12,y0+h*.42)],
              (186,110,66),(110,58,34))
    grad_ellipse(im,[x0+w*.28,y0+h*.06,x0+w*.72,y0+h*.26],(96,52,32),(60,30,18))
    grad_ellipse(im,[x0+w*.34,y0+h*.10,x0+w*.66,y0+h*.22],(40,22,14),(24,12,8))
    d.arc([x0+w*.10,y0,x0+w*.90,y0+h*.55],180,360,fill=(90,58,34,255),width=6)
    hi(im,[x0+w*.22,y0+h*.34,x0+w*.42,y0+h*.78],70)
    d.line([(x0+w*.16,y0+h*.62),(x0+w*.84,y0+h*.62)],fill=(90,48,28,255),width=4)
    speckle(im,b,80,34)

def p_ladle(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.06,y1-h*.04),(x0+w*.62,y0+h*.34)],fill=(110,74,44,255),width=int(w*.055))
    d.line([(x0+w*.06,y1-h*.04),(x0+w*.62,y0+h*.34)],fill=(170,122,76,255),width=int(w*.025))
    grad_ellipse(im,[x0+w*.52,y0,x1,y0+h*.52],(236,240,242),(150,162,172))
    grad_ellipse(im,[x0+w*.60,y0+h*.07,x1-w*.08,y0+h*.45],(196,206,214),(120,134,146))
    hi(im,[x0+w*.62,y0+h*.08,x0+w*.84,y0+h*.24],130)

def p_bucket(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.14,y0+h*.22),(x0+w*.86,y0+h*.22),(x0+w*.78,y1-h*.03),(x0+w*.22,y1-h*.03)],
              (172,184,196),(96,110,126))
    grad_ellipse(im,[x0+w*.12,y0+h*.13,x0+w*.88,y0+h*.31],(120,150,170),(70,96,118))
    grad_ellipse(im,[x0+w*.20,y0+h*.17,x0+w*.80,y0+h*.27],(150,196,220),(90,140,180),outline=None)
    d.arc([x0+w*.08,y0,x0+w*.92,y0+h*.62],180,360,fill=(70,76,84,255),width=6)
    for t in (.45,.68):
        d.line([(x0+w*(.14+(t-.22)*.1),y0+h*t),(x0+w*(.86-(t-.22)*.1),y0+h*t)],fill=(80,94,108,255),width=4)
    hi(im,[x0+w*.24,y0+h*.34,x0+w*.40,y0+h*.86],60)
    speckle(im,b,50,24)

def bell_body(im,b,top,bot):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.34,y0+h*.08),(x0+w*.66,y0+h*.08),(x0+w*.78,y0+h*.55),
                  (x0+w*.88,y0+h*.86),(x0+w*.12,y0+h*.86),(x0+w*.22,y0+h*.55)],top,bot)
    grad_ellipse(im,[x0+w*.10,y0+h*.78,x0+w*.90,y0+h*.97],shade(top,.8),shade(bot,.75))
    d.line([(x0+w*.18,y0+h*.58),(x0+w*.82,y0+h*.58)],fill=shade(bot,.7),width=4)
    d.line([(x0+w*.24,y0+h*.34),(x0+w*.76,y0+h*.34)],fill=shade(bot,.8),width=3)
    hi(im,[x0+w*.30,y0+h*.16,x0+w*.48,y0+h*.70],80)
    grad_ellipse(im,[x0+w*.44,y0+h*.90,x0+w*.56,y1],(70,52,34),(40,28,18))

def p_handbell(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.04,y1-h*.03),(x0+w*.58,y0+h*.30)],fill=(122,80,42,255),width=int(w*.06))
    d.line([(x0+w*.04,y1-h*.03),(x0+w*.58,y0+h*.30)],fill=(178,130,78,255),width=int(w*.028))
    bell_body(im,(x0+w*.48,y0,x1,y0+h*.62),(238,196,92),(168,116,40))

def p_bigbell(im,b):
    bell_body(im,b,(222,178,96),(140,96,40))
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    for i in range(5):
        xx=x0+w*(.30+i*.10); d.line([(xx,y0+h*.40),(xx,y0+h*.54)],fill=(110,74,30,255),width=3)

def lantern(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.5,y0),(x0+w*.5,y0+h*.10)],fill=INK,width=4)
    grad_ellipse(im,[x0+w*.06,y0+h*.10,x0+w*.94,y0+h*.82],(244,110,70),(178,52,34))
    for i in range(-2,3):
        d.arc([x0+w*(.5+i*.16)-w*.30,y0+h*.10,x0+w*(.5+i*.16)+w*.30,y0+h*.82],90,270,fill=(160,44,28,255),width=3)
    grad_poly(im,[(x0+w*.34,y0+h*.08),(x0+w*.66,y0+h*.08),(x0+w*.66,y0+h*.16),(x0+w*.34,y0+h*.16)],(240,196,92),(170,124,44))
    grad_poly(im,[(x0+w*.34,y0+h*.78),(x0+w*.66,y0+h*.78),(x0+w*.66,y0+h*.86),(x0+w*.34,y0+h*.86)],(240,196,92),(170,124,44))
    hi(im,[x0+w*.24,y0+h*.22,x0+w*.48,y0+h*.58],80)
    for i in range(5):
        xx=x0+w*(.38+i*.06); d.line([(xx,y0+h*.86),(xx,y1)],fill=(220,160,60,255),width=3)

def p_twinlantern(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0
    lantern(im,(x0,y0,x0+w*.48,y1)); lantern(im,(x0+w*.52,y0,x1,y1))

def p_tablet(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.10,y0+h*.04),(x0+w*.90,y0+h*.04),(x0+w*.90,y1-h*.04),(x0+w*.10,y1-h*.04)],(146,102,62),(92,60,34))
    grad_poly(im,[(x0+w*.10,y0+h*.04),(x0,y0+h*.12),(x0,y1),(x0+w*.10,y1-h*.04)],(110,74,42),(70,44,24))
    grad_poly(im,[(x0+w*.26,y0+h*.16),(x0+w*.74,y0+h*.16),(x0+w*.74,y1-h*.16),(x0+w*.26,y1-h*.16)],(196,158,110),(150,112,70))
    for i in range(3):
        yy=y0+h*(.32+i*.18); d.line([(x0+w*.40,yy),(x0+w*.60,yy)],fill=(80,52,28,255),width=5)
    speckle(im,b,70,30)

def flag_shape(im,b,col1,col2):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.14,y0),(x0+w*.14,y1)],fill=(110,74,42,255),width=int(w*.045))
    pts=[(x0+w*.14,y0+h*.04),(x0+w*.62,y0+h*.10),(x1,y0+h*.22),(x0+w*.60,y0+h*.34),(x0+w*.14,y0+h*.42)]
    grad_poly(im,pts,col1,col2)
    d.line([(x0+w*.14,y0+h*.23),(x0+w*.62,y0+h*.22)],fill=shade(col2,.75),width=3)
    hi(im,[x0+w*.20,y0+h*.06,x0+w*.55,y0+h*.18],60)

def p_commandflag(im,b): flag_shape(im,b,(226,64,52),(160,34,28))
def p_flag(im,b): flag_shape(im,b,(250,196,64),(214,140,30))

def p_effigy(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.38,y0+h*.30),(x0+w*.10,y0+h*.44),(x0+w*.16,y0+h*.56),(x0+w*.34,y0+h*.52),
                  (x0+w*.34,y1),(x0+w*.46,y1),(x0+w*.50,y0+h*.72),(x0+w*.54,y1),(x0+w*.66,y1),
                  (x0+w*.66,y0+h*.52),(x0+w*.84,y0+h*.56),(x0+w*.90,y0+h*.44),(x0+w*.62,y0+h*.30)],
              (244,238,224),(206,194,168))
    grad_ellipse(im,[x0+w*.34,y0,x0+w*.66,y0+h*.34],(248,242,230),(212,200,176))
    for dx in (-.07,.07):
        d.ellipse([x0+w*(.5+dx)-4,y0+h*.14-4,x0+w*(.5+dx)+4,y0+h*.14+4],fill=INK)
    d.arc([x0+w*.42,y0+h*.16,x0+w*.58,y0+h*.28],20,160,fill=INK,width=3)
    d.line([(x0+w*.5,y0+h*.34),(x0+w*.5,y0+h*.66)],fill=(190,60,44,255),width=4)
    speckle(im,b,40,22)

def p_sack(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.36,y0+h*.14),(x0+w*.64,y0+h*.14),(x0+w*.90,y0+h*.44),
                  (x0+w*.84,y1-h*.04),(x0+w*.16,y1-h*.04),(x0+w*.10,y0+h*.44)],
              (216,188,140),(160,128,84))
    grad_poly(im,[(x0+w*.34,y0),(x0+w*.66,y0),(x0+w*.62,y0+h*.18),(x0+w*.38,y0+h*.18)],(196,164,112),(146,114,70))
    d.line([(x0+w*.32,y0+h*.20),(x0+w*.68,y0+h*.20)],fill=(120,88,50,255),width=6)
    for i in range(4):
        xx=x0+w*(.28+i*.15); d.arc([xx,y0+h*.36,xx+w*.16,y0+h*.92],90,270,fill=(150,116,72,255),width=3)
    hi(im,[x0+w*.24,y0+h*.34,x0+w*.46,y0+h*.76],60); speckle(im,b,90,34)

def p_megaphone(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.16,y0+h*.34),(x0+w*.78,y0+h*.08),(x0+w*.78,y0+h*.78),(x0+w*.16,y0+h*.58)],
              (240,244,246),(168,178,186))
    grad_ellipse(im,[x0+w*.68,y0+h*.06,x0+w*.92,y0+h*.80],(250,252,252),(150,162,172))
    grad_ellipse(im,[x0+w*.76,y0+h*.18,x0+w*.88,y0+h*.68],(90,100,110),(52,60,68))
    grad_poly(im,[(x0+w*.16,y0+h*.34),(x0+w*.16,y0+h*.58),(x0+w*.04,y0+h*.52),(x0+w*.04,y0+h*.40)],(210,60,48),(150,34,28))
    d.line([(x0+w*.24,y0+h*.56),(x0+w*.18,y1)],fill=(70,76,84,255),width=int(w*.06))
    hi(im,[x0+w*.24,y0+h*.20,x0+w*.62,y0+h*.36],90)

def p_wrench(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.08,y1-h*.05),(x0+w*.66,y0+h*.30)],fill=(96,106,116,255),width=int(w*.11))
    d.line([(x0+w*.08,y1-h*.05),(x0+w*.66,y0+h*.30)],fill=(196,206,214,255),width=int(w*.05))
    grad_ellipse(im,[x0+w*.54,y0,x1,y0+h*.52],(226,232,236),(140,152,162))
    grad_poly(im,[(x0+w*.78,y0),(x1,y0+h*.10),(x0+w*.82,y0+h*.30)],(0,0,0),(0,0,0),outline=None)
    # punch notch with transparency
    m=Image.new('L',im.size,0); ImageDraw.Draw(m).polygon(
        [(x0+w*.80,y0-h*.02),(x1+w*.02,y0+h*.08),(x0+w*.84,y0+h*.32)],fill=255)
    im.paste((0,0,0,0),(0,0),m)
    grad_ellipse(im,[x0+w*.64,y0+h*.16,x0+w*.84,y0+h*.40],(120,132,142),(80,92,102))

def p_seedbag(im,b):
    p_sack(im,b)
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    for i in range(14):
        xx=x0+w*random.uniform(.3,.7); yy=y0+h*random.uniform(.06,.16)
        d.ellipse([xx-4,yy-3,xx+4,yy+3],fill=(238,206,130,255),outline=(160,124,64,255),width=1)

def p_skewers(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    for s in range(3):
        ox=x0+w*(.18+s*.26); oy=y0+h*(.06+s*.05)
        d.line([(ox-w*.16,y1-h*.02),(ox+w*.10,oy)],fill=(196,158,102,255),width=5)
        for i in range(4):
            t=i/4; cx=ox-w*.02+t*w*.10; cy=oy+h*.10+t*h*.34; r=w*.105
            grad_ellipse(im,[cx-r,cy-r*.8,cx+r,cy+r*.8],(214,96,58),(146,52,30),ow=2)
            hi(im,[cx-r*.5,cy-r*.5,cx+r*.1,cy],70)

def p_scanner(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.30,y0+h*.10),(x0+w*.88,y0+h*.02),(x0+w*.96,y0+h*.34),(x0+w*.52,y0+h*.48),
                  (x0+w*.58,y1-h*.06),(x0+w*.30,y1),(x0+w*.26,y0+h*.52),(x0+w*.10,y0+h*.44)],
              (66,78,92),(36,44,56))
    grad_poly(im,[(x0+w*.80,y0+h*.08),(x0+w*.94,y0+h*.12),(x0+w*.96,y0+h*.32),(x0+w*.82,y0+h*.36)],
              (255,90,70),(190,36,28))
    d.line([(x0+w*.94,y0+h*.22),(x1,y0+h*.16)],fill=(255,70,50,160),width=4)
    hi(im,[x0+w*.34,y0+h*.12,x0+w*.66,y0+h*.26],80)

def p_cable(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    for i,r in enumerate((.34,.26,.18)):
        d.ellipse([x0+w*(.5-r),y0+h*(.38-r*.8),x0+w*(.5+r),y0+h*(.38+r*.8)],
                  outline=(52,58,66,255),width=int(w*.055))
        d.arc([x0+w*(.5-r),y0+h*(.38-r*.8),x0+w*(.5+r),y0+h*(.38+r*.8)],140,300,
              fill=(250,196,64,255),width=int(w*.03))
    d.line([(x0+w*.62,y0+h*.62),(x0+w*.86,y1-h*.06)],fill=(52,58,66,255),width=int(w*.05))
    for dx,dy in ((.86,.86),(.78,.74),(.92,.70)):
        cx,cy=x0+w*dx,y0+h*dy
        d.line([(cx-10,cy),(cx+10,cy)],fill=(255,214,80,255),width=4)
        d.line([(cx,cy-10),(cx,cy+10)],fill=(255,214,80,255),width=4)

def p_firecracker(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.5,y0),(x0+w*.5,y1-h*.06)],fill=(150,110,60,255),width=4)
    for i in range(7):
        yy=y0+h*(.08+i*.125); off=(i%2)*w*.10-w*.05
        grad_poly(im,[(x0+w*.30+off,yy),(x0+w*.70+off,yy),(x0+w*.70+off,yy+h*.10),(x0+w*.30+off,yy+h*.10)],
                  (232,64,44),(168,32,24),ow=2)
        d.line([(x0+w*.38+off,yy+h*.02),(x0+w*.38+off,yy+h*.08)],fill=(255,206,110,255),width=3)
    cx,cy=x0+w*.5,y1-h*.05
    for a in range(6):
        ang=a*math.tau/6
        d.line([(cx,cy),(cx+math.cos(ang)*w*.22,cy+math.sin(ang)*h*.07)],fill=(255,214,80,255),width=4)

def p_dumbbell(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    d.line([(x0+w*.14,y0+h*.5),(x0+w*.86,y0+h*.5)],fill=(90,98,108,255),width=int(h*.14))
    for cx,ww in ((.16,.13),(.27,.09),(.73,.09),(.84,.13)):
        grad_poly(im,[(x0+w*(cx-ww/2),y0+h*.08),(x0+w*(cx+ww/2),y0+h*.08),
                      (x0+w*(cx+ww/2),y1-h*.08),(x0+w*(cx-ww/2),y1-h*.08)],
                  (74,82,94),(36,42,52),ow=2)
        d.line([(x0+w*(cx-ww/4),y0+h*.16),(x0+w*(cx-ww/4),y1-h*.16)],fill=(170,182,194,255),width=3)

def p_parcel(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    grad_poly(im,[(x0+w*.08,y0+h*.24),(x0+w*.78,y0+h*.24),(x0+w*.78,y1-h*.06),(x0+w*.08,y1-h*.06)],
              (206,164,110),(156,116,70))
    grad_poly(im,[(x0+w*.08,y0+h*.24),(x0+w*.28,y0+h*.06),(x0+w*.98,y0+h*.06),(x0+w*.78,y0+h*.24)],
              (226,188,136),(180,140,90))
    grad_poly(im,[(x0+w*.78,y0+h*.24),(x0+w*.98,y0+h*.06),(x0+w*.98,y1-h*.24),(x0+w*.78,y1-h*.06)],
              (176,134,84),(128,92,54))
    d.line([(x0+w*.43,y0+h*.24),(x0+w*.43,y1-h*.06)],fill=(140,104,62,255),width=5)
    grad_poly(im,[(x0+w*.52,y0+h*.44),(x0+w*.72,y0+h*.44),(x0+w*.72,y0+h*.66),(x0+w*.52,y0+h*.66)],
              (248,246,238),(224,218,200),ow=2)
    speckle(im,b,50,26)

def p_bamboo(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0; d=ImageDraw.Draw(im)
    p1=(x0+w*.10,y1-h*.03); p2=(x0+w*.86,y0+h*.05)
    d.line([p1,p2],fill=(74,140,66,255),width=int(w*.075))
    d.line([p1,p2],fill=(150,206,120,255),width=int(w*.032))
    for t in (.22,.45,.68,.88):
        cx=p1[0]+(p2[0]-p1[0])*t; cy=p1[1]+(p2[1]-p1[1])*t
        d.line([(cx-w*.05,cy+h*.02),(cx+w*.05,cy-h*.02)],fill=(52,104,48,255),width=5)
        grad_poly(im,[(cx,cy),(cx+w*.20,cy-h*.10),(cx+w*.05,cy-h*.02)],(120,190,96),(70,140,62),ow=2)

def p_claws(im,b):
    x0,y0,x1,y1=b; w,h=x1-x0,y1-y0
    for i in range(3):
        oy=y0+h*(.16+i*.30)
        grad_poly(im,[(x0+w*.06,oy),(x0+w*.55,oy-h*.10),(x1,oy+h*.02),(x0+w*.55,oy+h*.12)],
                  (236,240,242),(150,164,176),ow=2)

PAINTERS = {k[2:]: v for k, v in list(globals().items()) if k.startswith('p_')}

def expand_box(bb, size, prop):
    x0,y0,x1,y1 = bb; W,H = size
    grow = {'scanner':26,'firecracker':22,'claws':16,'flag':30,'parcel':14,
            'effigy':16,'sack':18,'bigbell':16,'dumbbell':10,'seedbag':12}.get(prop, 4)
    extra = 46 if prop in ('firecracker','effigy','claws') else 0
    return (max(0,x0-grow), max(0,y0-grow), min(W,x1+grow), min(H,y1+grow+extra))

def redraw_weapon(char, prop, src_path, dst_path):
    src = Image.open(src_path).convert('RGBA')
    bb = src.getchannel('A').getbbox() or (0,0,src.width,src.height)
    box = expand_box(bb, src.size, prop)
    dx = {'firecracker':16,'effigy':16,'claws':16,'flag':12,'commandflag':26,'dumbbell':14}.get(prop,0)
    if dx: box = (min(src.width-8,box[0]+dx), box[1], min(src.width,box[2]+dx), box[3])
    if prop=='jar':
        w=box[2]-box[0]; box=(box[0]+int(w*.18),box[1],box[2],box[3])
    big = Image.new('RGBA', (src.width*SS, src.height*SS), (0,0,0,0))
    PAINTERS[prop](big, tuple(v*SS for v in box))
    out = big.resize(src.size, Image.LANCZOS)
    out.save(dst_path)

def fix_hand(path):
    im = Image.open(path).convert('RGBA'); px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            r,g,b,a = px[x,y]
            if a < 40: continue
            h,s,v = colorsys.rgb_to_hsv(r/255,g/255,b/255)
            # saturated non-skin block -> skin tone keeping luminance
            if s > .42 and not (.02 < h < .13):
                lum = .35 + .65*v
                px[x,y] = (int(232*lum), int(176*lum), int(138*lum), a)
    bb = im.getchannel('A').getbbox()
    if bb:
        d = ImageDraw.Draw(im, 'RGBA')
        x0,y0,x1,y1 = bb; w,h = x1-x0, y1-y0
        mask = im.getchannel('A')
        lines = Image.new('RGBA', im.size, (0,0,0,0)); ld = ImageDraw.Draw(lines)
        for i in range(1,4):
            xx = x0 + w*i/4
            ld.line([(xx, y0+h*.55),(xx-w*.04, y1-h*.08)], fill=(90,58,40,150), width=2)
        im.paste(lines, (0,0), Image.composite(lines.getchannel('A'), Image.new('L',im.size,0), mask))
    im.save(path)

def fix_shoe(path):
    im = Image.open(path).convert('RGBA'); px = im.load()
    alpha = im.getchannel('A')
    for y in range(im.height):
        for x in range(im.width):
            r,g,b,a = px[x,y]
            if a < 40: continue
            h,s,v = colorsys.rgb_to_hsv(r/255,g/255,b/255)
            if .68 < h < .92 and s > .25:  # purple fringe -> desaturate/darken
                lum = int((r+g+b)/3*.75); px[x,y] = (lum,lum,int(lum*1.05),a)
    # sole line: darken bottom alpha rows per column
    for x in range(im.width):
        col = [y for y in range(im.height) if px[x,y][3] > 40]
        if not col: continue
        for y in col[-3:]:
            r,g,b,a = px[x,y]; px[x,y] = (int(r*.55),int(g*.55),int(b*.6),a)
    im.save(path)

ACCESSORY = [  # (kind, color) per variant, distinct within template groups
    ('apron',(240,238,230)), ('sash',(220,60,48)), ('badge',(250,206,80)),
    ('stripes',(250,220,60)), ('belt',(90,58,34)), ('pocket',(60,120,90)),
]
def add_accessory(path, idx):
    im = Image.open(path).convert('RGBA')
    bb = im.getchannel('A').getbbox()
    if not bb: return
    kind, col = ACCESSORY[idx % len(ACCESSORY)]
    ov = Image.new('RGBA', im.size, (0,0,0,0)); d = ImageDraw.Draw(ov,'RGBA')
    x0,y0,x1,y1 = bb; w,h = x1-x0, y1-y0
    c = col + (150,); dark = shade(col,.6)[:3] + (230,)
    if kind=='apron':
        d.polygon([(x0+w*.40,y0+h*.58),(x0+w*.72,y0+h*.58),(x0+w*.76,y1-h*.06),(x0+w*.38,y1-h*.06)],fill=c,outline=dark,width=2)
        d.line([(x0+w*.40,y0+h*.76),(x0+w*.74,y0+h*.76)],fill=dark,width=2)
    elif kind=='sash':
        d.polygon([(x0+w*.24,y0+h*.30),(x0+w*.34,y0+h*.26),(x0+w*.80,y0+h*.74),(x0+w*.70,y0+h*.80)],fill=c,outline=dark,width=2)
    elif kind=='badge':
        cx,cy,r=x0+w*.66,y0+h*.36,w*.07
        d.ellipse([cx-r,cy-r,cx+r,cy+r],fill=c,outline=dark,width=2)
        d.ellipse([cx-r*.4,cy-r*.4,cx+r*.4,cy+r*.4],fill=dark)
    elif kind=='stripes':
        for t in (.52,.66):
            d.rectangle([x0+w*.20,y0+h*t,x0+w*.84,y0+h*t+h*.03],fill=c,outline=dark,width=1)
    elif kind=='belt':
        d.rectangle([x0+w*.14,y0+h*.74,x0+w*.90,y0+h*.84],fill=c,outline=dark,width=2)
        d.rectangle([x0+w*.46,y0+h*.75,x0+w*.60,y0+h*.83],fill=(250,206,80,235),outline=dark,width=2)
    else:
        d.rectangle([x0+w*.60,y0+h*.60,x0+w*.78,y0+h*.76],fill=c,outline=dark,width=2)
        d.line([(x0+w*.60,y0+h*.67),(x0+w*.78,y0+h*.67)],fill=dark,width=2)
    ov.putalpha(Image.composite(ov.getchannel('A'), Image.new('L',im.size,0), im.getchannel('A')))
    im.alpha_composite(ov); im.save(path)

def main():
    os.makedirs(BACKUP, exist_ok=True)
    chars = sorted(d for d in os.listdir(LAYERED)
                   if os.path.exists(os.path.join(LAYERED,d,'rig.json')))
    variants = []
    for c in chars:
        rig = json.load(open(os.path.join(LAYERED,c,'rig.json')))
        if rig.get('roster',{}).get('prop'): variants.append(c)
    # backup once (source of truth for reruns)
    for c in chars:
        dst = os.path.join(BACKUP,c)
        if not os.path.exists(dst):
            shutil.copytree(os.path.join(LAYERED,c), dst,
                            ignore=shutil.ignore_patterns('*.meta'))
    for idx,c in enumerate(variants):
        rig = json.load(open(os.path.join(LAYERED,c,'rig.json')))
        prop = rig['roster']['prop']
        redraw_weapon(c, prop, os.path.join(BACKUP,c,'weapon.png'),
                      os.path.join(LAYERED,c,'weapon.png'))
        for hand in ('handNear.png','handFar.png'):
            src = os.path.join(BACKUP,c,hand)
            if os.path.exists(src):
                shutil.copy(src, os.path.join(LAYERED,c,hand))
                fix_hand(os.path.join(LAYERED,c,hand))
        shutil.copy(os.path.join(BACKUP,c,'torso.png'), os.path.join(LAYERED,c,'torso.png'))
        add_accessory(os.path.join(LAYERED,c,'torso.png'), idx)
        print('variant', c, prop)
    for c in chars:
        for part in ('legNearShin.png','legFarShin.png','shoeNear.png','shoeFar.png'):
            src = os.path.join(BACKUP,c,part)
            if os.path.exists(src):
                shutil.copy(src, os.path.join(LAYERED,c,part))
                fix_shoe(os.path.join(LAYERED,c,part))
    print('done', len(chars), 'chars,', len(variants), 'variants')

if __name__ == '__main__':
    main()
