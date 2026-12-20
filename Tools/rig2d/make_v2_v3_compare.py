from PIL import Image, ImageDraw
import json, os
R=os.path.expanduser("~/workspace/projects/luoxiang2-unity3d/Tools/rig2d/sample_output")
chars=["LuoXiang","XiaWeisong","Guard","HoeFarmer","Dancer","Delivery","Cleaner"]
def comp(ver,c):
    rig=json.load(open(f"{R}/{ver}/{c}/rig.json"))
    canvas=Image.new("RGBA",(512,512),(0,0,0,0))
    parts=sorted(rig["parts"].items(),key=lambda kv:kv[1].get("order",0))
    for name,p in parts:
        if name in ("weapon","markBellRune") or name.startswith("head") and name!="head": continue
        f=f"{R}/{ver}/{c}/{p['file']}"
        if not os.path.exists(f): continue
        im=Image.open(f).convert("RGBA"); x,y=p["bbox"][0],p["bbox"][1]
        # far leg offset stored? pipeline already baked into rig bbox presumably
        canvas.alpha_composite(im,(x,y))
    return canvas
W,H=1500,7*430
sheet=Image.new("RGB",(W,H),(128,128,128)); d=ImageDraw.Draw(sheet)
for i,c in enumerate(chars):
    for j,ver in enumerate(["v2","v3"]):
        im=comp(ver,c)
        full=im.crop((140,0,420,512)).resize((240,430))
        sheet.paste(full,(j*250+5,i*430),full)
        zoom=im.crop((180,300,400,512)).resize((440,424))
        sheet.paste(zoom,(510+j*450,i*430),zoom)
    d.text((5,i*430+4),f"{c} v2|v3 full, lower v2|v3",fill=(255,255,0))
out=f"{R}/v3/qa_v2_vs_v3.png"; sheet.save(out); print(out,sheet.size)
