"""
Cyclaw — Authentic Japanese 3D Street Vehicles Generator (Blender 5.2+)
Generates 10 real-world inspired Japanese vehicles (Kei cars, Hatchback, Minivan,
Tokyo Patocar, HiMedic Ambulance, Municipal Fire Engine, Refuse Packer Truck,
Toyota JPN TAXI, and Japanese Courier Delivery Van).

Staged cleanly OUTSIDE Unity Assets/ in Tools/Vehicles/.
Coordinate system in Blender: +Y forward, +Z up, +X right, ground Z = 0.
Exported FBX maps cleanly to Unity +Z forward, +Y up, +X right, scale 1.0.
"""

import bpy
import bmesh
import json
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

BASE_DIR = r"c:\Users\7aSanki\.gemini\antigravity\scratch\Cyclaw\Tools\Vehicles"
MODELS_DIR = os.path.join(BASE_DIR, "Models")
RENDERS_DIR = os.path.join(BASE_DIR, "Renders")
os.makedirs(MODELS_DIR, exist_ok=True)
os.makedirs(RENDERS_DIR, exist_ok=True)


# ---------------------------------------------------------------------------
# Scene & Materials
# ---------------------------------------------------------------------------
def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30


def hex_to_rgba(h, a=1.0):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    def s2l(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (s2l(r), s2l(g), s2l(b), a)


def make_mat(name, color_hex, roughness=0.35, metallic=0.0, coat=0.0, em_hex=None, em_str=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = hex_to_rgba(color_hex)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Coat Weight" in bsdf.inputs and coat > 0:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.06
    if em_hex and em_str > 0 and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = hex_to_rgba(em_hex)
        bsdf.inputs["Emission Strength"].default_value = em_str
    return mat


def car_materials(paint_hex, roof_hex=None, accent_hex="#D92626", paint_rough=0.16, paint_metal=0.22):
    if roof_hex is None:
        roof_hex = paint_hex
    return {
        "paint": make_mat(f"CarPaint_{paint_hex}", paint_hex, roughness=paint_rough, metallic=paint_metal, coat=0.85),
        "roof": make_mat(f"CarRoof_{roof_hex}", roof_hex, roughness=0.18, metallic=0.15, coat=0.80),
        "accent": make_mat(f"CarAccent_{accent_hex}", accent_hex, roughness=0.22, metallic=0.15, coat=0.65),
        "black_gloss": make_mat("Car_BlackGloss", "#16191F", roughness=0.14, metallic=0.18, coat=0.85),
        "trim": make_mat("Car_BlackTrim", "#23272F", roughness=0.58, metallic=0.05),
        "grille": make_mat("Car_Grille", "#1B1E24", roughness=0.45, metallic=0.25),
        "glass": make_mat("Car_Glass", "#263B4F", roughness=0.06, metallic=0.15, coat=0.95),
        "glass_dark": make_mat("Car_GlassPrivacy", "#1A2736", roughness=0.06, metallic=0.18, coat=0.95),
        "chrome": make_mat("Car_Chrome", "#DDE4EE", roughness=0.10, metallic=0.96),
        "alloy": make_mat("Car_Alloy", "#C5CDD8", roughness=0.22, metallic=0.85),
        "shutter": make_mat("Fire_Shutter", "#C7CFD9", roughness=0.28, metallic=0.78),
        "rubber": make_mat("Car_Tire", "#1A1D22", roughness=0.82, metallic=0.0),
        "headlamp": make_mat("Car_Headlamp", "#FFF9E6", roughness=0.06, metallic=0.05, em_hex="#FFF4C8", em_str=2.4),
        "taillamp": make_mat("Car_Taillamp", "#C81E2B", roughness=0.12, metallic=0.05, em_hex="#FF1E2D", em_str=1.6),
        "amber": make_mat("Car_Amber", "#F59E0B", roughness=0.14, metallic=0.05, em_hex="#FFB018", em_str=2.0),
        "siren_red": make_mat("Siren_Red", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.2),
        "siren_amber": make_mat("Siren_Amber", "#F59E0B", roughness=0.10, metallic=0.05, em_hex="#FFAA10", em_str=2.8),
        "taxi_lamp": make_mat("Taxi_Lantern", "#FEF08A", roughness=0.18, metallic=0.0, em_hex="#FDE047", em_str=2.8),
        "plate_white": make_mat("Plate_JP_White", "#F4F6F4", roughness=0.35, metallic=0.05),
        "plate_yellow": make_mat("Plate_JP_KeiYellow", "#FACC15", roughness=0.35, metallic=0.05),
        "plate_green": make_mat("Plate_JP_CommercialGreen", "#15803D", roughness=0.35, metallic=0.05),
        "gold": make_mat("JP_GoldEmblem", "#D4A33A", roughness=0.18, metallic=0.92),
        "crate_blue": make_mat("Cargo_CrateBlue", "#2563EB", roughness=0.45, metallic=0.0),
        "crate_green": make_mat("Cargo_CrateGreen", "#16A34A", roughness=0.45, metallic=0.0),
        "cardboard": make_mat("Cargo_Cardboard", "#C4955A", roughness=0.75, metallic=0.0),
        "hazard_yel": make_mat("Hazard_Yellow", "#FACC15", roughness=0.35, metallic=0.05),
        "white_clean": make_mat("White_Clean", "#F3F5F8", roughness=0.18, metallic=0.08, coat=0.78),
        "red_stripe": make_mat("EMS_Red", "#DC2626", roughness=0.20, metallic=0.10, coat=0.65),
        "green_muni": make_mat("Muni_Green", "#2E9B63", roughness=0.24, metallic=0.10, coat=0.60),
        "green_pale": make_mat("Muni_Pale", "#D7EFE0", roughness=0.26, metallic=0.05, coat=0.45),
        "courier_green": make_mat("Courier_Green", "#1B6B46", roughness=0.24, metallic=0.10, coat=0.55),
        "courier_amber": make_mat("Courier_Amber", "#E89B1E", roughness=0.24, metallic=0.12, coat=0.55),
    }


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_size = 0.12
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def link_mesh_obj(name, bm, mat, parent=None, smooth=True):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if mat is not None:
        if isinstance(mat, list):
            for m in mat:
                obj.data.materials.append(m)
        else:
            obj.data.materials.append(mat)
    if parent is not None:
        obj.parent = parent
    return obj


def split_by_material(src_bm, mat_list, split_specs, remainder_name, parent, smooth=True):
    src_bm.verts.index_update()
    src_bm.faces.index_update()
    claimed = set()
    created = {}

    def build_subset(obj_name, face_filter):
        dst = bmesh.new()
        vmap = {}
        used_mats = []
        remap = {}
        for f in src_bm.faces:
            if not face_filter(f):
                continue
            if f.material_index not in remap:
                remap[f.material_index] = len(used_mats)
                used_mats.append(mat_list[f.material_index])
            verts = []
            for v in f.verts:
                if v.index not in vmap:
                    vmap[v.index] = dst.verts.new(v.co)
                verts.append(vmap[v.index])
            try:
                nf = dst.faces.new(verts)
                nf.material_index = remap[f.material_index]
            except ValueError:
                pass
        if len(dst.faces) > 0:
            return link_mesh_obj(obj_name, dst, used_mats, parent=parent, smooth=smooth)
        dst.free()
        return None

    for obj_name, target_mats in split_specs:
        t_idx = {i for i, m in enumerate(mat_list) if m in target_mats}
        if not t_idx:
            continue
        created[obj_name] = build_subset(obj_name, lambda f, ti=t_idx: f.material_index in ti)
        claimed |= t_idx

    created[remainder_name] = build_subset(remainder_name, lambda f, cl=claimed: f.material_index not in cl)
    src_bm.free()
    return created


# ---------------------------------------------------------------------------
# Sculpted Automotive Geometry Helpers
# ---------------------------------------------------------------------------
def add_box(bm, center, size, rot_euler=(0, 0, 0), bevel_w=0.015, mat_idx=0, segs=2):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    if bevel_w > 0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel_w, segments=segs, affect='EDGES', clamp_overlap=True)
    xform = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
    vmap = [bm.verts.new(v.co) for v in tmp.verts]
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.material_index = mat_idx
    tmp.free()


def add_cylinder(bm, p0, p1, r0, r1=None, segs=16, mat_idx=0):
    if r1 is None:
        r1 = r0
    p0, p1 = Vector(p0), Vector(p1)
    v = p1 - p0
    L = v.length
    if L < 1e-6:
        return
    tmp = bmesh.new()
    bmesh.ops.create_cone(tmp, cap_ends=True, segments=segs, radius1=r0, radius2=r1, depth=L)
    q = Vector((0, 0, 1)).rotation_difference(v.normalized()).to_matrix().to_4x4()
    xform = Matrix.Translation((p0 + p1) * 0.5) @ q
    bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
    vmap = [bm.verts.new(vt.co) for vt in tmp.verts]
    for f in tmp.faces:
        nf = bm.faces.new([vmap[vt.index] for vt in f.verts])
        nf.material_index = mat_idx
    tmp.free()


def add_flush_quad_pane(bm, p_bl, p_br, p_tr, p_tl, thickness=0.04, mat_idx=0):
    """Creates a clean flush curved/angled window pane between 4 exact 3D corners extruded inward along normal."""
    p_bl, p_br, p_tr, p_tl = Vector(p_bl), Vector(p_br), Vector(p_tr), Vector(p_tl)
    n = (p_br - p_bl).cross(p_tl - p_bl).normalized()
    # Slight outward lift (+0.014) so it sits cleanly over painted shell with zero z-fighting, and extends inward
    out = [bm.verts.new(p + n * 0.016) for p in (p_bl, p_br, p_tr, p_tl)]
    inn = [bm.verts.new(p - n * thickness) for p in (p_bl, p_br, p_tr, p_tl)]
    bm.faces.new(out).material_index = mat_idx
    bm.faces.new(list(reversed(inn))).material_index = mat_idx
    for k in range(4):
        kn = (k + 1) % 4
        bm.faces.new((out[k], inn[k], inn[kn], out[kn])).material_index = mat_idx


def add_lofted_shell(bm, stations, mat_idx=0, top_mat_idx=None, roof_split_z=None, lower_mat_idx=None, lower_split_z=None):
    rings = []
    for (y, zb, zm, zt, wb, wm, wt, crown) in stations:
        pts = [
            (0.0,         y, zt + crown),
            (wt * 0.65,   y, zt + crown * 0.60),
            (wt,          y, zt - 0.025),
            (wm,          y, zm),
            (wm * 0.98,   y, zb + (zm - zb) * 0.35),
            (wb,          y, zb + 0.03),
            (0.0,         y, zb),
            (-wb,         y, zb + 0.03),
            (-wm * 0.98,  y, zb + (zm - zb) * 0.35),
            (-wm,         y, zm),
            (-wt,         y, zt - 0.025),
            (-wt * 0.65,  y, zt + crown * 0.60),
        ]
        rings.append([bm.verts.new(p) for p in pts])

    n = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for j in range(n):
            jn = (j + 1) % n
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
            avg_z = sum(v.co.z for v in f.verts) / 4.0
            if top_mat_idx is not None and roof_split_z is not None and avg_z > roof_split_z:
                f.material_index = top_mat_idx
            elif lower_mat_idx is not None and lower_split_z is not None and avg_z < lower_split_z:
                f.material_index = lower_mat_idx
            else:
                f.material_index = mat_idx

    for idx, rev in ((0, True), (-1, False)):
        ring = rings[idx]
        c = sum((v.co for v in ring), Vector()) / n
        cv = bm.verts.new(c)
        for j in range(n):
            jn = (j + 1) % n
            verts = (ring[jn], ring[j], cv) if rev else (ring[j], ring[jn], cv)
            f = bm.faces.new(verts)
            avg_z = sum(v.co.z for v in f.verts) / 3.0
            if lower_mat_idx is not None and lower_split_z is not None and avg_z < lower_split_z:
                f.material_index = lower_mat_idx
            else:
                f.material_index = mat_idx


def add_tapered_cabin(bm, y_back, y_front, z_base, z_top, hw_base, hw_top, front_rake=0.32, back_rake=0.22,
                      glass_idx=1, roof_idx=0, pillar_idx=0, pillar_ys=(), dark_pillar=True, trim_idx=2):
    pts_b = [
        (0.0,             y_front,        z_base),
        (hw_base * 0.78,  y_front - 0.03, z_base),
        (hw_base,         y_front - 0.10, z_base),
        (hw_base,         y_back + 0.08,  z_base),
        (hw_base * 0.80,  y_back + 0.02,  z_base),
        (0.0,             y_back,         z_base),
        (-hw_base * 0.80, y_back + 0.02,  z_base),
        (-hw_base,        y_back + 0.08,  z_base),
        (-hw_base,        y_front - 0.10, z_base),
        (-hw_base * 0.78, y_front - 0.03, z_base),
    ]
    yt_f = y_front - front_rake
    yt_b = y_back + back_rake
    pts_t = [
        (0.0,            yt_f,        z_top),
        (hw_top * 0.78,  yt_f - 0.02, z_top),
        (hw_top,         yt_f - 0.07, z_top),
        (hw_top,         yt_b + 0.06, z_top),
        (hw_top * 0.80,  yt_b + 0.01, z_top),
        (0.0,            yt_b,        z_top),
        (-hw_top * 0.80, yt_b + 0.01, z_top),
        (-hw_top,        yt_b + 0.06, z_top),
        (-hw_top,        yt_f - 0.07, z_top),
        (-hw_top * 0.78, yt_f - 0.02, z_top),
    ]
    rb = [bm.verts.new(p) for p in pts_b]
    rt = [bm.verts.new(p) for p in pts_t]
    n = len(rb)
    for j in range(n):
        jn = (j + 1) % n
        bm.faces.new((rb[j], rb[jn], rt[jn], rt[j])).material_index = glass_idx

    # Snug sculpted curved roof cap (NO baseball-cap overhang!)
    roof_cy = (yt_f + yt_b) * 0.5
    add_lofted_shell(bm, [
        (yt_b - 0.01, z_top - 0.025, z_top + 0.015, z_top + 0.045, hw_top * 0.95, hw_top * 0.99, hw_top * 0.88, 0.022),
        (roof_cy,     z_top - 0.025, z_top + 0.025, z_top + 0.062, hw_top * 0.98, hw_top * 1.01, hw_top * 0.92, 0.028),
        (yt_f - 0.01, z_top - 0.025, z_top + 0.015, z_top + 0.045, hw_top * 0.95, hw_top * 0.99, hw_top * 0.88, 0.022),
    ], mat_idx=roof_idx)

    for sx in (-1, 1):
        add_cylinder(bm, (sx * (hw_base * 0.95), y_front - 0.09, z_base - 0.01),
                     (sx * (hw_top * 0.96), yt_f - 0.05, z_top + 0.01), 0.032, 0.028, segs=8, mat_idx=pillar_idx)
        add_cylinder(bm, (sx * (hw_base * 0.95), y_back + 0.07, z_base - 0.01),
                     (sx * (hw_top * 0.96), yt_b + 0.04, z_top + 0.01), 0.042, 0.036, segs=8, mat_idx=pillar_idx)
        p_mat = trim_idx if dark_pillar else pillar_idx
        for py in pillar_ys:
            add_cylinder(bm, (sx * (hw_base + 0.002), py, z_base),
                         (sx * (hw_top + 0.003), py, z_top), 0.026, 0.024, segs=8, mat_idx=p_mat)

    for wx in (-0.28, 0.18):
        add_cylinder(bm, (wx - 0.18, y_front + 0.005, z_base + 0.028),
                     (wx + 0.20, y_front - 0.025, z_base + 0.065), 0.009, 0.008, segs=6, mat_idx=trim_idx)


def add_wheel_arches(bm, hw_body, wheel_ys, wheel_r, arch_idx, well_idx):
    """
    Smooth continuous swept fender flare arches (ZERO beaded segments!)
    + upper-half dark recessed wheel wells staying strictly above ground (ZERO floor clipping!).
    """
    steps = 18
    for wy in wheel_ys:
        for sx in (-1, 1):
            r_in = wheel_r + 0.038
            r_out = wheel_r + 0.088
            x_in = sx * (hw_body - 0.04)
            x_mid = sx * (hw_body + 0.020)
            x_edge = sx * (hw_body + 0.012)
            # Continuous smooth ribbon arch from -6° to 186°
            rings = []
            for k in range(steps + 1):
                ang = math.radians(-6.0 + 192.0 * k / steps)
                cy, cz = math.cos(ang), math.sin(ang)
                # 4-point cross-section of fender flare lip (inner well -> inner lip -> outer lip -> body blend)
                p0 = (sx * (hw_body - 0.22), wy + cy * r_in,  max(0.14, wheel_r + cz * r_in))
                p1 = (x_edge,                wy + cy * r_in,  max(0.14, wheel_r + cz * r_in))
                p2 = (x_mid,                 wy + cy * ((r_in + r_out) * 0.5), max(0.14, wheel_r + cz * ((r_in + r_out) * 0.5)))
                p3 = (x_in,                  wy + cy * r_out, max(0.14, wheel_r + cz * r_out))
                rings.append([bm.verts.new(p) for p in (p0, p1, p2, p3)])
            for k in range(steps):
                r0, r1 = rings[k], rings[k + 1]
                # Dark inner wheel well lining (p0-p1)
                f_well = bm.faces.new((r0[0], r0[1], r1[1], r1[0]) if sx > 0 else (r0[1], r0[0], r1[0], r1[1]))
                f_well.material_index = well_idx
                # Smooth painted/trim outer fender flare (p1-p2, p2-p3)
                for j in (1, 2):
                    f = bm.faces.new((r0[j], r0[j + 1], r1[j + 1], r1[j]) if sx > 0 else (r0[j + 1], r0[j], r1[j], r1[j + 1]))
                    f.material_index = arch_idx


def add_jp_plate(bm, pos, plate_idx, facing_front=True, trim_idx=0):
    p = Vector(pos)
    sign = 1.0 if facing_front else -1.0
    add_box(bm, p, (0.35, 0.020, 0.18), bevel_w=0.004, mat_idx=trim_idx)
    add_box(bm, p + Vector((0, sign * 0.008, 0)), (0.33, 0.012, 0.165), bevel_w=0.003, mat_idx=plate_idx)


def add_wing_mirrors(bm, hw, y, z, body_idx, trim_idx):
    for sx in (-1, 1):
        add_cylinder(bm, (sx * (hw - 0.03), y, z - 0.02), (sx * (hw + 0.08), y - 0.02, z + 0.01), 0.017, 0.014, segs=8, mat_idx=trim_idx)
        add_box(bm, (sx * (hw + 0.12), y - 0.02, z + 0.022), (0.13, 0.085, 0.095), bevel_w=0.020, mat_idx=body_idx)


def add_door_handles(bm, hw, ys, z, mat_idx):
    for wy in ys:
        for sx in (-1, 1):
            add_box(bm, (sx * (hw + 0.008), wy, z), (0.024, 0.125, 0.030), bevel_w=0.007, mat_idx=mat_idx)


def add_lightbar(bm, y, z, width, base_idx, lens_l_idx, lens_r_idx, boomerang=False, riser=False):
    if riser:
        add_box(bm, (0, y, z - 0.030), (0.56, 0.32, 0.068), bevel_w=0.014, mat_idx=base_idx)
        z += 0.030
    add_box(bm, (0, y, z), (width, 0.23, 0.055), bevel_w=0.012, mat_idx=base_idx)
    if boomerang:
        add_box(bm, (-width * 0.25, y - 0.03, z + 0.082), (width * 0.45, 0.19, 0.130),
                rot_euler=(0, 0, math.radians(-16)), bevel_w=0.030, mat_idx=lens_l_idx)
        add_box(bm, (width * 0.25, y - 0.03, z + 0.082), (width * 0.45, 0.19, 0.130),
                rot_euler=(0, 0, math.radians(16)), bevel_w=0.030, mat_idx=lens_r_idx)
    else:
        add_box(bm, (-width * 0.27, y, z + 0.082), (width * 0.42, 0.20, 0.135), bevel_w=0.034, mat_idx=lens_l_idx)
        add_box(bm, (width * 0.27, y, z + 0.082), (width * 0.42, 0.20, 0.135), bevel_w=0.034, mat_idx=lens_r_idx)


def build_car_wheel(name, pos, outer_r, width, mats, parent, alloy_spokes=5, hubcap=False):
    w_empty = make_empty(name, loc=pos, parent=parent)
    bm = bmesh.new()
    mat_list = [mats["rubber"], mats["alloy"], mats["trim"], mats["chrome"]]
    tire_h = outer_r * 0.30
    major_r = outer_r - tire_h * 0.5
    segs_m, segs_r = 36, 14
    rings = []
    for i in range(segs_m):
        th = 2.0 * math.pi * i / segs_m
        cy, cz = math.cos(th), math.sin(th)
        ring = []
        for j in range(segs_r):
            ph = 2.0 * math.pi * j / segs_r
            cp, sp = math.cos(ph), math.sin(ph)
            x = (width * 0.5) * math.copysign(abs(sp) ** 0.72, sp)
            r = major_r + (tire_h * 0.5) * math.copysign(abs(cp) ** 0.78, cp)
            ring.append(bm.verts.new((x, r * cy, r * cz)))
        rings.append(ring)
    for i in range(segs_m):
        inext = (i + 1) % segs_m
        for j in range(segs_r):
            jn = (j + 1) % segs_r
            bm.faces.new((rings[i][j], rings[inext][j], rings[inext][jn], rings[i][jn])).material_index = 0

    rim_r = outer_r * 0.65
    add_cylinder(bm, (-width * 0.38, 0, 0), (width * 0.38, 0, 0), rim_r, rim_r, segs=24, mat_idx=2)
    for sx in (-1, 1):
        add_cylinder(bm, (sx * width * 0.34, 0, 0), (sx * width * 0.42, 0, 0), rim_r + 0.012, rim_r + 0.012, segs=24, mat_idx=1)
        if hubcap:
            add_cylinder(bm, (sx * width * 0.38, 0, 0), (sx * width * 0.45, 0, 0), rim_r * 0.86, rim_r * 0.72, segs=20, mat_idx=1)
            add_cylinder(bm, (sx * width * 0.44, 0, 0), (sx * width * 0.47, 0, 0), rim_r * 0.25, rim_r * 0.22, segs=12, mat_idx=3)
        else:
            for s in range(alloy_spokes):
                ang = 2.0 * math.pi * s / alloy_spokes
                p_out = (sx * width * 0.40, rim_r * 0.90 * math.cos(ang), rim_r * 0.90 * math.sin(ang))
                p_in = (sx * width * 0.43, 0, 0)
                add_cylinder(bm, p_in, p_out, 0.022, 0.018, segs=8, mat_idx=1)
            add_cylinder(bm, (sx * width * 0.40, 0, 0), (sx * width * 0.45, 0, 0), rim_r * 0.24, rim_r * 0.24, segs=14, mat_idx=3)

    link_mesh_obj(f"{name}_Mesh", bm, mat_list, parent=w_empty, smooth=True)
    return w_empty


def add_four_wheels(root, track_hw, y_front, y_rear, wheel_r, wheel_w, mats, spokes=5, hubcap=False):
    wheels = {}
    for nm, sx, wy in (("Wheel_FL", -1, y_front), ("Wheel_FR", 1, y_front),
                       ("Wheel_RL", -1, y_rear),  ("Wheel_RR", 1, y_rear)):
        wheels[nm] = build_car_wheel(nm, (sx * track_hw, wy, wheel_r), wheel_r, wheel_w, mats, root,
                                     alloy_spokes=spokes, hubcap=hubcap)
    return wheels


# ---------------------------------------------------------------------------
# THE 10 AUTHENTIC REAL-WORLD JAPANESE VEHICLES (POLISHED v2)
# ---------------------------------------------------------------------------

def create_01_jp_compact_hatch():
    paint_hex = "#C82832"
    mats = car_materials(paint_hex)
    root = make_empty("Vehicle_01_JP_Compact_Hatch")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["glass"], mats["trim"], mats["grille"], mats["chrome"],
          mats["headlamp"], mats["taillamp"], mats["amber"], mats["plate_white"], mats["black_gloss"]]
    bm = bmesh.new()

    hw = 0.84
    wr = 0.305
    add_lofted_shell(bm, [
        (-1.95, 0.26, 0.56, 0.88, 0.72, 0.80, 0.75, 0.02),
        (-1.72, 0.22, 0.58, 0.94, 0.78, hw,   0.79, 0.03),
        (-0.80, 0.20, 0.58, 0.96, 0.80, hw,   0.80, 0.02),
        ( 0.85, 0.20, 0.56, 0.93, 0.80, hw,   0.79, 0.03),
        ( 1.55, 0.22, 0.55, 0.86, 0.78, 0.82, 0.76, 0.045),
        ( 1.88, 0.25, 0.54, 0.76, 0.72, 0.78, 0.70, 0.030),
        ( 1.96, 0.29, 0.50, 0.66, 0.64, 0.70, 0.62, 0.020),
    ], mat_idx=0)

    add_tapered_cabin(bm, -1.68, 0.95, 0.92, 1.44, 0.77, 0.64, front_rake=0.56, back_rake=0.34,
                      glass_idx=1, roof_idx=0, pillar_idx=0, pillar_ys=(-0.38,), dark_pillar=True, trim_idx=9)
    add_box(bm, (0, -1.36, 1.46), (1.24, 0.18, 0.055), rot_euler=(math.radians(-6), 0, 0), bevel_w=0.014, mat_idx=9)
    add_box(bm, (0, -1.04, 1.52), (0.04, 0.14, 0.065), rot_euler=(math.radians(22), 0, 0), bevel_w=0.010, mat_idx=0)

    # Flush front grille + chrome badge bar + tucked swept headlamps!
    add_box(bm, (0, 1.93, 0.48), (1.06, 0.08, 0.26), bevel_w=0.018, mat_idx=3)
    add_box(bm, (0, 1.95, 0.64), (0.90, 0.05, 0.042), bevel_w=0.008, mat_idx=4)
    add_box(bm, (0, 1.96, 0.64), (0.14, 0.04, 0.085), bevel_w=0.012, mat_idx=4)
    add_box(bm, (0, 1.91, 0.29), (1.40, 0.10, 0.12), bevel_w=0.022, mat_idx=2)
    add_box(bm, (0, -1.92, 0.31), (1.44, 0.10, 0.14), bevel_w=0.022, mat_idx=2)
    for sx in (-1, 1):
        # Flush recessed dark housing + glowing lens tucked neatly inside front nose corner!
        add_box(bm, (sx * 0.56, 1.90, 0.68), (0.28, 0.12, 0.12), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.020, mat_idx=9)
        add_box(bm, (sx * 0.56, 1.93, 0.68), (0.24, 0.09, 0.095), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.018, mat_idx=5)
        add_box(bm, (sx * 0.67, 1.88, 0.68), (0.06, 0.07, 0.075), rot_euler=(0, 0, math.radians(-sx * 16)), bevel_w=0.010, mat_idx=7)
        # Flush rear wrap-around tail lamps
        add_box(bm, (sx * 0.58, -1.89, 0.80), (0.32, 0.10, 0.14), bevel_w=0.020, mat_idx=6)

    add_jp_plate(bm, (0, 1.97, 0.43), plate_idx=8, facing_front=True, trim_idx=2)
    add_jp_plate(bm, (0, -1.95, 0.56), plate_idx=8, facing_front=False, trim_idx=2)
    add_wing_mirrors(bm, hw, 0.64, 0.99, 0, 2)
    add_door_handles(bm, hw, (0.05, -0.82), 0.84, 0)
    add_wheel_arches(bm, hw, (1.22, -1.24), wr, arch_idx=0, well_idx=2)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.22, -1.24, wr, 0.20, mats, spokes=5)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=3.92, width=1.68, paint_hex=paint_hex)


