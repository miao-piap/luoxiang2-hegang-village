#!/usr/bin/env python3
"""v3/v4 对比图（工人2）：主角/农民看下半身，工装看上半身（杆头/马甲）。
产物 Tools/rig2d/sample_output/v4/qa_v3_vs_v4.png。"""
from PIL import Image, ImageDraw
import json, os

R = os.path.expanduser(
    "~/workspace/projects/luoxiang2-unity3d/Tools/rig2d/sample_output")
# (角色, 放大裁剪框, 说明)
ROWS = [
    ("LuoXiang", (170, 270, 380, 512), "pants narrower, shoe bigger"),
    ("XiaWeisong", (160, 280, 380, 512), "white patch + cuff bars cleaned"),
    ("HoeFarmer", (170, 340, 340, 512), "cuff dark block gone, shoe bigger"),
    ("Cleaner", (130, 20, 380, 360), "rod head erased, vest de-zigzag"),
]


def comp(ver, c):
    rig = json.load(open(f"{R}/{ver}/{c}/rig.json"))
    canvas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    for name, p in sorted(rig["parts"].items(),
                          key=lambda kv: kv[1].get("order", 0)):
        if name in ("weapon", "markBellRune"):
            continue
        if name.startswith("head") and name != "head":
            continue
        f = f"{R}/{ver}/{c}/{p['file']}"
        if os.path.exists(f):
            canvas.alpha_composite(Image.open(f).convert("RGBA"),
                                   (p["bbox"][0], p["bbox"][1]))
    return canvas


W, RH = 1500, 440
sheet = Image.new("RGB", (W, RH * len(ROWS)), (128, 128, 128))
d = ImageDraw.Draw(sheet)
for i, (c, zoom_box, note) in enumerate(ROWS):
    for j, ver in enumerate(["v3", "v4"]):
        im = comp(ver, c)
        full = im.crop((130, 0, 430, 512)).resize((240, 410))
        sheet.paste(full, (j * 250 + 5, i * RH + 22), full)
        zoom = im.crop(zoom_box)
        zw = 460
        zh = int(zoom.size[1] * zw / zoom.size[0])
        zoom = zoom.resize((zw, min(zh, RH - 26)))
        sheet.paste(zoom, (510 + j * 480, i * RH + 22), zoom)
    d.text((5, i * RH + 4), f"{c} v3|v4 full, zoom v3|v4 - {note}",
           fill=(255, 255, 0))
out = f"{R}/v4/qa_v3_vs_v4.png"
sheet.save(out)
print(out, sheet.size)
