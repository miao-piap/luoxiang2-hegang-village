"""Luo2 2.5D diorama street prototype.
All scenery is modeled geometry (no flat background stickers), one unified
dusk palette. Hero stays a 2D skeletal sprite on the gameplay plane (y=0).
Run: blender -b --python build_street_diorama.py
Outputs: street_diorama.blend/.fbx next to this script's project Art3D folder,
render to ~/workspace/your_files/luoxiang2-unity3d/shots/diorama_street_prototype.png
"""
import bpy, math, os, random
from mathutils import Vector

random.seed(7)
HOME = os.path.expanduser('~')
PROJ = os.path.join(HOME, 'workspace/projects/luoxiang2-unity3d')
OUT_DIR = os.path.join(PROJ, 'Assets/_Project/Art3D/Diorama')
SHOT = os.path.join(HOME, 'workspace/your_files/luoxiang2-unity3d/shots/diorama_street_prototype.png')
HERO_PNG = os.path.join(PROJ, 'Tools/diorama/hero_luo_diorama.png')  # feet fixed: both toes face right
SHADOW_PNG = os.path.join(PROJ, 'Tools/diorama/contact_shadow.png')
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(os.path.dirname(SHOT), exist_ok=True)

# ---------- clean ----------
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ---------- materials: one unified dusk palette ----------
MATS = {}
def mat(name, rgb, rough=0.92, emit=None, emit_strength=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (*rgb, 1)
    bsdf.inputs['Roughness'].default_value = rough
    if emit:
        bsdf.inputs['Emission Color'].default_value = (*emit, 1)
        bsdf.inputs['Emission Strength'].default_value = emit_strength
    MATS[name] = m
    return m

mat('wall_cream',  (0.78, 0.68, 0.55))
mat('wall_teal',   (0.32, 0.48, 0.47))
mat('wall_brick',  (0.55, 0.30, 0.22))
mat('wall_slate',  (0.30, 0.36, 0.44))
mat('wall_rose',   (0.66, 0.44, 0.38))
mat('roof_dark',   (0.16, 0.19, 0.24))
mat('trim_dark',   (0.13, 0.14, 0.17))
mat('trim_wood',   (0.38, 0.24, 0.15))
mat('concrete',    (0.52, 0.54, 0.55))
mat('sidewalk',    (0.45, 0.47, 0.48))
mat('curb',        (0.62, 0.60, 0.52))
mat('asphalt',     (0.16, 0.17, 0.20))
mat('road_line',   (0.85, 0.66, 0.25))
mat('brick_fg',    (0.42, 0.24, 0.19))
mat('win_warm',    (1.0, 0.72, 0.38), emit=(1.0, 0.62, 0.28), emit_strength=1.5)
mat('win_cool',    (0.55, 0.75, 0.80), emit=(0.35, 0.55, 0.65), emit_strength=0.7)
mat('win_dark',    (0.10, 0.14, 0.18), rough=0.4)
mat('shop_glass',  (0.95, 0.80, 0.55), emit=(1.0, 0.78, 0.45), emit_strength=0.45)
mat('awning_red',  (0.62, 0.20, 0.16))
mat('awning_teal', (0.14, 0.42, 0.42))
mat('awning_cream',(0.85, 0.76, 0.60))
mat('sign_red',    (0.70, 0.16, 0.12), emit=(0.8, 0.15, 0.1), emit_strength=0.55)
mat('sign_teal',   (0.10, 0.45, 0.45), emit=(0.1, 0.5, 0.5), emit_strength=0.55)
mat('sign_amber',  (0.85, 0.55, 0.18), emit=(0.9, 0.55, 0.15), emit_strength=0.6)
mat('lantern',     (0.85, 0.25, 0.14), emit=(1.0, 0.35, 0.15), emit_strength=1.8)
mat('bulb',        (1.0, 0.85, 0.55), emit=(1.0, 0.8, 0.45), emit_strength=2.5)
mat('metal',       (0.45, 0.48, 0.52), rough=0.55)
mat('pipe_rust',   (0.45, 0.30, 0.22), rough=0.8)
mat('leaf',        (0.20, 0.38, 0.24))
mat('leaf_dark',   (0.13, 0.28, 0.18))
mat('trunk',       (0.30, 0.20, 0.14))
mat('jar_clay',    (0.58, 0.34, 0.20))
mat('crate',       (0.55, 0.40, 0.24))
mat('scooter',     (0.65, 0.22, 0.18), rough=0.45)
mat('tire',        (0.08, 0.08, 0.09))
mat('far_silhouette', (0.22, 0.30, 0.40))
mat('far_silhouette2',(0.28, 0.36, 0.46))

# ---------- helpers ----------
def box(name, loc, scale, material, rot=(0, 0, 0), bevel=0.02):
    bpy.ops.mesh.primitive_cube_add(location=loc, rotation=rot)
    o = bpy.context.object
    o.name = name
    o.dimensions = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0:
        mod = o.modifiers.new('bev', 'BEVEL')
        mod.width = bevel
        mod.segments = 2
    o.data.materials.append(MATS[material])
    return o

def cyl(name, loc, radius, depth, material, rot=(0, 0, 0), verts=20):
    bpy.ops.mesh.primitive_cylinder_add(location=loc, rotation=rot, vertices=verts,
                                        radius=radius, depth=depth)
    o = bpy.context.object
    o.name = name
    o.data.materials.append(MATS[material])
    return o

def sphere(name, loc, scale, material):
    bpy.ops.mesh.primitive_uv_sphere_add(location=loc, segments=20, ring_count=14)
    o = bpy.context.object
    o.name = name
    o.dimensions = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.shade_smooth()
    o.data.materials.append(MATS[material])
    return o

def cone(name, loc, r1, r2, depth, material, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(location=loc, rotation=rot, vertices=20,
                                    radius1=r1, radius2=r2, depth=depth)
    o = bpy.context.object
    o.name = name
    o.data.materials.append(MATS[material])
    return o

# ---------- far skyline silhouettes (modeled, hazed by palette) ----------
for i, (x, w, h) in enumerate([(-14, 6, 13), (-7, 5, 10), (0, 6, 15), (7, 5, 11), (14, 6, 13)]):  # tileable: edges at -17/+17
    box(f'far_bld_{i}', (x, 13, h / 2 - 0.5), (w, 3, h),
        'far_silhouette' if i % 2 else 'far_silhouette2', bevel=0.05)
    for _ in range(14):
        wx = x + random.uniform(-w / 2 + 0.5, w / 2 - 0.5)
        wz = random.uniform(1.5, h - 1.2)
        box('far_win', (wx, 11.45, wz), (0.32, 0.06, 0.42),
            'win_warm' if random.random() < 0.6 else 'win_dark', bevel=0)

# ---------- street floor: sidewalk / curb / road / brick foreground ----------
box('sidewalk', (0, 1.6, -0.25), (34.6, 4.6, 0.5), 'sidewalk', bevel=0.03)
for x in range(-16, 17, 2):  # paving seams as real grooves (thin inset strips)
    box('pave_seam', (x, 1.6, 0.005), (0.05, 4.5, 0.02), 'trim_dark', bevel=0)
box('curb', (0, -0.85, -0.32), (34.6, 0.35, 0.36), 'curb', bevel=0.02)
box('road', (0, -3.1, -0.55), (34.6, 4.2, 0.3), 'asphalt', bevel=0.02)
for x in range(-15, 16, 3):
    box('road_dash', (x, -3.1, -0.385), (1.5, 0.16, 0.03), 'road_line', bevel=0)
cyl('manhole', (5.5, -2.2, -0.38), 0.42, 0.04, 'metal')
box('brick_fg', (0, -5.6, -0.75), (34.6, 1.4, 0.7), 'brick_fg', bevel=0.03)
for x in range(-16, 17, 2):
    box('brick_seam', (x + (0.5 if (x // 2) % 2 else 0), -4.88, -0.75), (0.05, 0.03, 0.66), 'trim_dark', bevel=0)

# ---------- buildings row ----------
# (center_x, width, height, wall_mat, floors)
BUILDINGS = [  # tileable facade: 5 x 6.8 = 34, edges at -17/+17
    (-13.6, 6.8, 8.5, 'wall_brick', 3),
    (-6.8, 6.8, 10.5, 'wall_teal', 4),
    (0.0, 6.8, 7.6, 'wall_cream', 3),      # convenience store block
    (6.8, 6.8, 11.0, 'wall_slate', 4),
    (13.6, 6.8, 9.0, 'wall_rose', 3),
]
FRONT_Y = 3.9   # building front face plane
DEPTH = 3.2

def window_unit(x, z, lit):
    box('win_frame', (x, FRONT_Y - 0.04, z), (0.92, 0.10, 1.24), 'trim_dark', bevel=0.01)
    m = 'win_warm' if lit == 2 else ('win_cool' if lit == 1 else 'win_dark')
    box('win_glass', (x, FRONT_Y - 0.10, z), (0.78, 0.05, 1.10), m, bevel=0)
    box('win_mull_v', (x, FRONT_Y - 0.13, z), (0.05, 0.03, 1.10), 'trim_dark', bevel=0)
    box('win_mull_h', (x, FRONT_Y - 0.13, z), (0.78, 0.03, 0.05), 'trim_dark', bevel=0)
    box('win_sill', (x, FRONT_Y - 0.12, z - 0.68), (1.04, 0.22, 0.09), 'concrete', bevel=0.01)

def ac_unit(x, z):
    box('ac', (x, FRONT_Y - 0.28, z), (0.85, 0.45, 0.62), 'metal', bevel=0.03)
    cyl('ac_fan', (x, FRONT_Y - 0.52, z), 0.21, 0.04, 'trim_dark', rot=(math.radians(90), 0, 0))

for bi, (cx, w, h, wall, floors) in enumerate(BUILDINGS):
    box(f'bld_{bi}', (cx, FRONT_Y + DEPTH / 2, h / 2), (w, DEPTH, h), wall, bevel=0.04)
    # parapet + roof slab (modeled roofline, not a flat top edge)
    box(f'parapet_{bi}', (cx, FRONT_Y + 0.18, h + 0.22), (w + 0.15, 0.35, 0.45), 'roof_dark', bevel=0.02)
    box(f'roofslab_{bi}', (cx, FRONT_Y + DEPTH / 2, h + 0.06), (w + 0.1, DEPTH + 0.1, 0.14), 'roof_dark', bevel=0.02)
    # floor band lines
    for f in range(1, floors):
        z = 2.9 + f * ((h - 3.2) / max(floors - 1, 1)) - 1.15
        if z < h - 0.6:
            box('floor_band', (cx, FRONT_Y - 0.03, z), (w - 0.2, 0.08, 0.10), 'trim_dark', bevel=0)
    # upper windows
    cols = max(2, int(w // 1.7))
    for f in range(floors - 1):
        z = 3.6 + f * ((h - 4.0) / max(floors - 1, 1))
        if z > h - 1.0:
            continue
        for c in range(cols):
            x = cx - w / 2 + (c + 0.5) * (w / cols)
            window_unit(x, z, random.choice([0, 1, 2, 2]))
            if random.random() < 0.45:
                ac_unit(x + 0.55, z - 1.05)
    # drain pipe
    cyl(f'pipe_{bi}', (cx + w / 2 - 0.25, FRONT_Y - 0.12, h / 2), 0.07, h, 'pipe_rust')
    # rooftop clutter: water tank / stair hut / antenna
    if bi % 2 == 0:
        cyl(f'tank_{bi}', (cx - w / 4, FRONT_Y + 1.6, h + 0.85), 0.75, 1.5, 'metal')
        cone(f'tank_lid_{bi}', (cx - w / 4, FRONT_Y + 1.6, h + 1.8), 0.85, 0.15, 0.45, 'roof_dark')
    else:
        box(f'roofhut_{bi}', (cx + w / 5, FRONT_Y + 1.7, h + 0.7), (1.8, 1.6, 1.4), wall, bevel=0.03)
        box(f'roofhut_top_{bi}', (cx + w / 5, FRONT_Y + 1.7, h + 1.48), (2.0, 1.8, 0.16), 'roof_dark', bevel=0.02)
    cyl(f'antenna_{bi}', (cx + w / 3, FRONT_Y + 2.2, h + 1.1), 0.03, 2.2, 'trim_dark')
    box(f'antenna_bar_{bi}', (cx + w / 3, FRONT_Y + 2.2, h + 1.9), (0.9, 0.04, 0.04), 'trim_dark', bevel=0)

# ---------- shopfronts (protruding modeled storefronts) ----------
def shopfront(cx, w, sign_mat, awning_mat, glass=True):
    y = FRONT_Y - 0.55
    box('shop_body', (cx, y + 0.3, 1.35), (w, 1.15, 2.7), 'wall_cream', bevel=0.03)
    if glass:
        box('shop_glass', (cx - w * 0.16, y - 0.30, 1.15), (w * 0.58, 0.06, 1.9), 'shop_glass', bevel=0)
        for i in range(4):
            box('shop_mull', (cx - w * 0.16 - w * 0.29 + i * w * 0.195, y - 0.34, 1.15),
                (0.06, 0.04, 1.9), 'trim_dark', bevel=0)
        # interior shelf silhouettes behind glass
        for i in range(3):
            box('shelf', (cx - w * 0.16, y - 0.36, 0.55 + i * 0.55), (w * 0.52, 0.3, 0.07), 'trim_wood', bevel=0)
            for j in range(6):
                box('goods', (cx - w * 0.16 - w * 0.22 + j * w * 0.09, y - 0.36, 0.72 + i * 0.55),
                    (0.16, 0.22, 0.28), random.choice(['sign_red', 'sign_teal', 'sign_amber', 'awning_cream']), bevel=0.01)
    box('shop_door', (cx + w * 0.36, y - 0.30, 1.05), (w * 0.20, 0.06, 2.1), 'trim_dark', bevel=0.01)
    box('door_glass', (cx + w * 0.36, y - 0.34, 1.45), (w * 0.14, 0.03, 1.0), 'win_cool', bevel=0)
    # sign board + light strip
    box('sign', (cx, y - 0.18, 2.95), (w + 0.3, 0.28, 0.62), sign_mat, bevel=0.03)
    box('sign_strip', (cx, y - 0.34, 2.72), (w + 0.3, 0.05, 0.08), 'bulb', bevel=0)
    # sloped awning with scalloped front edge blocks
    awn = box('awning', (cx, y - 0.75, 2.42), (w, 1.15, 0.09), awning_mat,
              rot=(math.radians(-24), 0, 0), bevel=0.01)
    n = int(w / 0.55)
    for i in range(n):
        x = cx - w / 2 + (i + 0.5) * (w / n)
        box('awning_stripe', (x, y - 0.75, 2.44), (w / n * 0.5, 1.16, 0.10),
            'awning_cream' if i % 2 else awning_mat, rot=(math.radians(-24), 0, 0), bevel=0)
    return awn

shopfront(-13.6, 5.8, 'sign_amber', 'awning_red')
shopfront(-6.8, 5.6, 'sign_teal', 'awning_teal')
shopfront(0.0, 5.8, 'sign_red', 'awning_cream')     # convenience store, center
shopfront(6.8, 5.6, 'sign_amber', 'awning_red')
shopfront(13.6, 5.8, 'sign_teal', 'awning_teal')

# vertical hanging signs
for x, m in [(-9.2, 'sign_red'), (3.4, 'sign_teal'), (9.4, 'sign_amber')]:
    box('vsign_arm', (x, FRONT_Y - 0.5, 4.6), (0.07, 1.0, 0.07), 'trim_dark', bevel=0)
    box('vsign', (x, FRONT_Y - 0.95, 3.9), (0.55, 0.12, 1.5), m, bevel=0.03)
    box('vsign_strip', (x, FRONT_Y - 1.02, 3.9), (0.30, 0.03, 1.25), 'bulb', bevel=0)

# ---------- props on sidewalk (all modeled) ----------
def crate_stack(x, y):
    box('crate', (x, y, 0.32), (0.85, 0.7, 0.64), 'crate', bevel=0.03)
    box('crate', (x + 0.1, y, 0.95), (0.75, 0.62, 0.6), 'crate', rot=(0, 0, math.radians(8)), bevel=0.03)
    for i in range(5):
        sphere('fruit', (x - 0.25 + i * 0.16, y - 0.1, 1.32), (0.17, 0.17, 0.17),
               random.choice(['sign_amber', 'lantern', 'leaf']))

def jar(x, y, s=1.0):
    sphere('jar_body', (x, y, 0.42 * s), (0.85 * s, 0.85 * s, 0.95 * s), 'jar_clay')
    cyl('jar_neck', (x, y, 0.92 * s), 0.26 * s, 0.22 * s, 'jar_clay')
    cyl('jar_lid', (x, y, 1.05 * s), 0.32 * s, 0.09 * s, 'trim_wood')
    box('jar_cloth', (x, y, 1.02 * s), (0.62 * s, 0.62 * s, 0.05), 'sign_red', rot=(0, 0, math.radians(20)), bevel=0.01)

def scooter(x, y):
    for dx in (-0.62, 0.62):
        cyl('wheel', (x + dx, y, 0.30), 0.30, 0.14, 'tire', rot=(math.radians(90), 0, 0))
        cyl('hub', (x + dx, y - 0.08, 0.30), 0.11, 0.04, 'metal', rot=(math.radians(90), 0, 0))
    box('scooter_floor', (x, y, 0.42), (1.15, 0.42, 0.16), 'scooter', bevel=0.05)
    box('scooter_front', (x + 0.62, y, 0.85), (0.34, 0.46, 0.95), 'scooter',
        rot=(0, math.radians(-12), 0), bevel=0.06)
    box('scooter_seat', (x - 0.35, y, 0.92), (0.95, 0.44, 0.20), 'trim_dark', bevel=0.06)
    box('scooter_tail', (x - 0.78, y, 0.72), (0.45, 0.46, 0.55), 'scooter', bevel=0.06)
    cyl('handlebar', (x + 0.72, y, 1.38), 0.035, 0.72, 'metal', rot=(math.radians(90), 0, 0))
    sphere('headlight', (x + 0.82, y, 1.12), (0.16, 0.2, 0.2), 'bulb')
    box('delivery_box', (x - 0.95, y, 1.25), (0.62, 0.62, 0.62), 'sign_teal', bevel=0.04)

def tree(x, y, s=1.0):
    cyl('trunk', (x, y, 1.1 * s), 0.16 * s, 2.2 * s, 'trunk')
    for dx, dy, dz, sc in [(0, 0, 3.1, 2.5), (-0.8, 0.2, 2.6, 1.8), (0.8, -0.1, 2.7, 1.9), (0.1, 0.3, 3.8, 1.7)]:
        sphere('canopy', (x + dx * s, y + dy * s, dz * s), (sc * s, sc * 0.8 * s, sc * 0.85 * s),
               random.choice(['leaf', 'leaf_dark']))
    cyl('planter', (x, y, 0.22), 0.55 * s, 0.44, 'concrete')

def lantern_pole(x, y):
    cyl('pole', (x, y, 2.1), 0.07, 4.2, 'trim_dark')
    box('pole_arm', (x, y - 0.35, 4.15), (0.07, 0.8, 0.07), 'trim_dark', bevel=0)
    sphere('lantern', (x, y - 0.72, 3.78), (0.52, 0.52, 0.62), 'lantern')
    cyl('lantern_cap', (x, y - 0.72, 4.12), 0.16, 0.09, 'sign_amber')
    cone('lantern_tassel', (x, y - 0.72, 3.32), 0.05, 0.13, 0.3, 'sign_amber')

crate_stack(-4.6, 2.4)
crate_stack(10.8, 2.4)
jar(-8.6, 2.5); jar(-7.8, 2.6, 0.8); jar(8.4, 2.5, 1.1)
scooter(-10.6, 0.9)
# street trees at the back of the sidewalk (y=1.9): canopy front
# stays behind the gameplay plane (y=0) so enemies are never
# hidden behind foliage during combat
tree(-15.2, 1.9, 0.85); tree(15.4, 1.9, 0.8); tree(5.1, 1.9, 0.7)
lantern_pole(-3.2, 1.9); lantern_pole(7.6, 1.9); lantern_pole(-13.8, 1.9)
# traffic cones + barrier
for x in (-3.6, 13.2):
    cone('cone', (x, -0.1, 0.34), 0.30, 0.07, 0.68, 'sign_amber')
    cyl('cone_band', (x, -0.1, 0.38), 0.185, 0.14, 'awning_cream')
box('barrier', (12.2, 0.6, 0.55), (2.2, 0.18, 0.75), 'awning_cream', bevel=0.03)
box('barrier_stripe', (12.2, 0.48, 0.72), (2.2, 0.04, 0.22), 'sign_red', bevel=0)
for dx in (-0.9, 0.9):
    box('barrier_leg', (12.2 + dx, 0.6, 0.18), (0.14, 0.5, 0.36), 'trim_dark', bevel=0.01)
# utility pole + sagging wires (curves)
cyl('util_pole', (-15.6, 3.0, 3.4), 0.13, 6.8, 'trunk')
box('util_cross', (-15.6, 3.0, 6.3), (1.7, 0.1, 0.12), 'trunk', bevel=0.01)
def wire(p0, p1, sag=0.55):
    cu = bpy.data.curves.new('wire', 'CURVE')
    cu.dimensions = '3D'; cu.bevel_depth = 0.022
    sp = cu.splines.new('BEZIER'); sp.bezier_points.add(1)
    a, b = sp.bezier_points
    a.co = p0; b.co = p1
    mid = (Vector(p0) + Vector(p1)) / 2; mid.z -= sag
    a.handle_right = mid; b.handle_left = mid
    a.handle_left = Vector(p0); b.handle_right = Vector(p1)
    o = bpy.data.objects.new('wire', cu)
    scene.collection.objects.link(o)
    cu.materials.append(MATS['trim_dark'])
wire((-15.6, 3.0, 6.35), (-6.0, 3.6, 7.6))
wire((-15.6, 3.0, 6.1), (0.0, 3.6, 6.2), sag=0.8)
wire((6.2, 3.6, 8.0), (15.8, 3.4, 6.6), sag=0.7)
# lantern string across street (catenary of modeled lanterns)
for i in range(13):
    t = i / 12
    x = -11 + t * 22
    z = 5.6 - math.sin(t * math.pi) * 0.85
    sphere('string_lantern', (x, 1.15, z), (0.34, 0.34, 0.42),
           'bulb' if i % 3 == 2 else 'lantern')
wire((-11, 1.15, 5.75), (11, 1.15, 5.75), sag=0.9)

# ---------- hero: 2D sprite plane on gameplay plane y=0 ----------
if os.path.exists(HERO_PNG):
    img = bpy.data.images.load(HERO_PNG)
    hm = bpy.data.materials.new('hero_sprite'); hm.use_nodes = True
    nt = hm.node_tree
    bsdf = nt.nodes['Principled BSDF']
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = img
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    nt.links.new(tex.outputs['Alpha'], bsdf.inputs['Alpha'])
    bsdf.inputs['Roughness'].default_value = 1.0
    hm.surface_render_method = 'DITHERED'
    # larger hero: 3.4 units tall (was 2.55, read too small against shopfronts)
    HERO_H = 3.4
    HERO_W = HERO_H * 224 / 492
    HERO_X = -1.6
    bpy.ops.mesh.primitive_plane_add(location=(HERO_X, 0.0, HERO_H / 2),
                                     rotation=(math.radians(90), 0, 0))
    hero = bpy.context.object
    hero.name = 'Hero2D_LuoXiang'
    hero.dimensions = (HERO_W, HERO_H, 0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    hero.data.materials.append(hm)
    # soft contact shadows: one transparent radial-gradient ellipse per foot,
    # flat on the sidewalk (z=0 top). NOT a solid disc -- a hard dark disc
    # merged with the soles and read as a board under both feet.
    if os.path.exists(SHADOW_PNG):
        simg = bpy.data.images.load(SHADOW_PNG)
        sm = bpy.data.materials.new('contact_shadow'); sm.use_nodes = True
        snt = sm.node_tree
        sbsdf = snt.nodes['Principled BSDF']
        stex = snt.nodes.new('ShaderNodeTexImage'); stex.image = simg
        snt.links.new(stex.outputs['Color'], sbsdf.inputs['Base Color'])
        snt.links.new(stex.outputs['Alpha'], sbsdf.inputs['Alpha'])
        sbsdf.inputs['Roughness'].default_value = 1.0
        sm.surface_render_method = 'DITHERED'
        # foot centers in sprite px: far shoe 90, near shoe 164 (canvas 224 wide)
        for i, (foot_px, wdt) in enumerate([(90, 0.80), (164, 0.88)]):
            fx = HERO_X + (foot_px - 112) / 224 * HERO_W
            bpy.ops.mesh.primitive_plane_add(location=(fx, -0.02, 0.012))
            sh = bpy.context.object
            sh.name = f'HeroContactShadow_{i}'
            sh.dimensions = (wdt, wdt * 0.38, 0)
            bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
            sh.data.materials.append(sm)

# ---------- world / lights / camera ----------
world = bpy.data.worlds.new('DuskWorld'); scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes['Background']
bg.inputs[0].default_value = (0.16, 0.26, 0.38, 1)   # dusk teal sky
bg.inputs[1].default_value = 0.38

def light(name, typ, loc, energy, color, rot=(0, 0, 0)):
    ld = bpy.data.lights.new(name, typ)
    ld.energy = energy; ld.color = color
    o = bpy.data.objects.new(name, ld)
    o.location = loc; o.rotation_euler = rot
    scene.collection.objects.link(o)
    return o

light('Sun', 'SUN', (-8, -6, 14), 1.5, (1.0, 0.72, 0.48),
      rot=(math.radians(52), math.radians(8), math.radians(-32)))
light('ShopGlow', 'POINT', (0, 0.6, 2.2), 260, (1.0, 0.72, 0.42))
light('Fill', 'POINT', (-6, -7, 5), 140, (0.55, 0.68, 0.9))

cam_data = bpy.data.cameras.new('Cam')
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 20.0  # tighter framing so the hero reads larger
cam = bpy.data.objects.new('Cam', cam_data)
scene.collection.objects.link(cam)
cam.location = (-7.0, -30, 6.6)
target = Vector((0.2, 1.5, 3.8))
cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.camera = cam

# ---------- render + export ----------
scene.render.engine = 'CYCLES'  # headless VM has no libEGL for Eevee
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.cycles.device = 'CPU'
scene.render.resolution_x = 1280
scene.render.resolution_y = 720
scene.render.filepath = SHOT
scene.view_settings.view_transform = 'Filmic'
scene.view_settings.look = 'Medium Contrast'
scene.view_settings.exposure = -0.25
bpy.ops.render.render(write_still=True)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, 'street_diorama.blend'))
# FBX for Unity (exclude hero plane + camera/lights handled by Unity builder)
for o in bpy.context.scene.objects:
    o.select_set(o.type == 'MESH' and not o.name.startswith(('Hero2D', 'HeroContactShadow')))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT_DIR, 'street_diorama.fbx'),
                         use_selection=True, apply_unit_scale=True,
                         axis_forward='-Z', axis_up='Y')
print('DIORAMA_DONE objects=', len(bpy.context.scene.objects), 'shot=', SHOT)