def create_02_jp_kei_tallwagon():
    paint_hex = "#D9C3A3"
    mats = car_materials(paint_hex, roof_hex="#F7F8FA")
    root = make_empty("Vehicle_02_JP_Kei_TallWagon")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["roof"], mats["glass"], mats["glass_dark"], mats["trim"],
          mats["grille"], mats["chrome"], mats["headlamp"], mats["taillamp"], mats["amber"], mats["plate_yellow"]]
    bm = bmesh.new()

    hw = 0.74
    wr = 0.285
    add_lofted_shell(bm, [
        (-1.69, 0.24, 0.62, 1.02, 0.68, hw,   0.72, 0.015),
        (-1.45, 0.21, 0.62, 1.04, 0.70, hw,   0.73, 0.015),
        ( 1.05, 0.21, 0.62, 1.03, 0.70, hw,   0.73, 0.02),
        ( 1.54, 0.23, 0.62, 0.97, 0.68, 0.73, 0.70, 0.025),
        ( 1.69, 0.27, 0.58, 0.88, 0.64, 0.70, 0.66, 0.018),
    ], mat_idx=0)

    add_tapered_cabin(bm, -1.64, 1.15, 0.99, 1.72, 0.72, 0.66, front_rake=0.22, back_rake=0.07,
                      glass_idx=2, roof_idx=1, pillar_idx=4, pillar_ys=(0.12, -0.78), dark_pillar=True, trim_idx=4)
    for sx in (-1, 1):
        add_box(bm, (sx * (hw + 0.004), -1.16, 0.94), (0.014, 0.82, 0.026), bevel_w=0.004, mat_idx=4)

    add_box(bm, (0, 1.67, 0.78), (1.10, 0.06, 0.16), bevel_w=0.016, mat_idx=5)
    add_box(bm, (0, 1.69, 0.80), (0.94, 0.04, 0.042), bevel_w=0.008, mat_idx=6)
    add_box(bm, (0, 1.67, 0.44), (1.06, 0.06, 0.16), bevel_w=0.016, mat_idx=5)
    for sx in (-1, 1):
        # Flush tucked N-BOX square-round headlamps!
        add_box(bm, (sx * 0.50, 1.66, 0.78), (0.24, 0.09, 0.17), bevel_w=0.022, mat_idx=4)
        add_box(bm, (sx * 0.50, 1.69, 0.78), (0.20, 0.07, 0.14), bevel_w=0.022, mat_idx=7)
        add_box(bm, (sx * 0.56, 1.69, 0.67), (0.09, 0.06, 0.045), bevel_w=0.008, mat_idx=9)
        add_box(bm, (sx * 0.62, -1.67, 1.05), (0.12, 0.07, 0.46), bevel_w=0.020, mat_idx=8)

    add_jp_plate(bm, (0, 1.70, 0.44), plate_idx=10, facing_front=True, trim_idx=4)
    add_jp_plate(bm, (0, -1.70, 0.56), plate_idx=10, facing_front=False, trim_idx=4)
    add_wing_mirrors(bm, hw, 0.95, 1.06, 1, 4)
    add_door_handles(bm, hw, (0.30, -0.18), 0.88, 6)
    add_wheel_arches(bm, hw, (1.14, -1.16), wr, arch_idx=0, well_idx=4)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.07, 1.14, -1.16, wr, 0.17, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=3.38, width=1.48, paint_hex=paint_hex)


def create_03_jp_kei_truck():
    paint_hex = "#F1F3F5"
    mats = car_materials(paint_hex, paint_rough=0.22, paint_metal=0.08)
    root = make_empty("Vehicle_03_JP_Kei_Truck")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["glass"], mats["trim"], mats["grille"], mats["chrome"],
          mats["headlamp"], mats["taillamp"], mats["amber"], mats["plate_yellow"],
          mats["crate_blue"], mats["crate_green"], mats["cardboard"]]
    bm = bmesh.new()

    hw = 0.74
    wr = 0.275
    add_lofted_shell(bm, [
        (0.28, 0.34, 0.72, 1.08, 0.72, hw,   0.73, 0.01),
        (1.48, 0.32, 0.72, 1.06, 0.70, hw,   0.71, 0.02),
        (1.68, 0.36, 0.68, 0.97, 0.66, 0.71, 0.66, 0.018),
    ], mat_idx=0)
    add_tapered_cabin(bm, 0.30, 1.62, 1.04, 1.72, 0.72, 0.66, front_rake=0.22, back_rake=0.04,
                      glass_idx=1, roof_idx=0, pillar_idx=0, pillar_ys=(), dark_pillar=False, trim_idx=2)

    add_box(bm, (0, -0.35, 0.46), (0.86, 2.55, 0.18), bevel_w=0.02, mat_idx=2)
    add_box(bm, (0, 1.67, 0.42), (1.44, 0.13, 0.19), bevel_w=0.024, mat_idx=2)

    add_box(bm, (0, -0.70, 0.70), (1.48, 1.92, 0.10), bevel_w=0.015, mat_idx=0)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.715, -0.70, 0.92), (0.055, 1.92, 0.34), bevel_w=0.010, mat_idx=0)
        for ry in (-1.45, -0.70, 0.05):
            add_box(bm, (sx * 0.745, ry, 0.92), (0.02, 0.04, 0.32), bevel_w=0.004, mat_idx=0)
        add_box(bm, (sx * 0.62, -1.48, 0.26), (0.24, 0.025, 0.24), bevel_w=0.004, mat_idx=2)
    add_box(bm, (0, -1.64, 0.92), (1.48, 0.055, 0.34), bevel_w=0.010, mat_idx=0)

    for sx in (-0.68, 0.68):
        add_cylinder(bm, (sx, 0.23, 0.74), (sx, 0.23, 1.73), 0.024, 0.024, segs=8, mat_idx=0)
    add_cylinder(bm, (-0.70, 0.23, 1.73), (0.70, 0.23, 1.73), 0.026, 0.026, segs=8, mat_idx=0)
    add_cylinder(bm, (-0.68, 0.23, 1.40), (0.68, 0.23, 1.40), 0.018, 0.018, segs=8, mat_idx=0)
    for gx in (-0.34, 0.0, 0.34):
        add_cylinder(bm, (gx, 0.23, 1.40), (gx, 0.23, 1.73), 0.014, 0.014, segs=8, mat_idx=0)

    add_box(bm, (-0.32, -0.25, 0.96), (0.58, 0.44, 0.42), bevel_w=0.016, mat_idx=9)
    add_box(bm, (-0.32, -0.78, 0.96), (0.58, 0.44, 0.42), bevel_w=0.016, mat_idx=10)
    add_box(bm, (0.30, -0.52, 0.98), (0.56, 0.64, 0.46), bevel_w=0.014, mat_idx=11)
    add_box(bm, (0.28, -1.24, 0.92), (0.54, 0.48, 0.34), bevel_w=0.012, mat_idx=11)

    add_box(bm, (0, 1.66, 0.78), (0.86, 0.06, 0.16), bevel_w=0.014, mat_idx=3)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.52, 1.63, 0.79), (0.22, 0.09, 0.15), bevel_w=0.018, mat_idx=2)
        add_box(bm, (sx * 0.52, 1.65, 0.79), (0.19, 0.07, 0.13), bevel_w=0.018, mat_idx=5)
        add_box(bm, (sx * 0.58, 1.65, 0.68), (0.09, 0.06, 0.045), bevel_w=0.008, mat_idx=7)
        add_box(bm, (sx * 0.52, -1.65, 0.56), (0.26, 0.06, 0.10), bevel_w=0.014, mat_idx=6)
    add_jp_plate(bm, (0, 1.72, 0.43), plate_idx=8, facing_front=True, trim_idx=2)
    add_jp_plate(bm, (0, -1.65, 0.54), plate_idx=8, facing_front=False, trim_idx=2)
    add_wing_mirrors(bm, hw, 1.46, 1.12, 2, 2)
    add_door_handles(bm, hw, (0.58,), 0.88, 2)
    add_wheel_arches(bm, hw, (1.12,), wr, arch_idx=0, well_idx=2)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.12, -1.04, wr, 0.16, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=3.36, width=1.48, paint_hex=paint_hex)


def create_04_jp_minivan_mpv():
    paint_hex = "#1E3252"
    mats = car_materials(paint_hex)
    root = make_empty("Vehicle_04_JP_Minivan_MPV")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["glass"], mats["glass_dark"], mats["trim"], mats["grille"],
          mats["chrome"], mats["headlamp"], mats["taillamp"], mats["amber"], mats["plate_white"], mats["black_gloss"]]
    bm = bmesh.new()

    hw = 0.90
    wr = 0.335
    add_lofted_shell(bm, [
        (-2.28, 0.26, 0.64, 1.06, 0.82, hw,   0.85, 0.02),
        (-1.95, 0.22, 0.64, 1.08, 0.85, hw,   0.87, 0.025),
        ( 1.15, 0.22, 0.64, 1.06, 0.85, hw,   0.86, 0.025),
        ( 1.95, 0.24, 0.62, 0.99, 0.83, 0.88, 0.82, 0.035),
        ( 2.22, 0.27, 0.58, 0.92, 0.78, 0.84, 0.76, 0.025),
        ( 2.28, 0.31, 0.54, 0.82, 0.70, 0.78, 0.70, 0.018),
    ], mat_idx=0)

    add_tapered_cabin(bm, -2.20, 1.48, 1.03, 1.82, 0.84, 0.74, front_rake=0.62, back_rake=0.14,
                      glass_idx=2, roof_idx=0, pillar_idx=10, pillar_ys=(0.24, -0.96), dark_pillar=True, trim_idx=10)
    add_box(bm, (0, -2.06, 1.83), (1.42, 0.18, 0.06), bevel_w=0.014, mat_idx=0)

    # Signature bold Japanese Alphard/Voxy chrome multi-slat grille!
    add_box(bm, (0, 2.24, 0.66), (1.08, 0.08, 0.48), bevel_w=0.018, mat_idx=4)
    for gz in (0.48, 0.57, 0.66, 0.75, 0.84):
        add_box(bm, (0, 2.28, gz), (1.00, 0.04, 0.028), bevel_w=0.006, mat_idx=5)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.54, 2.26, 0.66), (0.04, 0.06, 0.46), bevel_w=0.008, mat_idx=5)
        # Flush sleek LED headlights tucked cleanly into upper nose corners!
        add_box(bm, (sx * 0.60, 2.21, 0.80), (0.28, 0.11, 0.12), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.018, mat_idx=10)
        add_box(bm, (sx * 0.60, 2.24, 0.80), (0.24, 0.09, 0.095), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.016, mat_idx=6)
        add_box(bm, (sx * 0.65, -2.24, 0.98), (0.38, 0.09, 0.16), bevel_w=0.020, mat_idx=7)
        add_box(bm, (sx * (hw + 0.004), -1.52, 0.96), (0.014, 1.05, 0.026), bevel_w=0.004, mat_idx=3)
    add_box(bm, (0, -2.27, 1.00), (1.26, 0.04, 0.045), bevel_w=0.008, mat_idx=5)

    add_jp_plate(bm, (0, 2.30, 0.44), plate_idx=9, facing_front=True, trim_idx=3)
    add_jp_plate(bm, (0, -2.28, 0.72), plate_idx=9, facing_front=False, trim_idx=3)
    add_wing_mirrors(bm, hw, 1.05, 1.12, 0, 3)
    add_door_handles(bm, hw, (0.45, -0.02), 0.92, 5)
    add_wheel_arches(bm, hw, (1.42, -1.42), wr, arch_idx=0, well_idx=3)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.42, -1.42, wr, 0.22, mats, spokes=6)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=4.56, width=1.80, paint_hex=paint_hex)


def create_05_jp_police_crown():
    paint_hex = "#F4F6F9"
    mats = car_materials(paint_hex, paint_rough=0.14, paint_metal=0.08)
    root = make_empty("Vehicle_05_JP_Police_Crown")
    body = make_empty("Body", parent=root)

    siren_l = make_mat("Patocar_SirenL", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)
    siren_r = make_mat("Patocar_SirenR", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)

    ml = [mats["paint"], mats["black_gloss"], mats["glass"], mats["trim"], mats["grille"],
          mats["chrome"], mats["headlamp"], mats["taillamp"], mats["plate_white"], mats["gold"], siren_l, siren_r]
    bm = bmesh.new()

    hw = 0.88
    wr = 0.32
    # Clean crisp two-tone Toyota Crown Patocar shell (white upper, gloss black below z=0.60)
    add_lofted_shell(bm, [
        (-2.23, 0.24, 0.56, 0.90, 0.76, 0.84, 0.78, 0.02),
        (-1.88, 0.22, 0.58, 0.94, 0.82, hw,   0.82, 0.03),
        (-1.25, 0.20, 0.58, 0.96, 0.84, hw,   0.83, 0.025),
        ( 1.00, 0.20, 0.58, 0.94, 0.84, hw,   0.82, 0.03),
        ( 1.85, 0.22, 0.58, 0.88, 0.80, 0.86, 0.79, 0.035),
        ( 2.16, 0.25, 0.56, 0.79, 0.74, 0.80, 0.73, 0.025),
        ( 2.23, 0.29, 0.52, 0.70, 0.66, 0.72, 0.66, 0.018),
    ], mat_idx=0, lower_mat_idx=1, lower_split_z=0.60)

    add_tapered_cabin(bm, -1.42, 1.02, 0.93, 1.45, 0.80, 0.68, front_rake=0.52, back_rake=0.44,
                      glass_idx=2, roof_idx=0, pillar_idx=0, pillar_ys=(-0.18,), dark_pillar=True, trim_idx=1)

    add_lightbar(bm, -0.18, 1.52, 1.16, base_idx=0, lens_l_idx=10, lens_r_idx=11, boomerang=True, riser=True)

    # Flush Crown front grille + gold police crest + front red flashers + tucked headlamps!
    add_box(bm, (0, 2.20, 0.58), (0.98, 0.08, 0.28), bevel_w=0.018, mat_idx=4)
    add_box(bm, (0, 2.24, 0.62), (0.13, 0.04, 0.13), bevel_w=0.018, mat_idx=9)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.32, 2.24, 0.62), (0.11, 0.04, 0.055), bevel_w=0.008, mat_idx=10 if sx < 0 else 11)
        add_box(bm, (sx * 0.54, 2.18, 0.68), (0.26, 0.11, 0.12), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.018, mat_idx=1)
        add_box(bm, (sx * 0.54, 2.21, 0.68), (0.22, 0.09, 0.095), rot_euler=(0, 0, math.radians(-sx * 14)), bevel_w=0.016, mat_idx=6)
        add_box(bm, (sx * 0.60, -2.19, 0.80), (0.36, 0.10, 0.13), bevel_w=0.018, mat_idx=7)

    add_jp_plate(bm, (0, 2.25, 0.42), plate_idx=8, facing_front=True, trim_idx=3)
    add_jp_plate(bm, (0, -2.23, 0.64), plate_idx=8, facing_front=False, trim_idx=3)
    add_wing_mirrors(bm, hw, 0.68, 1.00, 0, 1)
    add_door_handles(bm, hw, (0.08, -0.78), 0.85, 5)
    add_wheel_arches(bm, hw, (1.36, -1.36), wr, arch_idx=1, well_idx=3)

    split_by_material(bm, ml, [
        ("BodyPaint", {mats["paint"]}),
        ("HeadLamp", {mats["headlamp"]}),
        ("TailLamp", {mats["taillamp"]}),
        ("SirenL", {siren_l}),
        ("SirenR", {siren_r}),
    ], "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.36, -1.36, wr, 0.21, mats, spokes=5)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=4.46, width=1.76, paint_hex=paint_hex)


def create_06_jp_ambulance_himedic():
    paint_hex = "#F5F7FA"
    mats = car_materials(paint_hex, paint_rough=0.16, paint_metal=0.05)
    root = make_empty("Vehicle_06_JP_Ambulance_HiMedic")
    body = make_empty("Body", parent=root)

    siren_l = make_mat("Amb_SirenL", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)
    siren_r = make_mat("Amb_SirenR", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)

    ml = [mats["paint"], mats["red_stripe"], mats["glass"], mats["glass_dark"], mats["trim"],
          mats["grille"], mats["chrome"], mats["headlamp"], mats["taillamp"], mats["plate_white"], siren_l, siren_r]
    bm = bmesh.new()

    hw = 0.94
    wr = 0.36
    # Clean HiMedic shell — nose slopes from (y=2.28, z=1.28) back to brow (y=1.76, z=2.24)
    add_lofted_shell(bm, [
        (-2.65, 0.30, 0.95, 2.28, 0.88, hw,   0.86, 0.04),
        (-2.35, 0.26, 0.95, 2.34, 0.90, hw,   0.88, 0.05),
        ( 1.25, 0.26, 0.95, 2.34, 0.90, hw,   0.88, 0.05),
        ( 1.76, 0.26, 0.92, 2.24, 0.90, hw,   0.85, 0.035),
        ( 2.28, 0.28, 0.88, 1.28, 0.88, 0.92, 0.86, 0.03),
        ( 2.58, 0.30, 0.80, 1.18, 0.84, 0.88, 0.82, 0.025),
        ( 2.65, 0.34, 0.72, 1.08, 0.78, 0.84, 0.76, 0.018),
    ], mat_idx=0)

    # Flush red EMS belt stripe cleanly tucked inside bumper edges (NO poking out!)
    add_box(bm, (0, -0.05, 1.04), (hw * 2 + 0.018, 5.06, 0.22), bevel_w=0.018, mat_idx=1)
    add_box(bm, (0, 2.60, 1.04), (1.42, 0.10, 0.18), bevel_w=0.016, mat_idx=1)
    for sx in (-1, 1):
        add_box(bm, (sx * (hw + 0.010), -0.95, 1.72), (0.022, 0.18, 0.56), bevel_w=0.005, mat_idx=1)
        add_box(bm, (sx * (hw + 0.010), -0.95, 1.72), (0.022, 0.56, 0.18), bevel_w=0.005, mat_idx=1)
        # Flush cab side window + rear bay privacy glass
        add_box(bm, (sx * (hw - 0.01), 1.46, 1.66), (0.04, 0.98, 0.60), bevel_w=0.016, mat_idx=2)
        add_box(bm, (sx * (hw - 0.01), 0.12, 1.72), (0.04, 1.24, 0.52), bevel_w=0.016, mat_idx=3)

    # MATHEMATICALLY FLUSH raked front windshield matching exact slope from (2.26, 1.32) to (1.79, 2.16)!
    add_flush_quad_pane(bm, (-0.78, 2.24, 1.34), (0.78, 2.24, 1.34),
                        (0.76, 1.81, 2.14), (-0.76, 1.81, 2.14), thickness=0.06, mat_idx=2)
    # Windshield wipers
    for wx in (-0.32, 0.22):
        add_cylinder(bm, (wx - 0.18, 2.27, 1.36), (wx + 0.22, 2.24, 1.41), 0.010, 0.009, segs=6, mat_idx=4)
    add_box(bm, (0, -2.63, 1.72), (1.44, 0.05, 0.64), bevel_w=0.016, mat_idx=3)

    add_lightbar(bm, 1.56, 2.35, 1.52, base_idx=4, lens_l_idx=10, lens_r_idx=11, boomerang=False, riser=False)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.70, -2.56, 2.28), (0.28, 0.16, 0.13), bevel_w=0.028, mat_idx=10 if sx < 0 else 11)
        add_box(bm, (sx * 0.34, 2.63, 0.84), (0.15, 0.04, 0.075), bevel_w=0.010, mat_idx=10 if sx < 0 else 11)

    add_box(bm, (0, 2.61, 0.84), (1.12, 0.07, 0.26), bevel_w=0.016, mat_idx=5)
    add_box(bm, (0, 2.64, 0.92), (1.02, 0.04, 0.04), bevel_w=0.008, mat_idx=6)
    add_box(bm, (0, 2.60, 0.44), (1.80, 0.14, 0.24), bevel_w=0.028, mat_idx=4)
    add_box(bm, (0, -2.63, 0.42), (1.82, 0.20, 0.20), bevel_w=0.028, mat_idx=4)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.62, 2.61, 0.86), (0.28, 0.09, 0.19), bevel_w=0.020, mat_idx=4)
        add_box(bm, (sx * 0.62, 2.64, 0.86), (0.24, 0.07, 0.16), bevel_w=0.020, mat_idx=7)
        add_box(bm, (sx * 0.76, -2.62, 0.92), (0.16, 0.07, 0.46), bevel_w=0.018, mat_idx=8)

    add_jp_plate(bm, (0, 2.67, 0.46), plate_idx=9, facing_front=True, trim_idx=4)
    add_jp_plate(bm, (0, -2.66, 0.78), plate_idx=9, facing_front=False, trim_idx=4)
    add_wing_mirrors(bm, hw, 1.98, 1.44, 4, 4)
    add_wheel_arches(bm, hw, (1.62, -1.56), wr, arch_idx=0, well_idx=4)

    split_by_material(bm, ml, [
        ("BodyPaint", {mats["paint"]}),
        ("HeadLamp", {mats["headlamp"]}),
        ("TailLamp", {mats["taillamp"]}),
        ("SirenL", {siren_l}),
        ("SirenR", {siren_r}),
    ], "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.09, 1.62, -1.56, wr, 0.23, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=5.30, width=1.88, paint_hex=paint_hex)


def create_07_jp_fire_pumper():
    paint_hex = "#CC1B24"
    mats = car_materials(paint_hex, paint_rough=0.16, paint_metal=0.14)
    root = make_empty("Vehicle_07_JP_Fire_Pumper")
    body = make_empty("Body", parent=root)

    siren_l = make_mat("Fire_SirenL", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)
    siren_r = make_mat("Fire_SirenR", "#E11D2E", roughness=0.10, metallic=0.05, em_hex="#FF1E2E", em_str=3.5)

    ml = [mats["paint"], mats["white_clean"], mats["shutter"], mats["chrome"], mats["glass"],
          mats["trim"], mats["grille"], mats["headlamp"], mats["taillamp"], mats["gold"], mats["plate_white"], siren_l, siren_r]
    bm = bmesh.new()

    hw = 0.96
    wr = 0.40
    # Clean square-front cab-over double cab
    add_lofted_shell(bm, [
        (0.62, 0.54, 1.35, 2.38, 0.92, hw,   0.90, 0.03),
        (2.65, 0.54, 1.35, 2.36, 0.92, hw,   0.88, 0.03),
        (2.82, 0.58, 1.32, 2.26, 0.88, 0.94, 0.86, 0.02),
        (2.92, 0.62, 1.24, 1.48, 0.86, 0.92, 0.88, 0.015),
    ], mat_idx=0)
    # Mathematically flush steep cab-over windshield from (2.90, 1.52) to (2.82, 2.22)!
    add_flush_quad_pane(bm, (-0.82, 2.90, 1.52), (0.82, 2.90, 1.52),
                        (0.80, 2.82, 2.22), (-0.80, 2.82, 2.22), thickness=0.06, mat_idx=4)
    for wx in (-0.34, 0.24):
        add_cylinder(bm, (wx - 0.20, 2.92, 1.54), (wx + 0.22, 2.91, 1.58), 0.010, 0.009, segs=6, mat_idx=5)
    for sx in (-1, 1):
        add_box(bm, (sx * (hw - 0.01), 2.15, 1.84), (0.04, 0.96, 0.66), bevel_w=0.016, mat_idx=4)
        add_box(bm, (sx * (hw - 0.01), 1.12, 1.84), (0.04, 0.78, 0.66), bevel_w=0.016, mat_idx=4)

    add_box(bm, (0, -1.20, 1.48), (hw * 2, 3.44, 1.76), bevel_w=0.05, mat_idx=0)
    add_box(bm, (0, 0.0, 0.54), (1.58, 5.65, 0.28), bevel_w=0.03, mat_idx=5)
    add_box(bm, (0, -0.04, 0.76), (hw * 2 + 0.020, 5.66, 0.14), bevel_w=0.018, mat_idx=1)

    for sx in (-1, 1):
        for sy in (0.0, -2.28):
            add_box(bm, (sx * (hw + 0.006), sy, 1.54), (0.035, 0.94, 1.24), bevel_w=0.010, mat_idx=2)
            for kz in range(5):
                add_box(bm, (sx * (hw + 0.022), sy, 1.06 + kz * 0.24), (0.012, 0.88, 0.022), bevel_w=0.003, mat_idx=5)
        add_box(bm, (sx * (hw + 0.005), -1.14, 1.50), (0.035, 1.02, 1.20), bevel_w=0.010, mat_idx=5)
        for ky in (-1.38, -0.90):
            add_cylinder(bm, (sx * hw, ky, 1.28), (sx * (hw + 0.09), ky, 1.28), 0.082, 0.082, segs=14, mat_idx=9)
            add_cylinder(bm, (sx * (hw + 0.08), ky, 1.28), (sx * (hw + 0.12), ky, 1.28), 0.092, 0.092, segs=14, mat_idx=3)
    add_box(bm, (0, -2.91, 1.48), (1.42, 0.04, 1.32), bevel_w=0.010, mat_idx=2)

    for lx in (-0.36, 0.36):
        add_box(bm, (lx, -0.92, 2.50), (0.065, 3.80, 0.095), bevel_w=0.012, mat_idx=3)
        add_cylinder(bm, (lx, -2.30, 2.36), (lx, -2.30, 2.48), 0.022, 0.022, segs=8, mat_idx=5)
        add_cylinder(bm, (lx, 0.25, 2.36), (lx, 0.25, 2.48), 0.022, 0.022, segs=8, mat_idx=5)
    for k in range(11):
        add_cylinder(bm, (-0.35, 0.72 - k * 0.33, 2.50), (0.35, 0.72 - k * 0.33, 2.50), 0.020, 0.020, segs=8, mat_idx=3)

    add_lightbar(bm, 2.25, 2.42, 1.54, base_idx=5, lens_l_idx=11, lens_r_idx=12, boomerang=False, riser=False)
    add_box(bm, (0, 2.91, 1.12), (1.44, 0.07, 0.34), bevel_w=0.016, mat_idx=6)
    for gz in (1.02, 1.12, 1.22):
        add_box(bm, (0, 2.94, gz), (1.34, 0.035, 0.026), bevel_w=0.005, mat_idx=3)
    add_box(bm, (0, 2.94, 1.38), (0.17, 0.04, 0.17), bevel_w=0.018, mat_idx=9)
    add_box(bm, (0, 2.91, 0.62), (1.90, 0.20, 0.26), bevel_w=0.028, mat_idx=3)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.72, 2.99, 0.64), (0.28, 0.08, 0.16), bevel_w=0.018, mat_idx=7)
        add_box(bm, (sx * 0.76, 2.91, 1.38), (0.15, 0.05, 0.11), bevel_w=0.016, mat_idx=11 if sx < 0 else 12)
        add_box(bm, (sx * 0.78, -2.91, 0.78), (0.24, 0.07, 0.16), bevel_w=0.016, mat_idx=8)
    add_jp_plate(bm, (0, 3.01, 0.60), plate_idx=10, facing_front=True, trim_idx=5)
    add_jp_plate(bm, (0, -2.93, 0.66), plate_idx=10, facing_front=False, trim_idx=5)
    add_wing_mirrors(bm, hw, 2.78, 1.72, 5, 3)
    add_wheel_arches(bm, hw, (1.92, -1.78), wr, arch_idx=5, well_idx=5)

    split_by_material(bm, ml, [
        ("BodyPaint", {mats["paint"]}),
        ("HeadLamp", {mats["headlamp"]}),
        ("TailLamp", {mats["taillamp"]}),
        ("SirenL", {siren_l}),
        ("SirenR", {siren_r}),
    ], "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.10, 1.92, -1.78, wr, 0.26, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=5.90, width=1.92, paint_hex=paint_hex)


def create_08_jp_garbage_packer():
    paint_hex = "#2E9B63"
    mats = car_materials(paint_hex)
    root = make_empty("Vehicle_08_JP_Garbage_Packer")
    body = make_empty("Body", parent=root)

    siren_l = make_mat("Garb_SirenL", "#F59E0B", roughness=0.12, metallic=0.05, em_hex="#FFAA10", em_str=3.0)
    siren_r = make_mat("Garb_SirenR", "#F59E0B", roughness=0.12, metallic=0.05, em_hex="#FFAA10", em_str=3.0)

    ml = [mats["paint"], mats["white_clean"], mats["green_pale"], mats["glass"], mats["trim"],
          mats["grille"], mats["chrome"], mats["headlamp"], mats["taillamp"], mats["hazard_yel"],
          mats["plate_green"], siren_l, siren_r]
    bm = bmesh.new()

    hw = 0.94
    wr = 0.38
    add_lofted_shell(bm, [
        (1.15, 0.54, 1.25, 2.15, 0.88, 0.92, 0.86, 0.03),
        (2.55, 0.54, 1.25, 2.12, 0.88, 0.92, 0.84, 0.03),
        (2.70, 0.58, 1.22, 2.02, 0.84, 0.90, 0.82, 0.02),
        (2.78, 0.62, 1.12, 1.38, 0.82, 0.88, 0.84, 0.015),
    ], mat_idx=1)
    # Mathematically flush cab windshield from (2.76, 1.40) to (2.70, 1.98)!
    add_flush_quad_pane(bm, (-0.78, 2.76, 1.40), (0.78, 2.76, 1.40),
                        (0.76, 2.70, 1.98), (-0.76, 2.70, 1.98), thickness=0.06, mat_idx=3)
    for wx in (-0.30, 0.22):
        add_cylinder(bm, (wx - 0.18, 2.78, 1.42), (wx + 0.20, 2.77, 1.46), 0.010, 0.009, segs=6, mat_idx=4)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.91, 1.98, 1.66), (0.04, 1.08, 0.60), bevel_w=0.016, mat_idx=3)

    add_box(bm, (0, 0.0, 0.52), (1.50, 5.25, 0.28), bevel_w=0.03, mat_idx=4)
    add_box(bm, (0, 2.76, 0.58), (1.82, 0.16, 0.24), bevel_w=0.028, mat_idx=4)

    add_lofted_shell(bm, [
        (-1.95, 0.72, 1.55, 2.38, 0.92, hw, 0.88, 0.08),
        (-0.45, 0.72, 1.55, 2.40, 0.92, hw, 0.88, 0.08),
        ( 1.02, 0.72, 1.55, 2.38, 0.92, hw, 0.88, 0.08),
    ], mat_idx=0)
    add_box(bm, (0, -0.46, 1.44), (hw * 2 + 0.020, 2.90, 0.34), bevel_w=0.018, mat_idx=2)
    for ry in (-1.55, -0.82, -0.08, 0.65):
        for sx in (-1, 1):
            add_box(bm, (sx * (hw + 0.014), ry, 1.55), (0.032, 0.062, 1.52), bevel_w=0.009, mat_idx=0)

    add_lofted_shell(bm, [
        (-2.82, 0.82, 1.28, 1.82, 0.88, 0.90, 0.84, 0.05),
        (-2.55, 0.76, 1.48, 2.26, 0.90, 0.92, 0.86, 0.06),
        (-1.92, 0.72, 1.55, 2.38, 0.92, hw,   0.88, 0.08),
    ], mat_idx=0)
    add_box(bm, (0, -2.81, 1.22), (1.48, 0.14, 0.72), bevel_w=0.02, mat_idx=4)
    add_box(bm, (0, -2.84, 0.66), (1.76, 0.16, 0.14), bevel_w=0.02, mat_idx=9)
    add_box(bm, (0, -2.92, 0.42), (1.58, 0.28, 0.06), bevel_w=0.015, mat_idx=4)
    for sx in (-1, 1):
        add_cylinder(bm, (sx * 0.88, -2.74, 0.88), (sx * 0.88, -2.74, 1.65), 0.018, 0.018, segs=8, mat_idx=6)

    add_lightbar(bm, 2.08, 2.18, 1.32, base_idx=4, lens_l_idx=11, lens_r_idx=12, boomerang=False, riser=False)
    add_box(bm, (0, 2.76, 1.06), (1.34, 0.07, 0.28), bevel_w=0.016, mat_idx=5)
    add_box(bm, (0, 2.79, 1.14), (1.22, 0.04, 0.04), bevel_w=0.008, mat_idx=6)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.66, 2.83, 0.60), (0.26, 0.08, 0.16), bevel_w=0.018, mat_idx=7)
        add_box(bm, (sx * 0.76, -2.82, 0.78), (0.22, 0.07, 0.14), bevel_w=0.016, mat_idx=8)
    add_jp_plate(bm, (0, 2.85, 0.56), plate_idx=10, facing_front=True, trim_idx=4)
    add_jp_plate(bm, (0, -2.86, 0.54), plate_idx=10, facing_front=False, trim_idx=4)
    add_wing_mirrors(bm, 0.92, 2.64, 1.56, 4, 6)
    add_wheel_arches(bm, hw, (1.88, -1.52), wr, arch_idx=4, well_idx=4)

    split_by_material(bm, ml, [
        ("BodyPaint", {mats["paint"]}),
        ("HeadLamp", {mats["headlamp"]}),
        ("TailLamp", {mats["taillamp"]}),
        ("SirenL", {siren_l}),
        ("SirenR", {siren_r}),
    ], "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.10, 1.88, -1.52, wr, 0.25, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=5.75, width=1.88, paint_hex=paint_hex)


def create_09_jp_tokyo_taxi():
    paint_hex = "#162442"
    mats = car_materials(paint_hex, paint_rough=0.14, paint_metal=0.22)
    root = make_empty("Vehicle_09_JP_Tokyo_Taxi")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["glass"], mats["glass_dark"], mats["trim"], mats["grille"],
          mats["chrome"], mats["headlamp"], mats["taillamp"], mats["amber"], mats["plate_green"],
          mats["taxi_lamp"], mats["gold"], mats["siren_red"]]
    bm = bmesh.new()

    hw = 0.85
    wr = 0.315
    add_lofted_shell(bm, [
        (-2.20, 0.26, 0.62, 1.00, 0.78, hw,   0.80, 0.02),
        (-1.85, 0.22, 0.62, 1.02, 0.80, hw,   0.82, 0.02),
        ( 1.05, 0.22, 0.62, 1.02, 0.80, hw,   0.82, 0.025),
        ( 1.82, 0.24, 0.60, 0.97, 0.78, 0.83, 0.79, 0.030),
        ( 2.14, 0.26, 0.58, 0.89, 0.74, 0.80, 0.74, 0.022),
        ( 2.20, 0.30, 0.54, 0.80, 0.68, 0.74, 0.68, 0.016),
    ], mat_idx=0)

    add_tapered_cabin(bm, -2.06, 1.24, 0.99, 1.72, 0.80, 0.70, front_rake=0.38, back_rake=0.18,
                      glass_idx=1, roof_idx=0, pillar_idx=0, pillar_ys=(0.08, -1.06), dark_pillar=True, trim_idx=3)

    add_box(bm, (0, 0.38, 1.77), (0.36, 0.20, 0.045), bevel_w=0.010, mat_idx=3)
    add_box(bm, (0, 0.38, 1.87), (0.34, 0.16, 0.16), bevel_w=0.036, mat_idx=10)
    # Trim gold pinstripe cleanly inside front fender curve!
    add_box(bm, (0, -0.08, 0.86), (hw * 2 + 0.012, 3.65, 0.022), bevel_w=0.004, mat_idx=11)
    add_box(bm, (-0.42, 1.12, 1.12), (0.14, 0.04, 0.065), bevel_w=0.008, mat_idx=12)

    # Flush chrome-framed JPN TAXI grille & tucked headlamps!
    add_box(bm, (0, 2.18, 0.72), (0.94, 0.07, 0.30), bevel_w=0.018, mat_idx=4)
    add_box(bm, (0, 2.20, 0.72), (0.98, 0.04, 0.32), bevel_w=0.014, mat_idx=5)
    add_box(bm, (0, 2.21, 0.72), (0.88, 0.04, 0.24), bevel_w=0.010, mat_idx=4)
    for gz in (0.64, 0.72, 0.80):
        add_box(bm, (0, 2.22, gz), (0.86, 0.03, 0.022), bevel_w=0.004, mat_idx=5)
    add_box(bm, (0, 2.17, 0.36), (1.60, 0.11, 0.15), bevel_w=0.022, mat_idx=3)
    add_box(bm, (0, -2.18, 0.36), (1.60, 0.11, 0.15), bevel_w=0.022, mat_idx=3)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.56, 2.16, 0.74), (0.24, 0.10, 0.17), bevel_w=0.022, mat_idx=3)
        add_box(bm, (sx * 0.56, 2.19, 0.74), (0.20, 0.08, 0.14), bevel_w=0.020, mat_idx=6)
        add_box(bm, (sx * 0.66, -2.17, 1.00), (0.16, 0.08, 0.42), bevel_w=0.020, mat_idx=7)
        add_box(bm, (sx * (hw + 0.004), -1.48, 0.94), (0.014, 0.92, 0.024), bevel_w=0.004, mat_idx=3)

    add_jp_plate(bm, (0, 2.23, 0.44), plate_idx=9, facing_front=True, trim_idx=3)
    add_jp_plate(bm, (0, -2.20, 0.66), plate_idx=9, facing_front=False, trim_idx=3)
    # Solidly anchored fender mirrors sitting cleanly on top of front fenders!
    for sx in (-1, 1):
        add_cylinder(bm, (sx * 0.70, 1.56, 0.96), (sx * 0.74, 1.56, 1.07), 0.016, 0.014, segs=8, mat_idx=3)
        add_box(bm, (sx * 0.76, 1.56, 1.10), (0.13, 0.08, 0.09), bevel_w=0.020, mat_idx=0)
    add_door_handles(bm, hw, (0.22, -0.22), 0.90, 5)
    add_wheel_arches(bm, hw, (1.36, -1.36), wr, arch_idx=0, well_idx=3)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.36, -1.36, wr, 0.20, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=4.40, width=1.70, paint_hex=paint_hex)


def create_10_jp_delivery_van():
    paint_hex = "#EDE5D2"
    mats = car_materials(paint_hex, paint_rough=0.22, paint_metal=0.06)
    root = make_empty("Vehicle_10_JP_Delivery_Van")
    body = make_empty("Body", parent=root)

    ml = [mats["paint"], mats["courier_green"], mats["courier_amber"], mats["glass"], mats["trim"],
          mats["grille"], mats["chrome"], mats["headlamp"], mats["taillamp"], mats["plate_green"], mats["alloy"]]
    bm = bmesh.new()

    hw = 0.88
    wr = 0.34
    # Nose slopes cleanly from (2.22, 1.32) back to roof brow (1.82, 2.20)
    add_lofted_shell(bm, [
        (-2.38, 0.28, 1.05, 2.28, 0.84, hw,   0.85, 0.03),
        (-2.10, 0.26, 1.05, 2.32, 0.85, hw,   0.86, 0.035),
        ( 1.25, 0.26, 1.05, 2.32, 0.85, hw,   0.86, 0.035),
        ( 1.82, 0.26, 1.00, 2.20, 0.85, hw,   0.83, 0.03),
        ( 2.24, 0.28, 0.90, 1.32, 0.82, 0.86, 0.80, 0.025),
        ( 2.38, 0.32, 0.78, 1.14, 0.78, 0.82, 0.76, 0.018),
    ], mat_idx=0)

    # Flush Courier livery bands tucked cleanly inside the body taper!
    add_box(bm, (0, -0.10, 0.62), (hw * 2 + 0.016, 4.46, 0.54), bevel_w=0.018, mat_idx=1)
    add_box(bm, (0, -0.10, 0.95), (hw * 2 + 0.020, 4.48, 0.11), bevel_w=0.014, mat_idx=2)
    for sx in (-1, 1):
        add_box(bm, (sx * (hw + 0.006), -0.62, 1.62), (0.018, 2.80, 0.90), bevel_w=0.014, mat_idx=0)
        add_box(bm, (sx * (hw - 0.01), 1.54, 1.68), (0.04, 0.90, 0.62), bevel_w=0.016, mat_idx=3)

    # MATHEMATICALLY FLUSH raked front windshield matching exact slope from (2.22, 1.36) to (1.84, 2.14)!
    add_flush_quad_pane(bm, (-0.74, 2.22, 1.36), (0.74, 2.22, 1.36),
                        (0.73, 1.85, 2.12), (-0.73, 1.85, 2.12), thickness=0.06, mat_idx=3)
    for wx in (-0.30, 0.20):
        add_cylinder(bm, (wx - 0.16, 2.24, 1.38), (wx + 0.20, 2.22, 1.43), 0.009, 0.008, segs=6, mat_idx=4)

    add_box(bm, (0, -2.38, 1.34), (0.024, 0.04, 1.74), bevel_w=0.004, mat_idx=4)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.42, -2.37, 1.82), (0.56, 0.04, 0.46), bevel_w=0.016, mat_idx=3)

    for sx in (-0.70, 0.70):
        add_cylinder(bm, (sx, -2.05, 2.40), (sx, 0.95, 2.40), 0.020, 0.020, segs=8, mat_idx=10)
    for ry in (-1.95, -1.00, 0.0, 0.85):
        add_cylinder(bm, (-0.70, ry, 2.40), (0.70, ry, 2.40), 0.016, 0.016, segs=8, mat_idx=10)

    add_box(bm, (0, 2.36, 0.86), (1.06, 0.07, 0.22), bevel_w=0.014, mat_idx=5)
    add_box(bm, (0, 2.35, 0.44), (1.70, 0.14, 0.22), bevel_w=0.026, mat_idx=4)
    add_box(bm, (0, -2.37, 0.40), (1.72, 0.16, 0.18), bevel_w=0.026, mat_idx=4)
    for sx in (-1, 1):
        add_box(bm, (sx * 0.58, 2.36, 0.86), (0.26, 0.09, 0.17), bevel_w=0.020, mat_idx=4)
        add_box(bm, (sx * 0.58, 2.39, 0.86), (0.22, 0.07, 0.14), bevel_w=0.018, mat_idx=7)
        add_box(bm, (sx * 0.72, -2.36, 0.84), (0.15, 0.07, 0.40), bevel_w=0.018, mat_idx=8)
    add_jp_plate(bm, (0, 2.42, 0.44), plate_idx=9, facing_front=True, trim_idx=4)
    add_jp_plate(bm, (0, -2.39, 0.68), plate_idx=9, facing_front=False, trim_idx=4)
    add_wing_mirrors(bm, hw, 2.00, 1.46, 4, 4)
    add_wheel_arches(bm, hw, (1.52, -1.42), wr, arch_idx=4, well_idx=4)

    split_by_material(bm, ml, [("BodyPaint", {mats["paint"]}), ("HeadLamp", {mats["headlamp"]}), ("TailLamp", {mats["taillamp"]})],
                      "BodyDetails", body)
    wheels = add_four_wheels(root, hw - 0.08, 1.52, -1.42, wr, 0.22, mats, hubcap=True)
    return dict(root=root, body=body, wheels=wheels, wheel_r=wr, length=4.76, width=1.76, paint_hex=paint_hex)


# ---------------------------------------------------------------------------
# Baked 3D Driving Animations (30 FPS NLA Clips)
# ---------------------------------------------------------------------------
ANIM_SPECS = [
    ("Idle", 60, True, "Engine idle vibration micro-heave on Body"),
    ("Drive_Cruise", 30, True, "Smooth forward driving loop: all 4 wheels spin 2x + subtle suspension bob"),
    ("Brake_Stop", 40, False, "Decelerating wheels to stop + forward braking nose-dive pitch on Body"),
]


def bake_vehicle_animations(rig):
    body = rig["body"]
    wheels = list(rig["wheels"].values())
    nodes = [body] + wheels
    rest_rot = {o: o.rotation_euler.copy() for o in nodes}
    rest_loc = {o: o.location.copy() for o in nodes}

    def reset():
        for o in nodes:
            o.rotation_euler = rest_rot[o].copy()
            o.location = rest_loc[o].copy()

    def begin(name):
        reset()
        for o in nodes:
            if not o.animation_data:
                o.animation_data_create()
            o.animation_data.action = bpy.data.actions.new(f"{name}_{o.name}")

    def key_all(f):
        for o in nodes:
            o.keyframe_insert("rotation_euler", frame=f)
            if o == body:
                o.keyframe_insert("location", frame=f)

    def end(name, end_f):
        for o in nodes:
            act = o.animation_data.action
            trk = o.animation_data.nla_tracks.new()
            trk.name = name
            st = trk.strips.new(name, 1, act)
            st.action_frame_start = 1
            st.action_frame_end = end_f
            o.animation_data.action = None
        reset()

    begin("Idle")
    for f in (1, 16, 31, 46, 60):
        u = (f - 1) / 59.0
        body.location = rest_loc[body] + Vector((0, 0, 0.004 * math.sin(u * 4 * math.tau)))
        key_all(f)
    end("Idle", 60)

    begin("Drive_Cruise")
    for i in range(11):
        f = 1 + i * 3
        u = i / 10.0
        ang = -2.0 * math.tau * u
        body.location = rest_loc[body] + Vector((0, 0, 0.008 * math.sin(u * 2 * math.tau)))
        for w in wheels:
            w.rotation_euler = Euler((rest_rot[w].x + ang, rest_rot[w].y, rest_rot[w].z), 'XYZ')
        key_all(f)
    end("Drive_Cruise", 31)

    begin("Brake_Stop")
    for i in range(11):
        f = 1 + i * 4
        u = i / 10.0
        u_s = min(1.0, u / 0.72)
        ang = -1.6 * math.tau * (1.0 - (1.0 - u_s) ** 2)
        pitch = math.radians(-2.6) * math.sin((u / 0.72) * math.pi) if u < 0.72 else math.radians(0.6) * math.sin(((u - 0.72) / 0.28) * math.pi)
        body.rotation_euler = Euler((pitch, 0, 0), 'XYZ')
        for w in wheels:
            w.rotation_euler = Euler((rest_rot[w].x + ang, rest_rot[w].y, rest_rot[w].z), 'XYZ')
        key_all(f)
    end("Brake_Stop", 41)


# ---------------------------------------------------------------------------
# Studio Lighting, Export & Rendering
# ---------------------------------------------------------------------------
def setup_studio_and_render(out_png):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'OPTIX'
    prefs.get_devices()
    for d in prefs.devices:
        d.use = (d.type == 'OPTIX')
    scene.cycles.device = 'GPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 960
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    try:
        scene.view_settings.look = 'AgX - Punchy'
    except Exception:
        pass
    scene.view_settings.exposure = -0.15

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = hex_to_rgba("#D8E0EB")
    bg.inputs["Strength"].default_value = 0.65

    min_v, max_v = Vector((1e9, 1e9, 1e9)), Vector((-1e9, -1e9, -1e9))
    bpy.context.view_layer.update()
    for o in bpy.data.objects:
        if o.type == 'MESH':
            for c in o.bound_box:
                wc = o.matrix_world @ Vector(c)
                for k in range(3):
                    min_v[k] = min(min_v[k], wc[k])
                    max_v[k] = max(max_v[k], wc[k])
    center = (min_v + max_v) * 0.5
    extent = max_v - min_v
    radius = max(extent.y * 0.50, extent.z * 0.68, 1.8)

    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, radius=24.0, segments=48)
    fm = bpy.data.meshes.new("Floor")
    bm.to_mesh(fm); bm.free()
    fo = bpy.data.objects.new("Floor", fm)
    bpy.context.collection.objects.link(fo)
    fo.data.materials.append(make_mat("StudioFloor", "#CBD4E1", roughness=0.72, metallic=0.0))
    fo.location = (0, 0, -0.002)

    def light(n, loc, energy, size, hex_c):
        ld = bpy.data.lights.new(n, 'AREA')
        ld.energy = energy; ld.size = size; ld.color = hex_to_rgba(hex_c)[:3]
        lo = bpy.data.objects.new(n, ld); bpy.context.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = (center - lo.location).to_track_quat('-Z', 'Y').to_euler()

    light("Key", (radius * 2.5, radius * 2.0, radius * 2.4), 1350, 4.2, "#FFF6EB")
    light("Fill", (-radius * 2.4, radius * 1.0, radius * 1.6), 520, 5.2, "#D8E8FF")
    light("Rim", (-radius * 1.4, -radius * 2.4, radius * 2.1), 880, 3.6, "#FFFFFF")

    cd = bpy.data.cameras.new("Cam"); cd.lens = 50.0
    co = bpy.data.objects.new("Cam", cd); bpy.context.collection.objects.link(co); scene.camera = co
    co.location = center + Vector((0.80, 0.58, 0.28)).normalized() * (radius * 3.35)
    co.rotation_euler = (center - co.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)


def export_vehicle(root, slug):
    bpy.ops.object.select_all(action='DESELECT')
    def sel(o):
        o.select_set(True)
        for ch in o.children:
            sel(ch)
    sel(root)

    glb = os.path.join(MODELS_DIR, f"{slug}.glb")
    fbx = os.path.join(MODELS_DIR, f"{slug}.fbx")
    bpy.ops.export_scene.gltf(filepath=glb, use_selection=True, export_format='GLB',
                              export_animations=True, export_animation_mode='NLA_TRACKS',
                              export_nla_strips_merged_animation_name='')
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='Y', axis_up='Z', bake_space_transform=False,
                             bake_anim=True, bake_anim_use_all_bones=False,
                             bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.5)
    return glb, fbx


VEHICLES = [
    ("01_JP_Compact_Hatch",     "Japanese Compact Hatchback",   "هاتشباك يابانية (يارس/فيت)",     "Normal_0",  create_01_jp_compact_hatch),
    ("02_JP_Kei_TallWagon",     "Japanese Kei Tall Wagon",      "كي-كار عائلية (N-BOX)",          "Normal_1",  create_02_jp_kei_tallwagon),
    ("03_JP_Kei_Truck",         "Japanese Kei Mini Truck",      "بيك-أب ياباني صغير (軽トラ)",     "Normal_2",  create_03_jp_kei_truck),
    ("04_JP_Minivan_MPV",       "Japanese Family Minivan",      "ميني فان عائلية (ألفارد/سيرينا)", "Normal_3",  create_04_jp_minivan_mpv),
    ("05_JP_Police_Crown",      "Tokyo Police Patocar",         "سيارة شرطة طوكيو (كراون)",       "Police",    create_05_jp_police_crown),
    ("06_JP_Ambulance_HiMedic", "Japanese HiMedic Ambulance",   "إسعاف طوكيو (هايميديك)",         "Ambulance", create_06_jp_ambulance_himedic),
    ("07_JP_Fire_Pumper",       "Japanese Municipal Fire Truck","إطفائية يابانية (بومبر)",         "FireEngine",create_07_jp_fire_pumper),
    ("08_JP_Garbage_Packer",    "Japanese Refuse Packer Truck", "شاحنة قمامة بلدية يابانية",      "Garbage",   create_08_jp_garbage_packer),
    ("09_JP_Tokyo_Taxi",        "Tokyo JPN TAXI",               "تاكسي طوكيو الحديث (JPN TAXI)",  "Normal_4",  create_09_jp_tokyo_taxi),
    ("10_JP_Delivery_Van",      "Japanese Parcel Delivery Van", "فان توصيل طرود ياباني",          "Normal_5",  create_10_jp_delivery_van),
]


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = {a for a in args if not a.startswith("--")}
    manifest = {
        "schemaVersion": 1,
        "blenderVersion": "5.2.3 LTS",
        "coordinateSystem": {
            "blender": "+Y forward, +Z up, +X right, ground Z=0, units=meters",
            "unityAfterFbxImport": "+Z forward, +Y up, +X right, ground Y=0, scale=1.0",
        },
        "animations": [
            {"name": n, "frames": f, "fps": 30, "loop": lp, "description": d}
            for (n, f, lp, d) in ANIM_SPECS
        ],
        "vehicles": [],
    }
    for slug, name_en, name_ar, slot, fn in VEHICLES:
        if only and slug not in only:
            continue
        clear_scene()
        rig = fn()
        bake_vehicle_animations(rig)
        glb, fbx = export_vehicle(rig["root"], slug)
        png = os.path.join(RENDERS_DIR, f"{slug}.png")
        setup_studio_and_render(png)
        manifest["vehicles"].append({
            "id": slug,
            "displayName": name_en,
            "displayNameAr": name_ar,
            "trafficCarSlot": slot,
            "fbx": f"Tools/Vehicles/Models/{slug}.fbx",
            "glb": f"Tools/Vehicles/Models/{slug}.glb",
            "previewPng": f"Tools/Vehicles/Renders/{slug}.png",
            "defaultPaintHex": rig["paint_hex"],
            "wheelRadius": rig["wheel_r"],
            "length": rig["length"],
            "width": rig["width"],
            "hasSiren": slot in ("Police", "Ambulance", "FireEngine", "Garbage"),
        })
        print(f"[OK] {slug} -> GLB ({os.path.getsize(glb)//1024}KB), FBX ({os.path.getsize(fbx)//1024}KB), PNG")

    if not only:
        mp = os.path.join(BASE_DIR, "vehicles_manifest.json")
        with open(mp, "w", encoding="utf-8") as fp:
            json.dump(manifest, fp, ensure_ascii=False, indent=2)
        print(f"[OK] Wrote {mp}")


if __name__ == "__main__":
    main()
