"""
Cyclaw 3D Bicycle Showcase & Animation Generator (Blender 5.2+)
Generates 10 distinct, realistic-stylized, Unity-ready 3D bicycle models (.fbx & .glb)
with:
  - Clean Cyclaw-compatible hierarchy (TiltPivot, FramePaint, SteerPivot tilted to true
    head-tube axis, FrontWheel, BackWheel, CrankPivot, PedalL/R, SeatPoint, GripL/R,
    HeadlightLens, HeadlightSpot)
  - 7 baked NLA animation clips per bike (Idle, Ride_Pedal, Coast_Freewheel,
    Steer_Left, Steer_Right, Brake_Stop, Walk_Push)
  - Machine-readable bicycles_manifest.json for Unity / Claude integration
  - Studio preview renders (does NOT touch Unity Assets/)

Coordinate system in Blender: +Y forward, +Z up, +X right, ground at Z = 0.
Exported FBX uses axis_forward='Y', axis_up='Z' -> maps cleanly to Unity +Z forward, +Y up, +X right.
"""

import bpy
import bmesh
import json
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

# ---------------------------------------------------------------------------
# Output directories
# ---------------------------------------------------------------------------
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
GAME_DIR = os.path.join(BASE_DIR, "..", "..", "Assets", "Art", "Bicycles")
MODELS_DIR = os.path.join(BASE_DIR, "Models")
RENDERS_DIR = os.path.join(BASE_DIR, "Renders")
os.makedirs(MODELS_DIR, exist_ok=True)
os.makedirs(RENDERS_DIR, exist_ok=True)
os.makedirs(GAME_DIR, exist_ok=True)


# ---------------------------------------------------------------------------
# Helpers: scene reset, materials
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


def make_mat(name, color_hex, roughness=0.35, metallic=0.0, coat=0.0, emission_hex=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = hex_to_rgba(color_hex)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Coat Weight" in bsdf.inputs and coat > 0:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.08
    if emission_hex and emission_strength > 0:
        if "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = hex_to_rgba(emission_hex)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def common_materials(paint_hex, accent_hex, saddle_hex="#5A3620", grip_hex="#262A31",
                     rim_hex="#D6DCE5", rim_metal=0.85, rim_rough=0.22,
                     frame_rough=0.20, frame_metal=0.18, frame_coat=0.75):
    return {
        "paint": make_mat(f"Paint_{paint_hex}", paint_hex, roughness=frame_rough, metallic=frame_metal, coat=frame_coat),
        "accent": make_mat(f"Accent_{accent_hex}", accent_hex, roughness=0.24, metallic=0.22, coat=0.5),
        "chrome": make_mat("Chrome_Metal", "#D8E0EA", roughness=0.12, metallic=0.95),
        "alloy": make_mat("Brushed_Alloy", "#AEB8C6", roughness=0.28, metallic=0.84),
        "dark_metal": make_mat("Dark_Metal", "#232830", roughness=0.36, metallic=0.72),
        "matte_black": make_mat("Matte_Black_Plastic", "#1D2128", roughness=0.52, metallic=0.08),
        "rim": make_mat(f"Rim_{rim_hex}_{rim_metal}", rim_hex, roughness=rim_rough, metallic=rim_metal),
        "rubber": make_mat("Tire_Rubber", "#1A1E24", roughness=0.78, metallic=0.0),
        "whitewall": make_mat("Whitewall_Rubber", "#EAE4D7", roughness=0.70, metallic=0.0),
        "gumwall": make_mat("Gumwall_Rubber", "#B5844E", roughness=0.72, metallic=0.0),
        "saddle": make_mat(f"Saddle_{saddle_hex}", saddle_hex, roughness=0.52, metallic=0.02, coat=0.10),
        "grip": make_mat(f"Grip_{grip_hex}", grip_hex, roughness=0.66, metallic=0.0),
        "wicker": make_mat("Wicker_Basket", "#B88446", roughness=0.72, metallic=0.0),
        "brass": make_mat("Brass_Metal", "#CFA03B", roughness=0.20, metallic=0.92),
        "gold_anod": make_mat("Gold_Anodized", "#D49A30", roughness=0.18, metallic=0.90),
        "spring_red": make_mat("Shock_Red", "#D92626", roughness=0.22, metallic=0.30, coat=0.6),
        "headlight": make_mat("Headlight_Warm", "#FFF4CE", roughness=0.08, metallic=0.05,
                              emission_hex="#FFEFA8", emission_strength=3.2),
        "headlight_yellow": make_mat("Headlight_Yellow", "#FFC822", roughness=0.08, metallic=0.05,
                                     emission_hex="#FFBE18", emission_strength=3.0),
        "led_green": make_mat("LED_Green", "#22C55E", roughness=0.12, metallic=0.0,
                              emission_hex="#22C55E", emission_strength=3.8),
        "reflector": make_mat("Reflector_Red", "#E02434", roughness=0.15, metallic=0.05,
                              emission_hex="#FF1E2D", emission_strength=2.0),
        "bottle": make_mat("Water_Bottle", "#E2E8F0", roughness=0.32, metallic=0.0, coat=0.25),
        "leather_bag": make_mat("Leather_Bag", "#73401E", roughness=0.55, metallic=0.02, coat=0.10),
        "matte_carbon": make_mat("Matte_Carbon", "#1F232A", roughness=0.34, metallic=0.28, coat=0.25),
    }


def link_mesh_obj(name, bm, mat, parent=None, smooth=True):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
        mesh.set_sharp_from_angle(angle=math.radians(62))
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


def extract_submesh_by_mat(src_bm, mat_list, target_mats, new_name, parent, remainder_name=None,
                           xform_matrix=None, smooth=True):
    """
    Splits `src_bm` into:
      1) `new_name` containing all faces whose material is in `target_mats` (single material),
      2) `remainder_name` (if provided) containing all remaining faces.
    Optionally transforms all vertices by `xform_matrix` (used to bake geometry into tilted SteerPivot space).
    """
    if xform_matrix is not None:
        bmesh.ops.transform(src_bm, matrix=xform_matrix, verts=src_bm.verts)
    src_bm.verts.index_update()
    src_bm.faces.index_update()

    target_indices = {i for i, m in enumerate(mat_list) if m in target_mats}
    bm_target = bmesh.new()
    bm_rem = bmesh.new()

    def copy_faces(dst_bm, keep_target):
        vmap = {}
        used_mat_indices = []
        idx_remap = {}
        for f in src_bm.faces:
            is_t = f.material_index in target_indices
            if is_t != keep_target:
                continue
            if f.material_index not in idx_remap:
                idx_remap[f.material_index] = len(used_mat_indices)
                used_mat_indices.append(mat_list[f.material_index])
            verts = []
            for v in f.verts:
                if v.index not in vmap:
                    vmap[v.index] = dst_bm.verts.new(v.co)
                verts.append(vmap[v.index])
            try:
                nf = dst_bm.faces.new(verts)
                nf.material_index = idx_remap[f.material_index]
            except ValueError:
                pass
        return used_mat_indices

    t_mats = copy_faces(bm_target, True)
    r_mats = copy_faces(bm_rem, False)
    src_bm.free()

    target_obj = None
    if len(bm_target.faces) > 0:
        target_obj = link_mesh_obj(new_name, bm_target, t_mats, parent=parent, smooth=smooth)
    else:
        bm_target.free()

    rem_obj = None
    if remainder_name is not None and len(bm_rem.faces) > 0:
        rem_obj = link_mesh_obj(remainder_name, bm_rem, r_mats, parent=parent, smooth=smooth)
    else:
        bm_rem.free()

    return target_obj, rem_obj


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_size = 0.05
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


# ---------------------------------------------------------------------------
# Geometry Primitives
# ---------------------------------------------------------------------------
def catmull_rom(pts, samples_per_seg=8):
    pts = [Vector(p) for p in pts]
    if len(pts) < 2:
        return pts
    if len(pts) == 2:
        return [pts[0].lerp(pts[1], i / samples_per_seg) for i in range(samples_per_seg + 1)]
    ext = [pts[0] + (pts[0] - pts[1])] + pts + [pts[-1] + (pts[-1] - pts[-2])]
    out = []
    for i in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
        n = samples_per_seg
        for s in range(n):
            t = s / n
            t2, t3 = t * t, t * t * t
            v = 0.5 * ((2 * p1) + (-p0 + p2) * t +
                       (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 +
                       (-p0 + 3 * p1 - 3 * p2 + p3) * t3)
            out.append(v)
    out.append(pts[-1])
    return out


def head_bot_above_wheel(front_axle, outer_r, head_angle_rad, clear=0.042, rake=0.042):
    z_hb = 2.0 * outer_r + clear
    y_hb = front_axle.y - rake - (z_hb - front_axle.z) / math.tan(head_angle_rad)
    return Vector((0.0, y_hb, z_hb))


def keep_off_wheel(pts, axle, min_r):
    """Push centreline points out of a wheel/fender circle so tubes never run through the tyre."""
    out = []
    for p in pts:
        d = Vector((0, p.y - axle.y, p.z - axle.z))
        out.append(axle + d.normalized() * min_r + Vector((p.x, 0, 0)) if d.length < min_r else p)
    return out


def front_axle_clear(fa, bb, outer_r, ha, clear, rake, gap):
    """Move the front axle forward until a straight down tube clears tyre + fender + tube radius (gap)."""
    fa = fa.copy()
    while True:
        hb = head_bot_above_wheel(fa, outer_r, ha, clear=clear, rake=rake)
        d = (hb - bb).normalized()
        v = fa - bb
        if abs(v.y * d.z - v.z * d.y) >= outer_r + gap:
            return fa
        fa.y += 0.002


def add_lever(bm, grip_pts, mat_idx):
    """Brake lever: clamp on the inner end of the grip, blade running in front of the fingers."""
    a, b = Vector(grip_pts[0]), Vector(grip_pts[-1])
    d = (b - a).normalized()
    f = Vector((-d.y, d.x, 0)).normalized()
    if f.y < 0:
        f = -f
    dn = Vector((0, 0, -0.012))
    c = a - d * 0.014
    add_cylinder(bm, c - d * 0.009, c + d * 0.009, 0.0185, 0.0185, segs=12, mat_idx=mat_idx)
    add_tube(bm, [c, c + f * 0.034 + dn, c + f * 0.046 + d * 0.030 + dn, c + f * 0.040 + d * 0.105 + dn * 1.4],
             [0.009, 0.007, 0.0055, 0.0050], segs=8, mat_idx=mat_idx)


def add_caliper(bm, pos, width, mat_idx):
    """Rim brake straddling the tyre."""
    p = Vector(pos)
    add_beveled_box(bm, p, (width + 0.012, 0.020, 0.016), bevel_w=0.005, mat_idx=mat_idx)
    for sx in (-1, 1):
        add_beveled_box(bm, p + Vector((sx * width * 0.5, 0, -0.026)), (0.011, 0.018, 0.052), bevel_w=0.004, mat_idx=mat_idx)


def add_tube(bm, points, radius, segs=16, caps=True, squash_x=1.0, squash_z=1.0, mat_idx=0):
    pts = [Vector(p) for p in points]
    if len(pts) < 2:
        return
    if isinstance(radius, (int, float)):
        radii = [float(radius)] * len(pts)
    else:
        r_in = list(radius)
        radii = []
        for i in range(len(pts)):
            u = i / max(1, len(pts) - 1) * (len(r_in) - 1)
            k = min(int(u), len(r_in) - 2)
            f = u - k
            radii.append(r_in[k] * (1 - f) + r_in[k + 1] * f)

    tangents = []
    for i in range(len(pts)):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == len(pts) - 1:
            t = pts[-1] - pts[-2]
        else:
            t = pts[i + 1] - pts[i - 1]
        t = Vector((0, 0, 1)) if t.length < 1e-7 else t.normalized()
        tangents.append(t)

    t0 = tangents[0]
    ref = Vector((1, 0, 0)) if abs(t0.dot(Vector((1, 0, 0)))) < 0.9 else Vector((0, 0, 1))
    n = (ref - t0 * ref.dot(t0)).normalized()
    b = t0.cross(n).normalized()

    rings = []
    for i, (p, t, r) in enumerate(zip(pts, tangents, radii)):
        if i > 0:
            rot_q = tangents[i - 1].rotation_difference(t)
            n = (rot_q @ n).normalized()
            n = (n - t * n.dot(t)).normalized()
            b = t.cross(n).normalized()
        ring = []
        for s in range(segs):
            ang = 2.0 * math.pi * s / segs
            offset = (n * math.cos(ang) * squash_x + b * math.sin(ang) * squash_z) * r
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segs):
            sn = (s + 1) % segs
            f = bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
            f.material_index = mat_idx

    if caps:
        c0 = bm.verts.new(pts[0] - tangents[0] * (radii[0] * 0.25))
        c1 = bm.verts.new(pts[-1] + tangents[-1] * (radii[-1] * 0.25))
        for s in range(segs):
            sn = (s + 1) % segs
            f0 = bm.faces.new((rings[0][sn], rings[0][s], c0))
            f0.material_index = mat_idx
            f1 = bm.faces.new((rings[-1][s], rings[-1][sn], c1))
            f1.material_index = mat_idx


def add_cylinder(bm, p0, p1, r0, r1=None, segs=16, caps=True, mat_idx=0):
    if r1 is None:
        r1 = r0
    add_tube(bm, [Vector(p0), Vector(p1)], [r0, r1], segs=segs, caps=caps, mat_idx=mat_idx)


def add_beveled_box(bm, center, size, rot_euler=(0, 0, 0), bevel_w=0.004, mat_idx=0):
    tmp = bmesh.new()
    mat = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    bmesh.ops.create_cube(tmp, size=1.0, matrix=mat)
    if bevel_w > 0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel_w, segments=3 if bevel_w > 0.01 else 2, profile=0.5, affect='EDGES', clamp_overlap=True)
    xform = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
    tmp.verts.index_update()
    vmap = [bm.verts.new(v.co) for v in tmp.verts]
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.material_index = mat_idx
    tmp.free()


def add_sphere(bm, center, radius, scale=(1, 1, 1), segs=16, rings=10, mat_idx=0):
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=segs, v_segments=rings, radius=radius)
    xform = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    bmesh.ops.transform(tmp, matrix=xform, verts=tmp.verts)
    tmp.verts.index_update()
    vmap = [bm.verts.new(v.co) for v in tmp.verts]
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.material_index = mat_idx
    tmp.free()


def add_torus_yz(bm, center, major_r, minor_rx, minor_rz=None, major_segs=48, minor_segs=16, mat_idx=0):
    if minor_rz is None:
        minor_rz = minor_rx
    c = Vector(center)
    rings = []
    for i in range(major_segs):
        theta = 2.0 * math.pi * i / major_segs
        cy, cz = math.cos(theta), math.sin(theta)
        ring = []
        for j in range(minor_segs):
            phi = 2.0 * math.pi * j / minor_segs
            cp, sp = math.cos(phi), math.sin(phi)
            x = c.x + minor_rx * sp
            r = major_r + minor_rz * cp
            y = c.y + r * cy
            z = c.z + r * cz
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)
    for i in range(major_segs):
        inext = (i + 1) % major_segs
        for j in range(minor_segs):
            jnext = (j + 1) % minor_segs
            f = bm.faces.new((rings[i][j], rings[inext][j], rings[inext][jnext], rings[i][jnext]))
            f.material_index = mat_idx


def add_coil_spring(bm, p0, p1, coil_r, wire_r, turns=5.5, mat_idx=0):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    L = axis.length
    d = axis.normalized()
    ref = Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 1, 0))
    u = (ref - d * ref.dot(d)).normalized()
    v = d.cross(u).normalized()
    pts = []
    steps = int(turns * 14)
    for i in range(steps + 1):
        t = i / steps
        ang = t * turns * 2.0 * math.pi
        p = p0 + d * (t * L) + (u * math.cos(ang) + v * math.sin(ang)) * coil_r
        pts.append(p)
    add_tube(bm, pts, wire_r, segs=8, caps=True, mat_idx=mat_idx)


# ---------------------------------------------------------------------------
# Modular Bicycle Components
# ---------------------------------------------------------------------------
def build_wheel(name, center, outer_r, tire_w, tire_h, rim_depth, mats, parent,
                spokes=20, sidewall=None, knobby=False, disc_brake=False,
                hub_motor=False, pegs=False, rim_mat_key="rim", is_rear=False, aero_spokes=False,
                rest_rot=(0, 0, 0), cog_x=0.044):
    wheel_empty = make_empty(name, loc=center, rot=rest_rot, parent=parent)
    sw_mat = mats["gumwall"] if sidewall == "gum" else mats["whitewall"]
    mat_list = [mats["rubber"], mats[rim_mat_key], mats["chrome"], mats["dark_metal"], sw_mat, mats["accent"]]
    bm = bmesh.new()

    tire_major = outer_r - tire_h * 0.5
    add_torus_yz(bm, (0, 0, 0), tire_major, tire_w * 0.5, tire_h * 0.5, major_segs=48, minor_segs=16, mat_idx=0)

    if sidewall in ("white", "gum"):
        for sx in (-1, 1):
            add_torus_yz(bm, (sx * tire_w * 0.43, 0, 0), tire_major - tire_h * 0.08,
                         tire_w * 0.11, tire_h * 0.29, major_segs=44, minor_segs=10, mat_idx=4)

    if knobby:
        n_lugs = 36 if outer_r > 0.28 else 28
        lug_w = tire_w * 0.26
        lug_l = (2 * math.pi * outer_r) / n_lugs * 0.42
        lug_h = max(0.010, tire_h * 0.17)
        for i in range(n_lugs):
            ang = 2.0 * math.pi * i / n_lugs
            cy, cz = math.cos(ang), math.sin(ang)
            r_top = outer_r - lug_h * 0.15
            if i % 2 == 0:
                add_beveled_box(bm, (0, r_top * cy, r_top * cz),
                                (lug_w * 1.4, lug_h, lug_l),
                                rot_euler=(ang, 0, 0), bevel_w=0.002, mat_idx=0)
            else:
                for sx in (-1, 1):
                    add_beveled_box(bm, (sx * tire_w * 0.28, (r_top - 0.004) * cy, (r_top - 0.004) * cz),
                                    (lug_w, lug_h * 0.9, lug_l * 0.95),
                                    rot_euler=(ang, 0, 0), bevel_w=0.002, mat_idx=0)

    rim_outer = outer_r - tire_h * 0.85
    rim_major = rim_outer - rim_depth * 0.5
    rim_w = tire_w * 0.62
    add_torus_yz(bm, (0, 0, 0), rim_major, rim_w * 0.5, rim_depth * 0.55, major_segs=48, minor_segs=12, mat_idx=1)

    hub_w = 0.070 if not is_rear else 0.100
    if tire_w > 0.085:
        hub_w += 0.032
    hub_r = 0.068 if (hub_motor and is_rear) else 0.022
    body_w = hub_w * (0.66 if hub_r > 0.05 else 1.0)
    add_cylinder(bm, (-body_w * 0.5, 0, 0), (body_w * 0.5, 0, 0), hub_r, hub_r, segs=24, mat_idx=3)
    for sx in (-1, 1):
        fl_x = sx * (body_w * 0.36)
        add_cylinder(bm, (fl_x - 0.004, 0, 0), (fl_x + 0.004, 0, 0), hub_r + 0.010, hub_r + 0.010, segs=20, mat_idx=2)
    add_cylinder(bm, (-hub_w * 0.68, 0, 0), (hub_w * 0.68, 0, 0), 0.008, 0.008, segs=10, mat_idx=2)

    if is_rear:
        for k, cr in enumerate((0.044, 0.036, 0.028)):
            cx = cog_x - 0.006 + k * 0.006
            add_cylinder(bm, (cx - 0.0025, 0, 0), (cx + 0.0025, 0, 0), cr, cr, segs=18, mat_idx=2)

    if disc_brake:
        rx = -hub_w * 0.44
        rotor_r = min(0.095, outer_r * 0.30)
        add_torus_yz(bm, (rx, 0, 0), rotor_r - 0.012, 0.0025, 0.012, major_segs=32, minor_segs=8, mat_idx=2)
        for s in range(6):
            ang = 2 * math.pi * s / 6
            add_cylinder(bm, (rx, 0, 0), (rx, (rotor_r - 0.012) * math.cos(ang), (rotor_r - 0.012) * math.sin(ang)),
                         0.004, 0.004, segs=6, mat_idx=3)

    if pegs:
        for sx in (-1, 1):
            add_cylinder(bm, (sx * hub_w * 0.55, 0, 0), (sx * (hub_w * 0.55 + 0.095), 0, 0), 0.018, 0.018, segs=14, mat_idx=3)
            add_cylinder(bm, (sx * (hub_w * 0.55 + 0.085), 0, 0), (sx * (hub_w * 0.55 + 0.098), 0, 0), 0.019, 0.019, segs=14, mat_idx=5)

    spoke_end_r = rim_major - rim_depth * 0.35
    if aero_spokes:
        for i in range(spokes):
            ang = 2 * math.pi * i / spokes
            sx = (-1 if i % 2 == 0 else 1) * hub_w * 0.32
            p0 = Vector((sx, hub_r * 0.7 * math.cos(ang + 0.25), hub_r * 0.7 * math.sin(ang + 0.25)))
            p1 = Vector((0, spoke_end_r * math.cos(ang), spoke_end_r * math.sin(ang)))
            add_cylinder(bm, p0, p1, 0.0030, 0.0022, segs=6, caps=False, mat_idx=3)
    else:
        for i in range(spokes):
            ang = 2 * math.pi * i / spokes
            side = -1 if i % 2 == 0 else 1
            twist = 0.28 * side
            p0 = Vector((side * hub_w * 0.34, hub_r * 0.85 * math.cos(ang + twist), hub_r * 0.85 * math.sin(ang + twist)))
            p1 = Vector((0, spoke_end_r * math.cos(ang), spoke_end_r * math.sin(ang)))
            add_cylinder(bm, p0, p1, 0.0022, 0.0022, segs=5, caps=False, mat_idx=2)

    link_mesh_obj(f"{name}_Mesh", bm, mat_list, parent=wheel_empty, smooth=True)
    return wheel_empty


def build_fender(bm, wheel_center, outer_r, width, deg_start, deg_end, mat_idx=0, stay_mat_idx=1, stay_degs=(), mounts=()):
    c = Vector(wheel_center)
    r = outer_r + 0.018
    for m, deg in mounts:   # brackets from a frame point down to the fender crown
        a = math.radians(deg)
        add_cylinder(bm, Vector(m), c + Vector((0, math.cos(a), math.sin(a))) * (r + 0.015), 0.007, 0.006, segs=8, mat_idx=stay_mat_idx)
    steps = 26
    prof_pts = 7
    rings = []
    for i in range(steps + 1):
        ang = math.radians(deg_start + (deg_end - deg_start) * i / steps)
        rad_dir = Vector((0, math.cos(ang), math.sin(ang)))
        ring = []
        for j in range(prof_pts):
            u = (j / (prof_pts - 1)) * 2.0 - 1.0
            x = u * width * 0.55
            arch = (1.0 - u * u) * 0.018
            p = c + rad_dir * (r + arch) + Vector((x, 0, 0))
            ring.append(bm.verts.new(p))
        rings.append(ring)

    thick = 0.004
    inner_rings = []
    for i in range(steps + 1):
        ang = math.radians(deg_start + (deg_end - deg_start) * i / steps)
        rad_dir = Vector((0, math.cos(ang), math.sin(ang)))
        inner_rings.append([bm.verts.new(v.co - rad_dir * thick) for v in rings[i]])

    for i in range(steps):
        for j in range(prof_pts - 1):
            f1 = bm.faces.new((rings[i][j], rings[i][j + 1], rings[i + 1][j + 1], rings[i + 1][j]))
            f1.material_index = mat_idx
            f2 = bm.faces.new((inner_rings[i][j + 1], inner_rings[i][j], inner_rings[i + 1][j], inner_rings[i + 1][j + 1]))
            f2.material_index = mat_idx
        for edge_j in (0, prof_pts - 1):
            if edge_j == 0:
                f = bm.faces.new((inner_rings[i][0], rings[i][0], rings[i + 1][0], inner_rings[i + 1][0]))
            else:
                f = bm.faces.new((rings[i][-1], inner_rings[i][-1], inner_rings[i + 1][-1], rings[i + 1][-1]))
            f.material_index = mat_idx

    for idx in (0, steps):
        for j in range(prof_pts - 1):
            if idx == 0:
                f = bm.faces.new((rings[0][j + 1], rings[0][j], inner_rings[0][j], inner_rings[0][j + 1]))
            else:
                f = bm.faces.new((rings[-1][j], rings[-1][j + 1], inner_rings[-1][j + 1], inner_rings[-1][j]))
            f.material_index = mat_idx

    for deg_s in stay_degs:
        ang = math.radians(deg_s)
        pt_end = c + Vector((0, math.cos(ang) * (r + 0.005), math.sin(ang) * (r + 0.005)))
        for sx in (-1, 1):
            add_cylinder(bm, c + Vector((sx * 0.055, 0, 0)),
                         pt_end + Vector((sx * width * 0.48, 0, 0)), 0.0032, 0.0032, segs=6, mat_idx=stay_mat_idx)


def build_saddle(bm, pos, style="comfort", mat_idx=0, metal_idx=1, tilt_deg=0.0):
    p = Vector(pos)
    rot = Euler((math.radians(tilt_deg), 0, 0), 'XYZ').to_matrix()

    def P(x, y, z):
        return p + rot @ Vector((x, y, z))

    if style == "bench":
        length = 0.48
        width = 0.175
        height = 0.072
        add_beveled_box(bm, P(0, -0.02, height * 0.5), (width, length, height),
                        rot_euler=(math.radians(tilt_deg), 0, 0), bevel_w=0.028, mat_idx=mat_idx)
        for k in range(6):
            ry = -0.17 + k * 0.058
            add_beveled_box(bm, P(0, ry, height + 0.002), (width * 0.80, 0.036, 0.012),
                            rot_euler=(math.radians(tilt_deg), 0, 0), bevel_w=0.005, mat_idx=mat_idx)
        for sx in (-1, 1):
            add_cylinder(bm, P(sx * 0.055, -0.21, 0.002), P(sx * 0.055, 0.17, 0.002), 0.005, 0.005, segs=8, mat_idx=metal_idx)
        return

    if style == "racing":
        sections = [
            (-0.135, 0.055, 0.014, 0.024),
            (-0.095, 0.068, 0.017, 0.020),
            (-0.030, 0.044, 0.016, 0.016),
            (0.055, 0.024, 0.015, 0.016),
            (0.135, 0.016, 0.012, 0.015),
        ]
    elif style == "bmx":
        sections = [
            (-0.115, 0.064, 0.026, 0.026),
            (-0.060, 0.066, 0.028, 0.024),
            (0.010, 0.044, 0.025, 0.022),
            (0.085, 0.028, 0.022, 0.022),
            (0.120, 0.020, 0.018, 0.020),
        ]
    elif style == "mtb":
        sections = [
            (-0.135, 0.066, 0.018, 0.026),
            (-0.085, 0.074, 0.020, 0.022),
            (-0.020, 0.048, 0.018, 0.018),
            (0.065, 0.026, 0.017, 0.018),
            (0.135, 0.018, 0.014, 0.017),
        ]
    else:
        sections = [
            (-0.130, 0.092, 0.026, 0.034),
            (-0.075, 0.106, 0.030, 0.030),
            (-0.005, 0.066, 0.026, 0.025),
            (0.065, 0.034, 0.022, 0.026),
            (0.125, 0.022, 0.018, 0.026),
        ]

    n_ring = 14
    rings = []
    for y_r, hw, th, zc in sections:
        ring = []
        for j in range(n_ring):
            ang = 2 * math.pi * j / n_ring
            x = math.cos(ang) * hw
            sz = math.sin(ang)
            z = zc + (sz * th if sz >= 0 else sz * th * 0.65)
            ring.append(bm.verts.new(P(x, y_r, z)))
        rings.append(ring)

    for i in range(len(rings) - 1):
        for j in range(n_ring):
            jn = (j + 1) % n_ring
            f = bm.faces.new((rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j]))
            f.material_index = mat_idx

    c_back = bm.verts.new(P(0, sections[0][0] - 0.015, sections[0][3]))
    c_front = bm.verts.new(P(0, sections[-1][0] + 0.015, sections[-1][3]))
    for j in range(n_ring):
        jn = (j + 1) % n_ring
        f0 = bm.faces.new((rings[0][jn], rings[0][j], c_back))
        f0.material_index = mat_idx
        f1 = bm.faces.new((rings[-1][j], rings[-1][jn], c_front))
        f1.material_index = mat_idx

    for sx in (-1, 1):
        add_cylinder(bm, P(sx * 0.028, -0.085, 0.002), P(sx * 0.028, 0.065, 0.002), 0.004, 0.004, segs=6, mat_idx=metal_idx)
        if style == "comfort":
            add_coil_spring(bm, P(sx * 0.056, -0.085, -0.028), P(sx * 0.056, -0.085, 0.018),
                            coil_r=0.014, wire_r=0.0032, turns=4.0, mat_idx=metal_idx)


def add_chain_case(bm, bb, ra, r_f, r_r, x0, x1, mat_idx):
    """Full chain case: the convex outline around both sprockets, extruded with a rounded outer edge."""
    ax = math.atan2(ra.z - bb.z, ra.y - bb.y)
    dist = math.hypot(ra.y - bb.y, ra.z - bb.z)
    off = math.acos((r_f - r_r) / dist)

    def outline(inset):
        pts = []
        for k in range(17):   # around the rear sprocket
            a = ax - off + 2 * off * k / 16
            pts.append((ra.y + (r_r - inset) * math.cos(a), ra.z + (r_r - inset) * math.sin(a)))
        for k in range(25):   # around the chainring
            a = ax + off + (2 * math.pi - 2 * off) * k / 24
            pts.append((bb.y + (r_f - inset) * math.cos(a), bb.z + (r_f - inset) * math.sin(a)))
        return pts

    w = x1 - x0
    rings = []
    for x, inset in ((x0, 0.004), (x0 + w * 0.12, 0.0), (x1 - w * 0.28, 0.0), (x1 - w * 0.08, 0.004), (x1, 0.012)):
        rings.append([bm.verts.new((x, y, z)) for y, z in outline(inset)])
    n = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        for k in range(n):
            f = bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]))
            f.material_index = mat_idx
    f = bm.faces.new(rings[-1]); f.material_index = mat_idx
    f = bm.faces.new(list(reversed(rings[0]))); f.material_index = mat_idx


def build_drivetrain(bb_pos, rear_axle, chainring_r, mats, frame_parent, tilt_pivot,
                     chain_guard=False, paint_guard=False, crank_len=0.165, mid_motor=False,
                     stay_x=0.060, cx=0.044):
    bb = Vector(bb_pos)
    ra = Vector(rear_axle)
    crank_pivot = make_empty("CrankPivot", loc=bb, parent=tilt_pivot)

    bm = bmesh.new()
    mat_list = [mats["alloy"], mats["dark_metal"], mats["chrome"], mats["rubber"], mats["paint"], mats["matte_black"]]
    # Crank arms run outside the chainstays (and outside the chain case when there is one)
    arm_x = max(stay_x, cx + 0.010) + (0.020 if chain_guard else 0.014)
    add_torus_yz(bm, (cx, 0, 0), chainring_r - 0.009, 0.005, 0.010, major_segs=32, minor_segs=8, mat_idx=0)
    for s in range(5):
        ang = 2 * math.pi * s / 5
        add_cylinder(bm, (cx, 0, 0), (cx, (chainring_r - 0.010) * math.cos(ang), (chainring_r - 0.010) * math.sin(ang)),
                     0.008, 0.006, segs=6, mat_idx=1)
    add_cylinder(bm, (-arm_x, 0, 0), (arm_x, 0, 0), 0.014, 0.014, segs=12, mat_idx=1)

    r_tip = Vector((arm_x, crank_len, 0))
    l_tip = Vector((-arm_x, -crank_len, 0))
    add_tube(bm, [(arm_x, -0.012, 0), (arm_x, 0.03, 0), r_tip], [0.014, 0.011, 0.010], segs=10, mat_idx=0)
    add_tube(bm, [(-arm_x, 0.012, 0), (-arm_x, -0.03, 0), l_tip], [0.014, 0.011, 0.010], segs=10, mat_idx=0)
    link_mesh_obj("Crankset_Mesh", bm, mat_list, parent=crank_pivot, smooth=True)

    pedals = {}
    for pname, tip, sx in (("PedalR", r_tip, 1), ("PedalL", l_tip, -1)):
        pe = make_empty(pname, loc=tip, parent=crank_pivot)
        pbm = bmesh.new()
        add_cylinder(pbm, (0, 0, 0), (sx * 0.095, 0, 0), 0.006, 0.006, segs=8, mat_idx=2)
        add_beveled_box(pbm, (sx * 0.052, 0, 0), (0.088, 0.072, 0.022), bevel_w=0.004, mat_idx=3)
        add_beveled_box(pbm, (sx * 0.052, 0, 0), (0.092, 0.052, 0.014), bevel_w=0.002, mat_idx=1)
        link_mesh_obj(f"{pname}_Mesh", pbm, mat_list, parent=pe, smooth=True)
        pedals[pname] = pe

    cbm = bmesh.new()
    d = (ra - bb)
    d_yz = Vector((0, d.y, d.z)).normalized()
    perp = Vector((0, -d_yz.z, d_yz.y))
    cog_r = 0.036
    p_top_f = bb + Vector((cx, 0, 0)) + perp * (chainring_r - 0.004)
    p_top_r = ra + Vector((cx, 0, 0)) + perp * (cog_r)
    p_bot_f = bb + Vector((cx, 0, 0)) - perp * (chainring_r - 0.004)
    p_bot_r = ra + Vector((cx, 0, 0)) - perp * (cog_r)
    if not chain_guard:
        add_cylinder(cbm, p_top_f, p_top_r, 0.0055, 0.0055, segs=8, mat_idx=2)
        add_cylinder(cbm, p_bot_f, p_bot_r, 0.0055, 0.0055, segs=8, mat_idx=2)

    if mid_motor:
        add_beveled_box(cbm, bb + Vector((0, 0.012, -0.012)), (0.102, 0.165, 0.112), bevel_w=0.022, mat_idx=5)

    if chain_guard:
        g_idx = 4 if paint_guard else 5
        add_chain_case(cbm, bb, ra, chainring_r + 0.016, cog_r + 0.020, 0.030, stay_x + 0.006, g_idx)

    link_mesh_obj("Chain_Mesh", cbm, mat_list, parent=frame_parent, smooth=True)
    return crank_pivot, pedals["PedalL"], pedals["PedalR"]


def build_headlight(bm, pos, style="retro", housing_idx=0, lens_idx=1, bracket_idx=2, attach_pt=None):
    p = Vector(pos)
    if style == "moto":
        add_cylinder(bm, p + Vector((0, -0.075, 0)), p + Vector((0, 0.025, 0)), 0.056, 0.072, segs=24, mat_idx=housing_idx)
        add_sphere(bm, p + Vector((0, -0.075, 0)), 0.056, scale=(1, 0.7, 1), segs=20, rings=10, mat_idx=housing_idx)
        add_cylinder(bm, p + Vector((0, 0.020, 0)), p + Vector((0, 0.036, 0)), 0.074, 0.074, segs=24, mat_idx=bracket_idx)
        add_sphere(bm, p + Vector((0, 0.030, 0)), 0.066, scale=(1.0, 0.25, 1.0), segs=24, rings=10, mat_idx=lens_idx)
        spot_pos = p + Vector((0, 0.055, 0))
    elif style == "sleek_led":
        add_beveled_box(bm, p, (0.068, 0.044, 0.024), bevel_w=0.006, mat_idx=housing_idx)
        add_beveled_box(bm, p + Vector((0, 0.020, 0)), (0.058, 0.012, 0.014), bevel_w=0.003, mat_idx=lens_idx)
        spot_pos = p + Vector((0, 0.040, 0))
    elif style == "bullet":
        add_cylinder(bm, p + Vector((0, -0.060, 0)), p + Vector((0, 0.025, 0)), 0.026, 0.038, segs=20, mat_idx=housing_idx)
        add_sphere(bm, p + Vector((0, -0.060, 0)), 0.026, scale=(1, 1.3, 1), segs=16, rings=8, mat_idx=housing_idx)
        add_sphere(bm, p + Vector((0, 0.026, 0)), 0.033, scale=(1, 0.35, 1), segs=18, rings=8, mat_idx=lens_idx)
        spot_pos = p + Vector((0, 0.045, 0))
    else:
        add_cylinder(bm, p + Vector((0, -0.042, 0)), p + Vector((0, 0.022, 0)), 0.030, 0.036, segs=18, mat_idx=housing_idx)
        add_sphere(bm, p + Vector((0, 0.022, 0)), 0.031, scale=(1, 0.3, 1), segs=16, rings=8, mat_idx=lens_idx)
        spot_pos = p + Vector((0, 0.042, 0))

    if attach_pt is not None:
        add_cylinder(bm, Vector(attach_pt), p + Vector((0, -0.02, 0.0)), 0.006, 0.006, segs=8, mat_idx=bracket_idx)
    return spot_pos


def build_rear_rack(bm, rear_axle, wheel_r, seat_attach, width=0.145, mat_idx=0, axle_x=0.066):
    ra = Vector(rear_axle)
    sa = Vector(seat_attach)
    top_z = ra.z + wheel_r + 0.055
    y_back = ra.y - wheel_r * 0.72
    y_front = sa.y + 0.01
    pts = [
        (-width * 0.5, y_front, top_z),
        (-width * 0.5, y_back, top_z),
        (width * 0.5, y_back, top_z),
        (width * 0.5, y_front, top_z),
    ]
    add_tube(bm, pts, 0.008, segs=10, mat_idx=mat_idx)
    for t in (0.15, 0.40, 0.65, 0.88):
        yy = y_front + (y_back - y_front) * t
        add_cylinder(bm, (-width * 0.5, yy, top_z), (width * 0.5, yy, top_z), 0.006, 0.006, segs=8, mat_idx=mat_idx)
    for sx in (-1, 1):
        add_cylinder(bm, (sx * axle_x, ra.y, ra.z), (sx * width * 0.5, y_back + 0.04, top_z), 0.0065, 0.0065, segs=8, mat_idx=mat_idx)
        add_cylinder(bm, (sx * axle_x, ra.y, ra.z), (sx * width * 0.5, (y_front + y_back) * 0.5, top_z), 0.006, 0.006, segs=8, mat_idx=mat_idx)
        add_cylinder(bm, (sx * 0.020, sa.y, sa.z), (sx * width * 0.5, y_front, top_z), 0.0065, 0.0065, segs=8, mat_idx=mat_idx)
    return (0, y_back, top_z)


def build_wire_basket(bm, center, w=0.33, d=0.25, h=0.22, mat_idx=0, wicker=False):
    c = Vector(center)
    def ring_pts(z_rel, taper):
        hw, hd = w * 0.5 * taper, d * 0.5 * taper
        return [
            c + Vector((-hw, -hd, z_rel)),
            c + Vector((hw, -hd, z_rel)),
            c + Vector((hw, hd, z_rel)),
            c + Vector((-hw, hd, z_rel)),
            c + Vector((-hw, -hd, z_rel)),
        ]

    n_rings = 7 if wicker else 5
    wire_r = 0.0065 if wicker else 0.0042
    for i in range(n_rings):
        t = i / (n_rings - 1)
        z_r = -h * 0.5 + h * t
        taper = 0.84 + 0.16 * t
        r = wire_r * (1.55 if i == n_rings - 1 else 1.0)
        add_tube(bm, ring_pts(z_r, taper), r, segs=8, caps=False, mat_idx=mat_idx)

    n_x, n_y = 7, 5
    for i in range(n_x):
        u = -1 + 2 * i / (n_x - 1)
        for sy in (-1, 1):
            p0 = c + Vector((u * w * 0.5 * 0.84, sy * d * 0.5 * 0.84, -h * 0.5))
            p1 = c + Vector((u * w * 0.5, sy * d * 0.5, h * 0.5))
            add_cylinder(bm, p0, p1, wire_r * 0.88, wire_r * 0.88, segs=6, mat_idx=mat_idx)
    for j in range(1, n_y - 1):
        u = -1 + 2 * j / (n_y - 1)
        for sx in (-1, 1):
            p0 = c + Vector((sx * w * 0.5 * 0.84, u * d * 0.5 * 0.84, -h * 0.5))
            p1 = c + Vector((sx * w * 0.5, u * d * 0.5, h * 0.5))
            add_cylinder(bm, p0, p1, wire_r * 0.88, wire_r * 0.88, segs=6, mat_idx=mat_idx)
    add_beveled_box(bm, c + Vector((0, 0, -h * 0.5)), (w * 0.84, d * 0.84, 0.009), bevel_w=0.003, mat_idx=mat_idx)


def build_kickstand(tilt_pivot, rear_axle, mat, rear_twin=False):
    """Own node "Kickstand" so the game can fold it up while riding (rotate about local X)."""
    ra = Vector(rear_axle)
    bm = bmesh.new()
    if rear_twin:
        pivot = ra
        for sx in (-1, 1):
            add_cylinder(bm, (sx * 0.074, 0, 0), (sx * 0.130, -0.10, 0.014 - ra.z), 0.008, 0.0075, segs=8)
            add_cylinder(bm, (sx * 0.066, 0, 0), (sx * 0.080, 0, 0), 0.014, 0.014, segs=12)
        add_cylinder(bm, (-0.130, -0.10, 0.014 - ra.z), (0.130, -0.10, 0.014 - ra.z), 0.0075, 0.0075, segs=8)
    else:
        pivot = ra + Vector((-0.072, 0.085, -0.022))
        foot = Vector((-0.085, -0.030, 0.012 - pivot.z))
        add_cylinder(bm, (0.012, 0, 0), (-0.012, 0, 0), 0.014, 0.014, segs=12)
        add_cylinder(bm, (0, 0, 0), foot, 0.0075, 0.0065, segs=8)
        add_sphere(bm, foot, 0.011)
    ks = make_empty("Kickstand", loc=pivot, parent=tilt_pivot)
    link_mesh_obj("Kickstand_Mesh", bm, mat, parent=ks, smooth=True)


def build_ring_lock(bm, seat_attach, rear_axle, wheel_r, mat_idx=0):
    p = Vector(seat_attach).lerp(Vector(rear_axle), 0.30)
    add_beveled_box(bm, p + Vector((0, 0, 0.015)), (0.105, 0.026, 0.028), bevel_w=0.005, mat_idx=mat_idx)
    for sx in (-1, 1):
        add_beveled_box(bm, p + Vector((sx * 0.048, -0.012, -0.022)), (0.018, 0.024, 0.062), bevel_w=0.004, mat_idx=mat_idx)


def build_standard_fork(bm, head_bot, front_axle, crown_w=0.090, axle_w=0.098, r_top=0.017, r_bot=0.011,
                        rake=0.038, mat_idx=0, crown_idx=0, dual_crown=False, head_top=None):
    hb = Vector(head_bot)
    fa = Vector(front_axle)
    add_beveled_box(bm, hb, (crown_w + 0.025, 0.038, 0.028), bevel_w=0.006, mat_idx=crown_idx)
    if dual_crown and head_top is not None:
        ht = Vector(head_top)
        tilt = Vector((0, 1, 0)).angle(Vector((0, (ht - hb).z, -(ht - hb).y)))
        add_beveled_box(bm, ht + Vector((0, 0.018, 0.006)), (crown_w + 0.040, 0.084, 0.024), rot_euler=(tilt, 0, 0), bevel_w=0.006, mat_idx=crown_idx)
        add_beveled_box(bm, hb + Vector((0, 0.018, 0.006)), (crown_w + 0.040, 0.084, 0.028), rot_euler=(tilt, 0, 0), bevel_w=0.006, mat_idx=crown_idx)
        for sx in (-1, 1):
            ax = (ht - hb).normalized()
            p_mid = fa + ax * (hb - fa).dot(ax) + Vector((sx * crown_w * 0.5, 0, 0))
            p_top = p_mid + ax * ((ht - hb).length + 0.025)
            p_bot = fa + Vector((sx * axle_w * 0.5, 0, 0))
            add_cylinder(bm, p_top, p_mid, r_top * 0.92, r_top * 0.92, segs=12, mat_idx=crown_idx)
            add_cylinder(bm, p_mid, p_bot, r_top, r_bot, segs=12, mat_idx=mat_idx)
        return

    for sx in (-1, 1):
        p0 = hb + Vector((sx * crown_w * 0.5, 0, 0))
        p2 = fa + Vector((sx * axle_w * 0.5, 0, 0))
        p1 = p0.lerp(p2, 0.62) + Vector((sx * 0.004, -rake * 0.55, 0))
        pts = catmull_rom([p0, p1, p2], samples_per_seg=6)
        add_tube(bm, pts, [r_top, (r_top + r_bot) * 0.5, r_bot], segs=12, mat_idx=mat_idx)


def build_handlebars(bm, head_top, head_dir, style, bar_idx=0, grip_idx=1, brake_idx=2, bell_idx=3):
    ht = Vector(head_top)
    hd = Vector(head_dir).normalized()

    if style == "mamachari":
        stem_top = ht + hd * 0.13
        stem_fwd = stem_top + Vector((0, 0.055, 0.015))
        add_tube(bm, [ht - hd * 0.02, stem_top, stem_fwd], [0.014, 0.013, 0.015], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.12, 0.015, 0.032)),
                stem_fwd + Vector((sx * 0.23, -0.055, 0.050)),
                stem_fwd + Vector((sx * 0.27, -0.155, 0.044)),
            ], 6)
            add_tube(bm, pts, 0.012, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-6:], 0.0165, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-6:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.085, 0.015, 0.040)), 0.022, scale=(1, 1, 0.72), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.26, -0.13, 0.045)), stem_fwd + Vector((0.26, -0.13, 0.045)))

    elif style == "crossbike":
        stem_top = ht + hd * 0.065
        stem_fwd = stem_top + Vector((0, 0.085, 0.024))
        add_tube(bm, [ht - hd * 0.01, stem_top, stem_fwd], [0.016, 0.016, 0.018], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.14, -0.008, 0.014)),
                stem_fwd + Vector((sx * 0.29, -0.032, 0.020)),
            ], 6)
            add_tube(bm, pts, [0.0145, 0.012, 0.0115], segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-5:], 0.0165, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-5:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.08, 0.005, 0.028)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.27, -0.028, 0.020)), stem_fwd + Vector((0.27, -0.028, 0.020)))

    elif style == "urban_sweep":
        stem_top = ht + hd * 0.095
        stem_fwd = stem_top + Vector((0, 0.078, 0.010))
        add_tube(bm, [ht - hd * 0.02, stem_top, stem_fwd], [0.014, 0.013, 0.015], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.13, 0.0, 0.022)),
                stem_fwd + Vector((sx * 0.27, -0.068, 0.032)),
            ], 6)
            add_tube(bm, pts, 0.0115, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-5:], 0.016, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-5:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.085, 0.005, 0.032)), 0.019, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.25, -0.060, 0.030)), stem_fwd + Vector((0.25, -0.060, 0.030)))

    elif style == "drop":
        stem_top = ht + hd * 0.055
        stem_fwd = stem_top + Vector((0, 0.105, 0.012))
        add_tube(bm, [ht - hd * 0.01, stem_top, stem_fwd], [0.015, 0.015, 0.017], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.18, 0.0, 0.0)),
                stem_fwd + Vector((sx * 0.215, 0.090, -0.010)),
                stem_fwd + Vector((sx * 0.215, 0.115, -0.075)),
                stem_fwd + Vector((sx * 0.210, 0.040, -0.125)),
                stem_fwd + Vector((sx * 0.205, -0.025, -0.125)),
            ], 6)
            add_tube(bm, pts, 0.012, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[7:], 0.0145, segs=12, mat_idx=grip_idx)
            hood = stem_fwd + Vector((sx * 0.215, 0.105, 0.015))
            add_beveled_box(bm, hood, (0.028, 0.055, 0.048), bevel_w=0.008, mat_idx=grip_idx)
            add_cylinder(bm, hood + Vector((0, 0.025, -0.01)), hood + Vector((0, 0.032, -0.088)), 0.005, 0.004, segs=6, mat_idx=brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.07, 0.0, 0.020)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.215, 0.085, 0.0)), stem_fwd + Vector((0.215, 0.085, 0.0)))

    elif style == "mtb":
        stem_top = ht + hd * 0.048
        stem_fwd = stem_top + Vector((0, 0.055, 0.015))
        add_tube(bm, [ht - hd * 0.01, stem_top, stem_fwd], [0.017, 0.017, 0.019], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.12, -0.01, 0.025)),
                stem_fwd + Vector((sx * 0.34, -0.05, 0.042)),
            ], 6)
            add_tube(bm, pts, [0.016, 0.013, 0.012], segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-5:], 0.017, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-5:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.075, -0.006, 0.034)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.31, -0.045, 0.04)), stem_fwd + Vector((0.31, -0.045, 0.04)))

    elif style == "bmx":
        stem_top = ht + hd * 0.045
        stem_fwd = stem_top + Vector((0, 0.042, 0.01))
        add_cylinder(bm, ht - hd * 0.02, stem_top + hd * 0.012, 0.0165, 0.0165, segs=14, mat_idx=brake_idx)
        add_beveled_box(bm, stem_top.lerp(stem_fwd, 0.5), (0.050, 0.078, 0.042), bevel_w=0.007, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.09, 0.0, 0.0)),
                stem_fwd + Vector((sx * 0.16, -0.01, 0.21)),
                stem_fwd + Vector((sx * 0.31, -0.035, 0.22)),
            ], 6)
            add_tube(bm, pts, 0.0125, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-5:], 0.017, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-5:], brake_idx)
        add_cylinder(bm, stem_fwd + Vector((-0.148, -0.008, 0.155)),
                     stem_fwd + Vector((0.148, -0.008, 0.155)), 0.010, 0.010, segs=10, mat_idx=bar_idx)
        add_sphere(bm, stem_fwd + Vector((0.06, 0.0, 0.022)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.28, -0.03, 0.22)), stem_fwd + Vector((0.28, -0.03, 0.22)))

    elif style == "cruiser":
        stem_top = ht + hd * 0.11
        stem_fwd = stem_top + Vector((0, 0.045, 0.01))
        add_tube(bm, [ht - hd * 0.02, stem_top, stem_fwd], [0.015, 0.014, 0.016], segs=12, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd,
                stem_fwd + Vector((sx * 0.16, 0.03, 0.085)),
                stem_fwd + Vector((sx * 0.31, -0.04, 0.105)),
                stem_fwd + Vector((sx * 0.35, -0.19, 0.080)),
            ], 6)
            add_tube(bm, pts, 0.013, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-6:], 0.0175, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-6:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.10, 0.02, 0.072)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        return (stem_fwd + Vector((-0.34, -0.16, 0.085)), stem_fwd + Vector((0.34, -0.16, 0.085)))

    else:  # scrambler
        stem_top = ht + hd * 0.03
        stem_fwd = stem_top + Vector((0, 0.015, 0.022))
        add_beveled_box(bm, stem_fwd, (0.088, 0.042, 0.034), bevel_w=0.006, mat_idx=bar_idx)
        for sx in (-1, 1):
            pts = catmull_rom([
                stem_fwd + Vector((sx * 0.03, 0, 0)),
                stem_fwd + Vector((sx * 0.12, -0.01, 0.13)),
                stem_fwd + Vector((sx * 0.24, -0.04, 0.15)),
                stem_fwd + Vector((sx * 0.34, -0.10, 0.14)),
            ], 6)
            add_tube(bm, pts, 0.0135, segs=12, mat_idx=bar_idx)
            add_tube(bm, pts[-5:], 0.0185, segs=12, mat_idx=grip_idx)
            add_lever(bm, pts[-5:], brake_idx)
        add_sphere(bm, stem_fwd + Vector((0.0, -0.012, 0.145)), 0.018, scale=(1, 1, 0.75), mat_idx=bell_idx)
        add_cylinder(bm, stem_fwd + Vector((-0.14, -0.015, 0.125)),
                     stem_fwd + Vector((0.14, -0.015, 0.125)), 0.009, 0.009, segs=10, mat_idx=bar_idx)
        return (stem_fwd + Vector((-0.31, -0.085, 0.14)), stem_fwd + Vector((0.31, -0.085, 0.14)))


def add_rear_triangle(bm, bb, seat_attach, rear_axle, tire_w, r_cs=0.013, r_ss=0.011, mat_idx=0):
    bb, sa, ra = Vector(bb), Vector(seat_attach), Vector(rear_axle)
    clear_x = max(0.046, tire_w * 0.5 + 0.030)
    for sx in (-1, 1):
        cs_pts = catmull_rom([
            bb + Vector((sx * 0.022, 0, 0)),
            bb.lerp(ra, 0.35) + Vector((sx * clear_x, 0, -0.008)),
            ra + Vector((sx * 0.056, 0, 0)),
        ], 6)
        add_tube(bm, cs_pts, [r_cs, r_cs * 0.9, r_cs * 0.78], segs=10, mat_idx=mat_idx)
        ss_pts = catmull_rom([
            sa + Vector((sx * 0.016, 0, 0)),
            sa.lerp(ra, 0.42) + Vector((sx * (clear_x * 0.95), 0, 0.015)),
            ra + Vector((sx * 0.056, 0, 0.006)),
        ], 6)
        add_tube(bm, ss_pts, [r_ss, r_ss * 0.9, r_ss * 0.8], segs=10, mat_idx=mat_idx)
        add_beveled_box(bm, ra + Vector((sx * 0.056, 0, 0)), (0.012, 0.038, 0.036), bevel_w=0.003, mat_idx=mat_idx)
    return clear_x + r_cs


def add_reflector(bm, pos, mat_idx=0, base_idx=1):
    p = Vector(pos)
    add_beveled_box(bm, p + Vector((0, 0.006, 0)), (0.044, 0.014, 0.028), bevel_w=0.004, mat_idx=base_idx)
    add_beveled_box(bm, p + Vector((0, -0.004, 0)), (0.038, 0.012, 0.022), bevel_w=0.003, mat_idx=mat_idx)


def finalize_steer_assembly(tilt_pivot, head_top, head_angle_rad, sbm, s_mats, mats,
                            fa_world, R_f, tire_w, tire_h, rim_d, gL_rel, gR_rel, spot_rel,
                            wheel_kwargs):
    """
    Creates a TRUE-AXIS tilted `SteerPivot` (local +Z aligned along the head tube!),
    bakes steering meshes into its local space, separates `HeadlightLens` for runtime L-key toggle,
    and attaches `FrontWheel`, `GripL`, `GripR`, and `HeadlightSpot`.
    """
    steer_tilt = (math.pi * 0.5) - head_angle_rad  # positive X rotation tilts +Z back to head_dir
    steer = make_empty("SteerPivot", loc=head_top, rot=(steer_tilt, 0.0, 0.0), parent=tilt_pivot)
    inv_rot = Euler((-steer_tilt, 0.0, 0.0), 'XYZ').to_matrix().to_4x4()

    lens_mats = {mats["headlight"], mats["headlight_yellow"]}
    extract_submesh_by_mat(sbm, s_mats, lens_mats, "HeadlightLens", steer,
                           remainder_name="Steer_Mesh", xform_matrix=inv_rot)

    fa_local = inv_rot @ (fa_world - head_top)
    front_wheel = build_wheel("FrontWheel", fa_local, R_f, tire_w, tire_h, rim_d, mats, steer,
                              rest_rot=(-steer_tilt, 0.0, 0.0), **wheel_kwargs)

    make_empty("GripL", loc=(inv_rot @ Vector(gL_rel)), parent=steer)
    make_empty("GripR", loc=(inv_rot @ Vector(gR_rel)), parent=steer)
    if spot_rel is not None:
        make_empty("HeadlightSpot", loc=(inv_rot @ Vector(spot_rel)), rot=(-steer_tilt, 0.0, 0.0), parent=steer)

    return steer, front_wheel


def finalize_frame(frame_empty, bm, f_mats, mats):
    """Splits `FramePaint` (single paint material for Cyclaw Wardrobe recoloring) from `FrameDetails`."""
    extract_submesh_by_mat(bm, f_mats, {mats["paint"]}, "FramePaint", frame_empty,
                           remainder_name="FrameDetails")


# ---------------------------------------------------------------------------
# THE 10 BICYCLE BUILDERS (return dict of rig handles & metadata)
# ---------------------------------------------------------------------------

def create_bike_01_mamachari():
    paint_hex = "#3FB08B"
    mats = common_materials(paint_hex, "#EFE6D5", saddle_hex="#7A4820", grip_hex="#7A4820",
                            rim_hex="#E2E8F0", rim_metal=0.92, rim_rough=0.14)
    root = make_empty("Bike_01_Mamachari_Deluxe")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.335
    tire_w, tire_h = 0.044, 0.042
    ra = Vector((0, -0.56, R_r))
    fa = Vector((0, 0.56, R_f))
    bb = Vector((0, -0.10, 0.285))

    ha = math.radians(70)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.045, rake=0.045)
    head_top = head_bot + hdir * 0.18

    sa = math.radians(72)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.44
    saddle_pos = seat_top + sdir * 0.14

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["dark_metal"], mats["accent"], mats["reflector"], mats["wicker"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.021, 0.021, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.018, 0.018, segs=16, mat_idx=0)
    add_cylinder(bm, seat_top, saddle_pos, 0.013, 0.013, segs=14, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.036, 0, 0)), bb + Vector((0.036, 0, 0)), 0.024, 0.024, segs=16, mat_idx=0)
    add_tube(bm, keep_off_wheel(catmull_rom([head_bot + hdir * 0.03, Vector((0, 0.21, 0.46)), Vector((0, 0.06, 0.30)), bb + Vector((0, 0, 0.01))], 8), fa, R_f + 0.063), 0.020, segs=16, mat_idx=0)
    add_tube(bm, catmull_rom([head_top - hdir * 0.035, Vector((0, 0.22, 0.59)), Vector((0, 0.04, 0.44)), bb + sdir * 0.20], 8), 0.014, segs=14, mat_idx=0)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.03, ra, tire_w, r_cs=0.013, r_ss=0.011, mat_idx=0)
    build_fender(bm, ra, R_r, tire_w + 0.016, -22, 182, mat_idx=4, stay_mat_idx=1, stay_degs=(168,))
    rack_back = build_rear_rack(bm, ra, R_r, seat_top - sdir * 0.03, width=0.165, mat_idx=1)
    add_reflector(bm, (0, rack_back[1] - 0.01, rack_back[2]), mat_idx=5, base_idx=3)
    add_cylinder(bm, ra + Vector((-0.050, 0, 0)), ra + Vector((-0.032, 0, 0)), 0.046, 0.046, segs=24, mat_idx=3)
    build_saddle(bm, saddle_pos, style="comfort", mat_idx=2, metal_idx=1)
    build_kickstand(tilt, ra, f_mats[1], rear_twin=True)
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["dark_metal"], mats["wicker"], mats["headlight"], mats["accent"], mats["brass"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=.108, axle_w=0.100, r_top=0.016, r_bot=0.011, rake=0.045, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.016, 64, 212, mat_idx=6, stay_mat_idx=1, stay_degs=(198,), mounts=((hb_l, 118),))
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 3)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "mamachari", bar_idx=1, grip_idx=2, brake_idx=3, bell_idx=7)
    bk_c = Vector((0, 0.21, -0.02))
    build_wire_basket(sbm, bk_c, w=0.35, d=0.25, h=0.22, mat_idx=4, wicker=True)
    add_cylinder(sbm, (0, 0.02, 0.01), bk_c + Vector((0, -0.10, 0.04)), 0.008, 0.008, segs=8, mat_idx=1)
    add_cylinder(sbm, hb_l + Vector((0, 0.02, 0.01)), bk_c + Vector((0, -0.04, -0.11)), 0.007, 0.007, segs=8, mat_idx=1)
    spot = build_headlight(sbm, bk_c + Vector((0, 0.09, -0.15)), style="retro", housing_idx=1, lens_idx=5, bracket_idx=1, attach_pt=bk_c + Vector((0, 0.0, -0.11)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.022, gL, gR, spot, dict(spokes=24))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.022, mats, tilt, spokes=24, is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.088, mats, frame, tilt, chain_guard=True, paint_guard=True, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.05)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=70.0, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.05, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_02_road_racer():
    paint_hex = "#C81E1E"
    mats = common_materials(paint_hex, "#F8FAFC", saddle_hex="#1A1E26", grip_hex="#1A1E26",
                            rim_hex="#1E222A", rim_metal=0.28, rim_rough=0.28, frame_rough=0.14, frame_metal=0.20)
    root = make_empty("Bike_02_Road_Racer")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.345
    tire_w, tire_h = 0.028, 0.028
    ra = Vector((0, -0.52, R_r))
    fa = Vector((0, 0.52, R_f))
    bb = Vector((0, -0.09, 0.275))

    ha = math.radians(73)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    fa = front_axle_clear(fa, bb, R_f, ha, 0.03, 0.045, 0.044)
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.030, rake=0.045)
    head_top = head_bot + hdir * 0.145

    sa = math.radians(73.5)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.51
    saddle_pos = seat_top + sdir * 0.18

    f_mats = [mats["paint"], mats["matte_carbon"], mats["saddle"], mats["dark_metal"], mats["accent"], mats["reflector"], mats["bottle"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.022, 0.021, segs=16, mat_idx=0)
    add_tube(bm, [bb, seat_top], [0.020, 0.017], segs=14, squash_x=0.72, squash_z=1.3, mat_idx=0)
    add_tube(bm, [seat_top, saddle_pos], [0.013, 0.012], segs=12, squash_x=0.72, squash_z=1.25, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.036, 0, 0)), bb + Vector((0.036, 0, 0)), 0.026, 0.026, segs=16, mat_idx=1)
    add_tube(bm, [seat_top - sdir * 0.025, head_top - hdir * 0.022], [0.016, 0.021], segs=14, squash_x=0.78, squash_z=1.18, mat_idx=0)
    add_tube(bm, [bb + Vector((0, 0.01, 0.01)), head_bot + hdir * 0.015], [0.026, 0.024], segs=14, squash_x=0.72, squash_z=1.35, mat_idx=0)
    add_tube(bm, [bb.lerp(head_bot, 0.42), bb.lerp(head_bot, 0.68)], [0.0268, 0.0260], segs=14, squash_x=0.74, squash_z=1.37, mat_idx=4)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.11, ra, tire_w, r_cs=0.013, r_ss=0.009, mat_idx=1)
    dt_dir = (head_bot - bb).normalized()
    dt_perp = Vector((0, -dt_dir.z, dt_dir.y))
    bot_c = bb.lerp(head_bot, 0.40) + dt_perp * 0.052
    add_cylinder(bm, bot_c - dt_dir * 0.080, bot_c + dt_dir * 0.075, 0.032, 0.031, segs=16, mat_idx=6)
    add_cylinder(bm, bot_c + dt_dir * 0.075, bot_c + dt_dir * 0.105, 0.026, 0.012, segs=14, mat_idx=0)
    add_cylinder(bm, bb.lerp(head_bot, 0.25) + dt_perp * 0.022, bb.lerp(head_bot, 0.52) + dt_perp * 0.022, 0.006, 0.006, segs=8, mat_idx=3)
    add_reflector(bm, seat_top + sdir * 0.08 - Vector((0, 0.022, 0)), mat_idx=5, base_idx=3)
    add_beveled_box(bm, ra + Vector((-0.046, 0.052, 0.062)), (0.030, 0.036, 0.052), rot_euler=(-0.5, 0, 0), bevel_w=0.006, mat_idx=3)
    build_saddle(bm, saddle_pos, style="racing", mat_idx=2, metal_idx=3)
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["matte_carbon"], mats["grip"], mats["dark_metal"], mats["headlight"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.072, axle_w=0.085, r_top=0.019, r_bot=0.011, rake=0.045, mat_idx=1, crown_idx=0)
    add_beveled_box(sbm, fa_l + Vector((-0.036, -0.050, 0.070)), (0.030, 0.036, 0.052), rot_euler=(0.35, 0, 0), bevel_w=0.006, mat_idx=3)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "drop", bar_idx=1, grip_idx=2, brake_idx=3, bell_idx=3)
    spot = build_headlight(sbm, hdir * 0.055 + Vector((0, 0.150, -0.022)), style="sleek_led", housing_idx=3, lens_idx=4, bracket_idx=3, attach_pt=hdir * 0.055 + Vector((0, 0.105, 0.012)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.054, gL, gR, spot,
                                             dict(spokes=16, disc_brake=True, aero_spokes=True))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.054, mats, tilt, spokes=16, disc_brake=True, is_rear=True, cog_x=0.044, aero_spokes=True)
    crank, pL, pR = build_drivetrain(bb, ra, 0.102, mats, frame, tilt, chain_guard=False, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.04)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=73.0, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.04, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_03_mountain_trail():
    paint_hex = "#365314"
    mats = common_materials(paint_hex, "#84CC16", saddle_hex="#1C2028", grip_hex="#1C2028",
                            rim_hex="#1E232B", rim_metal=0.45, rim_rough=0.30, frame_rough=0.26, frame_metal=0.20)
    root = make_empty("Bike_03_Mountain_Trail")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.355
    tire_w, tire_h = 0.068, 0.058
    ra = Vector((0, -0.59, R_r))
    fa = Vector((0, 0.61, R_f))
    bb = Vector((0, -0.10, 0.32))

    ha = math.radians(66.5)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.115, rake=0.044)
    head_top = head_bot + hdir * 0.130

    sa = math.radians(74)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.44
    saddle_pos = seat_top + sdir * 0.16

    f_mats = [mats["paint"], mats["dark_metal"], mats["saddle"], mats["accent"], mats["spring_red"], mats["gold_anod"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.025, 0.024, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.020, 0.019, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top, saddle_pos, 0.014, 0.014, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.040, 0, 0)), bb + Vector((0.040, 0, 0)), 0.028, 0.028, segs=16, mat_idx=1)
    dt_pts = catmull_rom([bb + Vector((0, 0.015, 0.01)), bb.lerp(head_bot, 0.46) + Vector((0, 0.025, -0.025)), head_bot + hdir * 0.015], 6)
    dt_pts = keep_off_wheel(dt_pts, fa, R_f + 0.040)
    add_tube(bm, dt_pts, [0.028, 0.026, 0.027], segs=14, mat_idx=0)
    tt_pts = catmull_rom([seat_top - sdir * 0.05, seat_top.lerp(head_top, 0.5) + Vector((0, 0, 0.015)), head_top - hdir * 0.025], 6)
    add_tube(bm, tt_pts, [0.022, 0.020, 0.023], segs=14, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.012, seat_top.lerp(head_top, 0.25) + Vector((0, 0, 0.012)), 0.012, 0.012, segs=10, mat_idx=3)
    pivot_lo = bb + Vector((0, 0.01, 0.065))
    rocker_hi = seat_top - sdir * 0.09 + Vector((0, -0.055, 0.015))
    shock_front = dt_pts[len(dt_pts) // 2 - 1] + Vector((0, -0.01, 0.028))
    add_beveled_box(bm, shock_front, (0.040, 0.036, 0.036), bevel_w=0.005, mat_idx=1)
    add_cylinder(bm, shock_front, rocker_hi, 0.011, 0.011, segs=12, mat_idx=1)
    add_coil_spring(bm, shock_front.lerp(rocker_hi, 0.16), shock_front.lerp(rocker_hi, 0.78), coil_r=0.022, wire_r=0.0055, turns=6.0, mat_idx=4)
    for sx in (-1, 1):
        add_cylinder(bm, seat_top - sdir * 0.11 + Vector((sx * 0.028, 0, 0)), rocker_hi + Vector((sx * 0.030, 0, 0)), 0.011, 0.010, segs=8, mat_idx=3)
    stay_x = add_rear_triangle(bm, pivot_lo, rocker_hi, ra, tire_w, r_cs=0.016, r_ss=0.013, mat_idx=1)
    build_fender(bm, ra, R_r, tire_w * 0.9, 26, 132, mat_idx=1, stay_mat_idx=1, stay_degs=(), mounts=((seat_top + sdir * 0.045, 62),))
    for q in (pivot_lo, rocker_hi):
        add_cylinder(bm, q + Vector((-0.050, 0, 0)), q + Vector((0.050, 0, 0)), 0.012, 0.012, segs=12, mat_idx=3)
    add_cylinder(bm, shock_front + Vector((0, 0.0, 0.0)), dt_pts[len(dt_pts) // 2 - 1], 0.014, 0.018, segs=12, mat_idx=0)
    add_reflector(bm, seat_top + sdir * 0.05 - Vector((0, 0.022, 0)), mat_idx=6, base_idx=1)
    add_beveled_box(bm, ra + Vector((-0.046, 0.052, 0.062)), (0.030, 0.036, 0.052), rot_euler=(-0.5, 0, 0), bevel_w=0.006, mat_idx=1)
    build_saddle(bm, saddle_pos, style="mtb", mat_idx=2, metal_idx=1)
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["dark_metal"], mats["gold_anod"], mats["grip"], mats["accent"], mats["headlight"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    crown_w = 0.115
    add_beveled_box(sbm, hb_l + Vector((0, 0.020, 0.006)), (crown_w + 0.040, 0.088, 0.034), rot_euler=(math.radians(23.5), 0, 0), bevel_w=0.008, mat_idx=0)
    for sx in (-1, 1):
        p_ax = fa_l + Vector((sx * crown_w * 0.5, 0, 0))
        p_crown = p_ax + hdir * (hb_l - fa_l).dot(hdir)
        p_mid = p_crown.lerp(p_ax, 0.34)
        add_cylinder(sbm, p_crown, p_mid, 0.017, 0.017, segs=14, mat_idx=1)
        add_cylinder(sbm, p_mid + (p_crown - p_ax).normalized() * 0.015, p_ax, 0.023, 0.021, segs=14, mat_idx=0)
        add_cylinder(sbm, p_mid, p_mid + (p_crown - p_ax).normalized() * 0.020, 0.025, 0.025, segs=14, mat_idx=3)
    arch_mid = fa_l + hdir * ((hb_l - fa_l).dot(hdir) * 0.66)
    add_tube(sbm, [arch_mid + Vector((-crown_w * 0.5, 0, 0)), arch_mid + Vector((0, 0.020, 0.055)), arch_mid + Vector((crown_w * 0.5, 0, 0))], 0.013, segs=10, mat_idx=0)
    build_fender(sbm, fa_l, R_f, tire_w * 0.9, 72, 152, mat_idx=0, stay_mat_idx=0, stay_degs=(), mounts=((hb_l, 112),))
    add_beveled_box(sbm, fa_l + Vector((-0.036, -0.050, 0.070)), (0.030, 0.036, 0.052), rot_euler=(0.35, 0, 0), bevel_w=0.006, mat_idx=0)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "mtb", bar_idx=0, grip_idx=2, brake_idx=3, bell_idx=3)
    spot = build_headlight(sbm, hdir * 0.048 + Vector((0, 0.105, -0.004)), style="sleek_led", housing_idx=0, lens_idx=4, bracket_idx=0, attach_pt=hdir * 0.048 + Vector((0, 0.055, 0.015)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.026, gL, gR, spot,
                                             dict(spokes=24, knobby=True, disc_brake=True))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.026, mats, tilt, spokes=24, knobby=True, disc_brake=True, is_rear=True, cog_x=0.046)
    crank, pL, pR = build_drivetrain(bb, ra, 0.078, mats, frame, tilt, chain_guard=False, stay_x=stay_x, cx=0.046)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.04)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=66.5, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.04, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_04_bmx_street():
    paint_hex = "#1D4ED8"
    mats = common_materials(paint_hex, "#EAB308", saddle_hex="#181C24", grip_hex="#EAB308",
                            rim_hex="#E2E8F0", rim_metal=0.92, rim_rough=0.14)
    root = make_empty("Bike_04_BMX_Street")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.255
    tire_w, tire_h = 0.062, 0.052
    ra = Vector((0, -0.44, R_r))
    fa = Vector((0, 0.46, R_f))
    bb = Vector((0, -0.07, 0.255))

    ha = math.radians(74.5)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    fa = front_axle_clear(fa, bb, R_f, ha, 0.038, 0.03, 0.03)
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.038, rake=0.030)
    head_top = head_bot + hdir * 0.125

    sa = math.radians(71)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.29
    saddle_pos = seat_top + sdir * 0.085

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["dark_metal"], mats["accent"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.022, 0.022, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.018, 0.018, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top, saddle_pos, 0.014, 0.014, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.038, 0, 0)), bb + Vector((0.038, 0, 0)), 0.026, 0.026, segs=16, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.02, head_top - hdir * 0.02, 0.018, 0.018, segs=14, mat_idx=0)
    add_cylinder(bm, bb, head_bot + hdir * 0.02, 0.021, 0.021, segs=14, mat_idx=0)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.025, ra, tire_w, r_cs=0.014, r_ss=0.013, mat_idx=0)
    add_reflector(bm, seat_top - Vector((0, 0.025, 0)), mat_idx=5, base_idx=3)
    up = (seat_top - sdir * 0.025 - ra).normalized()
    add_caliper(bm, ra + up * (R_r + 0.050), tire_w + 0.030, 3)
    build_saddle(bm, saddle_pos, style="bmx", mat_idx=2, metal_idx=1, tilt_deg=-10.0)
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["dark_metal"], mats["headlight"], mats["accent"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.095, axle_w=0.105, r_top=0.018, r_bot=0.013, rake=0.030, mat_idx=1, crown_idx=1)
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 3)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "bmx", bar_idx=1, grip_idx=2, brake_idx=3, bell_idx=3)
    add_beveled_box(sbm, hdir * 0.045 + Vector((0, 0.058, 0.135)), (0.170, 0.008, 0.130), rot_euler=(-0.05, 0, 0), bevel_w=0.003, mat_idx=5)
    spot = build_headlight(sbm, hdir * 0.045 + Vector((0, 0.095, 0.006)), style="sleek_led", housing_idx=3, lens_idx=4, bracket_idx=3, attach_pt=hdir * 0.045 + Vector((0, 0.045, 0.010)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.024, gL, gR, spot,
                                             dict(spokes=24, pegs=True))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.024, mats, tilt, spokes=24, pegs=True, is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.062, mats, frame, tilt, chain_guard=False, crank_len=0.145, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.04)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=74.5, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.04, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_05_student_crossbike():
    paint_hex = "#1E3A5F"
    mats = common_materials(paint_hex, "#38BDF8", saddle_hex="#1E232B", grip_hex="#1E232B",
                            rim_hex="#272D37", rim_metal=0.55, rim_rough=0.25, frame_rough=0.24, frame_metal=0.22, frame_coat=0.45)
    root = make_empty("Bike_05_Student_Crossbike")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.345
    tire_w, tire_h = 0.036, 0.034
    ra = Vector((0, -0.525, R_r))
    fa = Vector((0, 0.55, R_f))
    bb = Vector((0, -0.09, 0.285))

    ha = math.radians(72)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    fa = front_axle_clear(fa, bb, R_f, ha, 0.040, 0.044, 0.062)
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.040, rake=0.044)
    head_top = head_bot + hdir * 0.155

    sa = math.radians(73)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.48
    saddle_pos = seat_top + sdir * 0.16

    f_mats = [mats["paint"], mats["dark_metal"], mats["saddle"], mats["accent"], mats["chrome"], mats["reflector"], mats["matte_black"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.022, 0.022, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.019, 0.018, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.012, seat_top + sdir * 0.012, 0.022, 0.022, segs=14, mat_idx=1)
    add_cylinder(bm, seat_top, saddle_pos, 0.014, 0.014, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.038, 0, 0)), bb + Vector((0.038, 0, 0)), 0.025, 0.025, segs=16, mat_idx=0)
    add_tube(bm, [seat_top - sdir * 0.03, head_top - hdir * 0.024], [0.017, 0.020], segs=14, squash_x=0.85, squash_z=1.15, mat_idx=0)
    add_tube(bm, [bb + Vector((0, 0.01, 0.01)), head_bot + hdir * 0.015], [0.024, 0.022], segs=14, squash_x=0.82, squash_z=1.22, mat_idx=0)
    add_tube(bm, [bb.lerp(head_bot, 0.38), bb.lerp(head_bot, 0.70)], [0.0246, 0.0238], segs=14, squash_x=0.84, squash_z=1.24, mat_idx=3)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.04, ra, tire_w, r_cs=0.013, r_ss=0.011, mat_idx=0)
    build_ring_lock(bm, seat_top - sdir * 0.04, ra, R_r, mat_idx=6)
    build_fender(bm, ra, R_r, tire_w + 0.014, -22, 180, mat_idx=6, stay_mat_idx=4, stay_degs=(166,))
    add_reflector(bm, (0, ra.y - R_r - 0.026, ra.z + 0.02), mat_idx=5, base_idx=6)
    add_beveled_box(bm, ra + Vector((-0.046, 0.052, 0.062)), (0.030, 0.036, 0.052), rot_euler=(-0.5, 0, 0), bevel_w=0.006, mat_idx=1)
    build_saddle(bm, saddle_pos, style="mtb", mat_idx=2, metal_idx=1)
    build_kickstand(tilt, ra, f_mats[1])
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["dark_metal"], mats["grip"], mats["chrome"], mats["headlight"], mats["matte_black"], mats["alloy"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.096, axle_w=0.092, r_top=0.018, r_bot=0.011, rake=0.044, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.014, 64, 210, mat_idx=5, stay_mat_idx=3, stay_degs=(196,), mounts=((hb_l, 118),))
    add_beveled_box(sbm, fa_l + Vector((-0.036, -0.050, 0.070)), (0.030, 0.036, 0.052), rot_euler=(0.35, 0, 0), bevel_w=0.006, mat_idx=1)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "crossbike", bar_idx=1, grip_idx=2, brake_idx=6, bell_idx=3)
    bk_c = Vector((0, 0.20, -0.045))
    build_wire_basket(sbm, bk_c, w=0.34, d=0.24, h=0.18, mat_idx=1, wicker=False)
    add_cylinder(sbm, (0, 0.02, 0.0), bk_c + Vector((0, -0.10, 0.02)), 0.007, 0.007, segs=8, mat_idx=1)
    add_cylinder(sbm, hb_l + Vector((0, 0.02, 0.01)), bk_c + Vector((0, -0.04, -0.09)), 0.007, 0.007, segs=8, mat_idx=1)
    spot = build_headlight(sbm, bk_c + Vector((0, 0.08, -0.125)), style="sleek_led", housing_idx=1, lens_idx=4, bracket_idx=1, attach_pt=bk_c + Vector((0, 0.0, -0.09)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.024, gL, gR, spot,
                                             dict(spokes=24, disc_brake=True))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.024, mats, tilt, spokes=24, disc_brake=True, is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.090, mats, frame, tilt, chain_guard=False, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.04)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=72.0, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.04, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_06_electric_mamachari():
    paint_hex = "#C7A57E"
    mats = common_materials(paint_hex, "#4A2E1B", saddle_hex="#4A2E1B", grip_hex="#4A2E1B",
                            rim_hex="#D8E0EA", rim_metal=0.90, rim_rough=0.16, frame_rough=0.22, frame_metal=0.14)
    root = make_empty("Bike_06_Electric_Mamachari")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.325
    tire_w, tire_h = 0.048, 0.044
    bb = Vector((0, -0.07, 0.285))
    ra = Vector((0, -0.62, R_r))
    fa = Vector((0, 0.56, R_f))

    ha = math.radians(70.5)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.044, rake=0.044)
    head_top = head_bot + hdir * 0.175

    sa = math.radians(74)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.43
    saddle_pos = seat_top + sdir * 0.13

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["matte_black"], mats["dark_metal"], mats["reflector"], mats["led_green"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.022, 0.022, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.020, 0.019, segs=16, mat_idx=0)
    add_cylinder(bm, seat_top, saddle_pos, 0.0135, 0.0135, segs=14, mat_idx=1)
    add_tube(bm, keep_off_wheel(catmull_rom([head_bot + hdir * 0.04, Vector((0, 0.21, 0.46)), Vector((0, 0.07, 0.30)), bb + Vector((0, 0, 0.02))], 8), fa, R_f + 0.074), 0.026, segs=16, squash_x=0.85, squash_z=1.18, mat_idx=0)

    bat_tilt = -(math.pi * 0.5 - sa)
    bat_c = bb + sdir * 0.20 + Vector((0, -0.072, 0.0))
    add_beveled_box(bm, bat_c - sdir * 0.125, (0.104, 0.098, 0.042), rot_euler=(bat_tilt, 0, 0), bevel_w=0.008, mat_idx=4)
    add_beveled_box(bm, bat_c, (0.102, 0.092, 0.235), rot_euler=(bat_tilt, 0, 0), bevel_w=0.014, mat_idx=3)
    h_top = bat_c + sdir * 0.132
    add_beveled_box(bm, h_top, (0.078, 0.026, 0.018), rot_euler=(bat_tilt, 0, 0), bevel_w=0.005, mat_idx=4)
    for sx in (-1, 1):
        add_cylinder(bm, bat_c + sdir * 0.105 + Vector((sx * 0.032, 0, 0)), h_top + Vector((sx * 0.032, 0, 0)), 0.007, 0.007, segs=8, mat_idx=4)
    for k in range(4):
        add_beveled_box(bm, bat_c + Vector((0.051, -0.01, -0.02 + k * 0.016)), (0.004, 0.010, 0.008), rot_euler=(bat_tilt, 0, 0), bevel_w=0.001, mat_idx=6)

    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.03, ra, tire_w, r_cs=0.014, r_ss=0.012, mat_idx=0)
    build_ring_lock(bm, seat_top - sdir * 0.03, ra, R_r, mat_idx=3)
    build_fender(bm, ra, R_r, tire_w + 0.016, -22, 182, mat_idx=0, stay_mat_idx=1, stay_degs=(168,))
    rack_back = build_rear_rack(bm, ra, R_r, seat_top - sdir * 0.03, width=0.175, mat_idx=0)
    add_reflector(bm, (0, rack_back[1] - 0.01, rack_back[2]), mat_idx=5, base_idx=3)
    add_cylinder(bm, ra + Vector((-0.050, 0, 0)), ra + Vector((-0.032, 0, 0)), 0.046, 0.046, segs=24, mat_idx=4)
    build_saddle(bm, saddle_pos, style="comfort", mat_idx=2, metal_idx=1)
    build_kickstand(tilt, ra, f_mats[4], rear_twin=True)
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["matte_black"], mats["dark_metal"], mats["headlight"], mats["brass"], mats["led_green"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=.110, axle_w=0.100, r_top=0.017, r_bot=0.012, rake=0.044, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.016, 64, 212, mat_idx=0, stay_mat_idx=1, stay_degs=(198,), mounts=((hb_l, 118),))
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 4)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "mamachari", bar_idx=1, grip_idx=2, brake_idx=4, bell_idx=6)
    sw_p = gL + Vector((0.065, 0.045, 0.018))
    add_beveled_box(sbm, sw_p, (0.046, 0.036, 0.022), rot_euler=(math.radians(-22), 0, 0), bevel_w=0.004, mat_idx=3)
    add_beveled_box(sbm, sw_p + Vector((0, -0.004, 0.011)), (0.030, 0.016, 0.004), rot_euler=(math.radians(-22), 0, 0), bevel_w=0.001, mat_idx=7)
    bk_c = Vector((0, 0.21, -0.025))
    build_wire_basket(sbm, bk_c, w=0.38, d=0.28, h=0.23, mat_idx=4, wicker=False)
    add_cylinder(sbm, (0, 0.02, 0.01), bk_c + Vector((0, -0.11, 0.04)), 0.008, 0.008, segs=8, mat_idx=1)
    add_cylinder(sbm, hb_l + Vector((0, 0.02, 0.01)), bk_c + Vector((0, -0.05, -0.115)), 0.008, 0.008, segs=8, mat_idx=1)
    spot = build_headlight(sbm, bk_c + Vector((0, 0.10, -0.15)), style="sleek_led", housing_idx=3, lens_idx=5, bracket_idx=1, attach_pt=bk_c + Vector((0, 0.01, -0.115)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.024, gL, gR, spot, dict(spokes=24))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.024, mats, tilt, spokes=24, is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.086, mats, frame, tilt, chain_guard=True, paint_guard=True, mid_motor=True, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.05)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=70.5, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.05, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_07_beach_cruiser():
    paint_hex = "#0EA5E9"
    mats = common_materials(paint_hex, "#F43F5E", saddle_hex="#C2844B", grip_hex="#C2844B",
                            rim_hex="#F43F5E", rim_metal=0.35, rim_rough=0.20)
    root = make_empty("Bike_07_Beach_Cruiser")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.345
    tire_w, tire_h = 0.066, 0.056
    ra = Vector((0, -0.60, R_r))
    fa = Vector((0, 0.62, R_f))
    bb = Vector((0, -0.10, 0.28))

    ha = math.radians(68)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.048, rake=0.050)
    head_top = head_bot + hdir * 0.165

    sa = math.radians(68)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.43
    saddle_pos = seat_top + sdir * 0.12

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["accent"], mats["dark_metal"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.022, 0.022, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.019, 0.019, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top, saddle_pos, 0.014, 0.014, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.040, 0, 0)), bb + Vector((0.040, 0, 0)), 0.026, 0.026, segs=16, mat_idx=0)
    tt_mid = (head_top - hdir * 0.025).lerp(seat_top - sdir * 0.03, 0.5) + Vector((0, 0, 0.075))
    add_tube(bm, catmull_rom([head_top - hdir * 0.025, tt_mid, seat_top - sdir * 0.03], 8), 0.019, segs=14, mat_idx=0)
    dt_mid = (head_bot + hdir * 0.025).lerp(bb, 0.52) + Vector((0, 0.05, -0.055))
    add_tube(bm, keep_off_wheel(catmull_rom([head_bot + hdir * 0.025, dt_mid, bb], 8), fa, R_f + 0.064), 0.021, segs=14, mat_idx=0)
    for sx in (-1, 1):
        canti_pts = catmull_rom([head_top - hdir * 0.065 + Vector((sx * 0.012, 0, 0)), tt_mid + Vector((sx * 0.022, 0, -0.085)),
                                 seat_top - sdir * 0.11 + Vector((sx * 0.030, 0, 0)), ra.lerp(seat_top, 0.45) + Vector((sx * 0.062, 0, 0.02)),
                                 ra + Vector((sx * 0.060, 0, 0.008))], 7)
        add_tube(bm, canti_pts, 0.0125, segs=10, mat_idx=0)
        cs_pts = catmull_rom([bb + Vector((sx * 0.024, 0, 0)), bb.lerp(ra, 0.38) + Vector((sx * 0.065, 0, -0.012)), ra + Vector((sx * 0.060, 0, 0))], 6)
        add_tube(bm, cs_pts, 0.014, segs=10, mat_idx=0)
    build_fender(bm, ra, R_r, tire_w + 0.016, -22, 186, mat_idx=0, stay_mat_idx=1, stay_degs=(170,))
    add_reflector(bm, (0, ra.y - R_r - 0.022, ra.z + 0.03), mat_idx=5, base_idx=1)
    add_cylinder(bm, ra + Vector((-0.050, 0, 0)), ra + Vector((-0.032, 0, 0)), 0.046, 0.046, segs=24, mat_idx=4)
    build_saddle(bm, saddle_pos, style="comfort", mat_idx=2, metal_idx=1)
    build_kickstand(tilt, ra, f_mats[1])
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["dark_metal"], mats["headlight"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.132, axle_w=0.110, r_top=0.018, r_bot=0.012, rake=0.050, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.016, 60, 215, mat_idx=0, stay_mat_idx=1, stay_degs=(198,), mounts=((hb_l, 118),))
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 3)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "cruiser", bar_idx=1, grip_idx=2, brake_idx=1, bell_idx=1)
    spot = build_headlight(sbm, hb_l + Vector((0, 0.088, 0.028)), style="bullet", housing_idx=1, lens_idx=4, bracket_idx=1, attach_pt=hb_l)

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.026, gL, gR, spot,
                                             dict(spokes=24, sidewall="white"))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.026, mats, tilt, spokes=24, sidewall="white", is_rear=True, cog_x=0.045)
    crank, pL, pR = build_drivetrain(bb, ra, 0.092, mats, frame, tilt, chain_guard=True, paint_guard=True, stay_x=0.079, cx=0.045)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.05)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=68.0, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.05, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_08_tokyo_urban():
    paint_hex = "#7C1D36"
    mats = common_materials(paint_hex, "#D6DCE5", saddle_hex="#5C341B", grip_hex="#5C341B",
                            rim_hex="#E2E8F0", rim_metal=0.92, rim_rough=0.14, frame_rough=0.26, frame_metal=0.20, frame_coat=0.45)
    root = make_empty("Bike_08_Tokyo_Urban")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.335
    tire_w, tire_h = 0.036, 0.034
    ra = Vector((0, -0.53, R_r))
    fa = Vector((0, 0.54, R_f))
    bb = Vector((0, -0.09, 0.28))

    ha = math.radians(72.5)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    fa = front_axle_clear(fa, bb, R_f, ha, 0.04, 0.045, 0.06)
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.040, rake=0.045)
    head_top = head_bot + hdir * 0.155

    sa = math.radians(73)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.52
    saddle_pos = seat_top + sdir * 0.14

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["alloy"], mats["dark_metal"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.0185, 0.0185, segs=16, mat_idx=0)
    add_cylinder(bm, bb, seat_top, 0.016, 0.016, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.012, seat_top + sdir * 0.008, 0.019, 0.019, segs=14, mat_idx=1)
    add_cylinder(bm, seat_top, saddle_pos, 0.013, 0.013, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.036, 0, 0)), bb + Vector((0.036, 0, 0)), 0.023, 0.023, segs=16, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.02, head_top - hdir * 0.02, 0.015, 0.015, segs=14, mat_idx=0)
    add_cylinder(bm, bb, head_bot + hdir * 0.02, 0.0175, 0.0175, segs=14, mat_idx=0)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.03, ra, tire_w, r_cs=0.012, r_ss=0.010, mat_idx=0)
    build_fender(bm, ra, R_r, tire_w + 0.012, -20, 178, mat_idx=3, stay_mat_idx=1, stay_degs=(164,))
    add_reflector(bm, (0, ra.y - R_r - 0.024, ra.z + 0.025), mat_idx=5, base_idx=4)
    up = (seat_top - sdir * 0.03 - ra).normalized()
    add_caliper(bm, ra + up * (R_r + 0.050), tire_w + 0.030, 4)
    build_saddle(bm, saddle_pos, style="mtb", mat_idx=2, metal_idx=1)
    build_kickstand(tilt, ra, f_mats[1])
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["alloy"], mats["dark_metal"], mats["headlight"], mats["brass"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.090, axle_w=0.090, r_top=0.0155, r_bot=0.0105, rake=0.045, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.012, 65, 206, mat_idx=3, stay_mat_idx=1, stay_degs=(192,), mounts=((hb_l, 118),))
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 4)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "urban_sweep", bar_idx=1, grip_idx=2, brake_idx=1, bell_idx=6)
    rk_c = hb_l + Vector((0, 0.16, 0.032))
    rw, rd = 0.28, 0.22
    rk_ring = [rk_c + Vector((-rw * 0.5, -rd * 0.5, 0)), rk_c + Vector((rw * 0.5, -rd * 0.5, 0)),
               rk_c + Vector((rw * 0.5, rd * 0.5, 0)), rk_c + Vector((-rw * 0.5, rd * 0.5, 0)), rk_c + Vector((-rw * 0.5, -rd * 0.5, 0))]
    add_tube(sbm, rk_ring, 0.007, segs=10, mat_idx=1)
    add_tube(sbm, [rk_c + Vector((-rw * 0.5, -rd * 0.5, 0)), rk_c + Vector((-rw * 0.5, -rd * 0.5, 0.065)),
                   rk_c + Vector((rw * 0.5, -rd * 0.5, 0.065)), rk_c + Vector((rw * 0.5, -rd * 0.5, 0))], 0.006, segs=8, mat_idx=1)
    for t in (-0.30, 0.0, 0.30):
        add_cylinder(sbm, rk_c + Vector((t * rw, -rd * 0.5, 0)), rk_c + Vector((t * rw, rd * 0.5, 0)), 0.0045, 0.0045, segs=8, mat_idx=1)
    for sx in (-1, 1):
        add_cylinder(sbm, fa_l + Vector((sx * 0.052, 0, 0)), rk_c + Vector((sx * rw * 0.46, rd * 0.25, 0)), 0.0055, 0.0055, segs=8, mat_idx=1)
    add_cylinder(sbm, hb_l + Vector((0, 0.015, 0.005)), rk_c + Vector((0, -rd * 0.5, 0)), 0.006, 0.006, segs=8, mat_idx=1)
    spot = build_headlight(sbm, rk_c + Vector((0, rd * 0.5 + 0.015, -0.025)), style="bullet", housing_idx=1, lens_idx=5, bracket_idx=1, attach_pt=rk_c + Vector((0, rd * 0.45, 0)))

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.020, gL, gR, spot,
                                             dict(spokes=24, sidewall="gum"))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.020, mats, tilt, spokes=24, sidewall="gum", is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.088, mats, frame, tilt, chain_guard=False, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.04)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=72.5, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.04, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_09_vintage_tourer():
    paint_hex = "#114B29"
    mats = common_materials(paint_hex, "#CFA03B", saddle_hex="#7D411D", grip_hex="#7D411D",
                            rim_hex="#E2E8F0", rim_metal=0.94, rim_rough=0.12)
    root = make_empty("Bike_09_Vintage_Tourer")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.345
    tire_w, tire_h = 0.038, 0.036
    ra = Vector((0, -0.56, R_r))
    fa = Vector((0, 0.56, R_f))
    bb = Vector((0, -0.09, 0.28))

    ha = math.radians(72)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    fa = front_axle_clear(fa, bb, R_f, ha, 0.044, 0.048, 0.06)
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.044, rake=0.048)
    head_top = head_bot + hdir * 0.160

    sa = math.radians(72.5)
    sdir = Vector((0, -math.cos(sa), math.sin(sa)))
    seat_top = bb + sdir * 0.56
    saddle_pos = seat_top + sdir * 0.12

    f_mats = [mats["paint"], mats["chrome"], mats["saddle"], mats["leather_bag"], mats["brass"], mats["dark_metal"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.019, 0.019, segs=16, mat_idx=0)
    add_cylinder(bm, head_bot, head_bot + hdir * 0.025, 0.0215, 0.0215, segs=16, mat_idx=4)
    add_cylinder(bm, head_top - hdir * 0.025, head_top, 0.0215, 0.0215, segs=16, mat_idx=4)
    add_cylinder(bm, bb, seat_top, 0.0165, 0.0165, segs=14, mat_idx=0)
    add_cylinder(bm, seat_top - sdir * 0.025, seat_top + sdir * 0.005, 0.019, 0.019, segs=14, mat_idx=4)
    add_cylinder(bm, seat_top, saddle_pos, 0.013, 0.013, segs=12, mat_idx=1)
    add_cylinder(bm, bb - Vector((0.036, 0, 0)), bb + Vector((0.036, 0, 0)), 0.023, 0.023, segs=16, mat_idx=4)
    add_cylinder(bm, seat_top - sdir * 0.02, head_top - hdir * 0.02, 0.0155, 0.0155, segs=14, mat_idx=0)
    add_cylinder(bm, bb, head_bot + hdir * 0.02, 0.0175, 0.0175, segs=14, mat_idx=0)
    stay_x = add_rear_triangle(bm, bb, seat_top - sdir * 0.03, ra, tire_w, r_cs=0.012, r_ss=0.010, mat_idx=0)
    build_fender(bm, ra, R_r, tire_w + 0.014, -22, 182, mat_idx=1, stay_mat_idx=1, stay_degs=(168,))
    rack_b = build_rear_rack(bm, ra, R_r, seat_top - sdir * 0.03, width=0.145, mat_idx=1)
    for sx in (-1, 1):
        bag_c = Vector((sx * 0.132, ra.y - 0.04, ra.z + 0.21))
        add_beveled_box(bm, bag_c, (0.105, 0.28, 0.25), bevel_w=0.018, mat_idx=3)
        add_beveled_box(bm, bag_c + Vector((sx * 0.010, 0, 0.095)), (0.112, 0.288, 0.075), bevel_w=0.014, mat_idx=2)
        for dy in (-0.075, 0.075):
            add_beveled_box(bm, bag_c + Vector((sx * 0.056, dy, 0.02)), (0.012, 0.026, 0.19), bevel_w=0.003, mat_idx=2)
            add_beveled_box(bm, bag_c + Vector((sx * 0.062, dy, -0.02)), (0.012, 0.032, 0.028), bevel_w=0.003, mat_idx=4)
    add_reflector(bm, (0, rack_b[1] - 0.01, rack_b[2]), mat_idx=6, base_idx=1)
    up = (seat_top - sdir * 0.03 - ra).normalized()
    add_caliper(bm, ra + up * (R_r + 0.050), tire_w + 0.030, 5)
    build_saddle(bm, saddle_pos, style="comfort", mat_idx=2, metal_idx=4)
    build_kickstand(tilt, ra, f_mats[1])
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["paint"], mats["chrome"], mats["grip"], mats["brass"], mats["headlight"], mats["leather_bag"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.094, axle_w=0.092, r_top=0.0155, r_bot=0.0105, rake=0.048, mat_idx=0, crown_idx=1)
    build_fender(sbm, fa_l, R_f, tire_w + 0.014, 64, 212, mat_idx=1, stay_mat_idx=1, stay_degs=(198,), mounts=((hb_l, 118),))
    add_caliper(sbm, hb_l + Vector((0, 0.034, 0.004)), tire_w + 0.030, 1)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "drop", bar_idx=1, grip_idx=2, brake_idx=1, bell_idx=3)
    add_cylinder(sbm, (-0.11, 0.145, 0.015), (0.11, 0.145, 0.015), 0.054, 0.054, segs=18, mat_idx=5)
    for sx in (-0.065, 0.065):
        add_cylinder(sbm, (sx - 0.008, 0.145, 0.015), (sx + 0.008, 0.145, 0.015), 0.057, 0.057, segs=18, mat_idx=3)
    spot = build_headlight(sbm, hb_l + Vector((0, 0.105, 0.025)), style="bullet", housing_idx=3, lens_idx=4, bracket_idx=1, attach_pt=hb_l)

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.020, gL, gR, spot,
                                             dict(spokes=28, sidewall="white"))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.020, mats, tilt, spokes=28, sidewall="white", is_rear=True, cog_x=0.044)
    crank, pL, pR = build_drivetrain(bb, ra, 0.094, mats, frame, tilt, chain_guard=False, stay_x=stay_x, cx=0.044)
    make_empty("SeatPoint", loc=saddle_pos + Vector((0, 0, 0.05)), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=72.0, paint_hex=paint_hex,
                seat_h=round(saddle_pos.z + 0.05, 3), bar_h=round((head_top + gL).z, 3))


def create_bike_10_fat_scrambler():
    paint_hex = "#23252A"
    mats = common_materials(paint_hex, "#C46324", saddle_hex="#6E3B1D", grip_hex="#6E3B1D",
                            rim_hex="#C46324", rim_metal=0.72, rim_rough=0.22, frame_rough=0.32, frame_metal=0.35, frame_coat=0.25)
    root = make_empty("Bike_10_Fat_Scrambler")
    tilt = make_empty("TiltPivot", parent=root)
    frame = make_empty("Frame", parent=tilt)

    R_r = R_f = 0.305
    tire_w, tire_h = 0.108, 0.080
    ra = Vector((0, -0.57, R_r))
    fa = Vector((0, 0.62, R_f))
    bb = Vector((0, -0.06, 0.28))

    ha = math.radians(67)
    hdir = Vector((0, -math.cos(ha), math.sin(ha)))
    head_bot = head_bot_above_wheel(fa, R_f, ha, clear=0.055, rake=0.042)
    head_top = head_bot + hdir * 0.195

    f_mats = [mats["paint"], mats["accent"], mats["saddle"], mats["dark_metal"], mats["chrome"], mats["reflector"]]
    bm = bmesh.new()
    add_cylinder(bm, head_bot - hdir * 0.01, head_top + hdir * 0.01, 0.026, 0.026, segs=16, mat_idx=0)
    add_cylinder(bm, bb - Vector((0.052, 0, 0)), bb + Vector((0.052, 0, 0)), 0.028, 0.028, segs=16, mat_idx=0)
    seat_rail_z = 0.72
    seat_front, seat_back = Vector((0, 0.12, seat_rail_z)), Vector((0, -0.44, seat_rail_z))
    for sx in (-1, 1):
        add_tube(bm, catmull_rom([head_top - hdir * 0.03 + Vector((sx * 0.020, 0, 0)), Vector((sx * 0.048, 0.22, 0.76)),
                                  seat_front + Vector((sx * 0.052, 0, 0)), seat_back + Vector((sx * 0.052, 0, 0))], 6), 0.016, segs=12, mat_idx=0)
        add_cylinder(bm, seat_back + Vector((sx * 0.052, 0.06, 0)), ra + Vector((sx * 0.075, 0, 0.01)), 0.015, 0.014, segs=10, mat_idx=0)
        add_tube(bm, [bb + Vector((sx * 0.035, 0, 0)), bb.lerp(ra, 0.35) + Vector((sx * 0.082, 0, -0.01)), ra + Vector((sx * 0.075, 0, 0))], 0.016, segs=10, mat_idx=0)
        add_tube(bm, [head_bot + Vector((sx * 0.020, 0, 0.01)), Vector((sx * 0.045, 0.24, 0.38)), bb + Vector((sx * 0.032, 0, 0))], 0.017, segs=12, mat_idx=0)
        add_cylinder(bm, bb + Vector((sx * 0.038, -0.02, 0.01)), Vector((sx * 0.050, -0.08, seat_rail_z)), 0.015, 0.015, segs=10, mat_idx=0)
    hoop_pts = catmull_rom([seat_back + Vector((-0.052, 0, 0)), seat_back + Vector((-0.045, -0.055, 0.008)),
                            seat_back + Vector((0, -0.070, 0.012)), seat_back + Vector((0.045, -0.055, 0.008)), seat_back + Vector((0.052, 0, 0))], 5)
    add_tube(bm, hoop_pts, 0.015, segs=10, mat_idx=0)
    tank_c = Vector((0, 0.17, 0.65))
    add_beveled_box(bm, tank_c, (0.125, 0.30, 0.145), rot_euler=(math.radians(24), 0, 0), bevel_w=0.032, mat_idx=1)
    for sx in (-1, 1):
        add_beveled_box(bm, tank_c + Vector((sx * 0.060, -0.01, 0.0)), (0.014, 0.15, 0.075), rot_euler=(math.radians(24), 0, 0), bevel_w=0.006, mat_idx=3)
    add_cylinder(bm, tank_c + Vector((0, -0.04, -0.06)), bb + Vector((0, 0.04, 0.04)), 0.014, 0.014, segs=10, mat_idx=0)
    add_beveled_box(bm, ra + Vector((-0.058, 0.052, 0.062)), (0.030, 0.036, 0.052), rot_euler=(-0.5, 0, 0), bevel_w=0.006, mat_idx=3)
    build_saddle(bm, (0, -0.17, seat_rail_z + 0.010), style="bench", mat_idx=2, metal_idx=3)
    build_fender(bm, ra, R_r, tire_w * 0.92, 20, 148, mat_idx=3, stay_mat_idx=3, stay_degs=(), mounts=(((0.052, -0.30, seat_rail_z), 48), ((-0.052, -0.30, seat_rail_z), 48), ((0.052, -0.43, seat_rail_z), 66), ((-0.052, -0.43, seat_rail_z), 66)))
    add_reflector(bm, seat_back + Vector((0, -0.075, 0.012)), mat_idx=5, base_idx=3)
    build_kickstand(tilt, ra, f_mats[3])
    finalize_frame(frame, bm, f_mats, mats)

    sbm = bmesh.new()
    s_mats = [mats["dark_metal"], mats["chrome"], mats["grip"], mats["accent"], mats["headlight_yellow"]]
    hb_l, fa_l = head_bot - head_top, fa - head_top
    build_standard_fork(sbm, hb_l, fa_l, crown_w=0.156, axle_w=0.156, r_top=0.020, r_bot=0.019, rake=0.042, mat_idx=0, crown_idx=1, dual_crown=True, head_top=Vector((0, 0, 0)))
    build_fender(sbm, fa_l, R_f, tire_w * 0.92, 68, 155, mat_idx=0, stay_mat_idx=1, stay_degs=(), mounts=((hb_l, 108),))
    add_beveled_box(sbm, fa_l + Vector((-0.062, -0.050, 0.070)), (0.030, 0.036, 0.052), rot_euler=(0.35, 0, 0), bevel_w=0.006, mat_idx=0)
    gL, gR = build_handlebars(sbm, (0, 0, 0), hdir, "scrambler", bar_idx=0, grip_idx=2, brake_idx=1, bell_idx=1)
    hl_pos = hb_l.lerp(Vector((0, 0, 0)), 0.52) + Vector((0, 0.095, 0.01))
    spot = build_headlight(sbm, hl_pos, style="moto", housing_idx=0, lens_idx=4, bracket_idx=1)
    for sx in (-1, 1):
        add_cylinder(sbm, hb_l.lerp(Vector((0, 0, 0)), 0.52) + Vector((sx * 0.074, 0, 0)), hl_pos + Vector((sx * 0.055, -0.02, 0)), 0.007, 0.007, segs=8, mat_idx=1)

    steer, front_w = finalize_steer_assembly(tilt, head_top, ha, sbm, s_mats, mats, fa, R_f, tire_w, tire_h, 0.030, gL, gR, spot,
                                             dict(spokes=24, knobby=True, disc_brake=True))
    back_w = build_wheel("BackWheel", ra, R_r, tire_w, tire_h, 0.030, mats, tilt, spokes=24, knobby=True, disc_brake=True, hub_motor=True, is_rear=True, cog_x=0.066)
    crank, pL, pR = build_drivetrain(bb, ra, 0.084, mats, frame, tilt, chain_guard=False, stay_x=0.098, cx=0.066)
    make_empty("SeatPoint", loc=(0, -0.17, seat_rail_z + 0.09), parent=tilt)
    return dict(root=root, tilt=tilt, steer=steer, front_w=front_w, back_w=back_w, crank=crank, pedalL=pL, pedalR=pR,
                wheel_r=R_r, wheelbase=round(fa.y - ra.y, 3), head_angle_deg=67.0, paint_hex=paint_hex,
                seat_h=round(seat_rail_z + 0.09, 3), bar_h=round((head_top + gL).z, 3))


# ---------------------------------------------------------------------------
# 7 BAKED BICYCLE MOVEMENT ANIMATION CLIPS (NLA TRACKS FOR FBX & GLB)
# ---------------------------------------------------------------------------
ANIMATION_SPECS = [
    ("Idle", 60, True, "Stationary resting pose with gentle micro handlebar settle"),
    ("Ride_Pedal", 30, True, "Full pedaling loop: crank 360°, pedals counter-level, wheels 3x spin, subtle pedaling rock"),
    ("Coast_Freewheel", 30, True, "Coasting loop: wheels spin smoothly (2x) while crank & pedals stay stationary"),
    ("Steer_Left", 40, False, "Turns SteerPivot -28° left around tilted head-tube axis + realistic -14° left lean + rolling wheels"),
    ("Steer_Right", 40, False, "Turns SteerPivot +28° right around tilted head-tube axis + realistic +14° right lean + rolling wheels"),
    ("Brake_Stop", 45, False, "Decelerating wheels to stop with forward nose-dive braking pitch (-4.5°) and rebound"),
    ("Walk_Push", 40, True, "Dismounted walk-push loop: slow wheel roll (1x), stationary pedals, gentle upright push sway"),
]


def bake_bike_animations(rig):
    """
    Creates 7 clean NLA animation tracks across the bicycle's animated nodes:
    TiltPivot, SteerPivot, FrontWheel, BackWheel, CrankPivot, PedalL, PedalR.
    All nodes are restored to exact neutral rest pose after baking.
    """
    tilt = rig["tilt"]
    steer = rig["steer"]
    fw = rig["front_w"]
    bw = rig["back_w"]
    crank = rig["crank"]
    pL = rig["pedalL"]
    pR = rig["pedalR"]

    nodes = [tilt, steer, fw, bw, crank, pL, pR]
    rest_rot = {o: o.rotation_euler.copy() for o in nodes}

    def reset_rest():
        for o in nodes:
            o.rotation_euler = rest_rot[o].copy()

    def begin_clip(clip_name):
        reset_rest()
        for o in nodes:
            if not o.animation_data:
                o.animation_data_create()
            act = bpy.data.actions.new(name=f"{clip_name}_{o.name}")
            o.animation_data.action = act

    def key_all(frame):
        for o in nodes:
            o.keyframe_insert(data_path="rotation_euler", frame=frame)

    def end_clip(clip_name, end_frame):
        for o in nodes:
            act = o.animation_data.action
            trk = o.animation_data.nla_tracks.new()
            trk.name = clip_name
            strip = trk.strips.new(clip_name, 1, act)
            strip.action_frame_start = 1
            strip.action_frame_end = end_frame
            o.animation_data.action = None
        reset_rest()

    def set_rot_delta(o, dx=0.0, dy=0.0, dz=0.0):
        r = rest_rot[o]
        o.rotation_euler = Euler((r.x + dx, r.y + dy, r.z + dz), 'XYZ')

    # --- 1. Idle (60f @ 30fps = 2.0s) ---
    begin_clip("Idle")
    for f in (1, 16, 31, 46, 60):
        t = (f - 1) / 59.0
        micro_steer = math.radians(1.6) * math.sin(t * math.tau)
        micro_roll = math.radians(0.5) * math.sin(t * math.tau)
        set_rot_delta(tilt, dy=micro_roll)
        set_rot_delta(steer, dz=micro_steer)
        key_all(f)
    end_clip("Idle", 60)

    # --- 2. Ride_Pedal (30f @ 30fps = 1.0s seamless loop) ---
    # Negative X = forward spin in Blender (+Y forward, +Z up)
    begin_clip("Ride_Pedal")
    steps = 15
    for i in range(steps + 1):
        f = 1 + i * 2  # frames 1, 3, 5, ..., 31 (seamless wrap at 31 -> trim to 30)
        u = i / steps
        crank_ang = -math.tau * u
        wheel_ang = -3.0 * math.tau * u  # 3 full wheel spins per crank turn (~2.6-3.0 gear ratio)
        sway_roll = math.radians(2.2) * math.sin(u * math.tau)
        pitch_bob = math.radians(-0.45) * (1.0 - math.cos(u * 2.0 * math.tau)) * 0.5
        set_rot_delta(tilt, dx=pitch_bob, dy=sway_roll)
        set_rot_delta(steer, dz=-sway_roll * 0.45)
        set_rot_delta(crank, dx=crank_ang)
        set_rot_delta(pL, dx=-crank_ang)  # Counter-rotate so pedal stays perfectly level!
        set_rot_delta(pR, dx=-crank_ang)
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Ride_Pedal", 31)

    # --- 3. Coast_Freewheel (30f @ 30fps = 1.0s seamless loop) ---
    begin_clip("Coast_Freewheel")
    for i in range(11):
        f = 1 + i * 3
        u = i / 10.0
        wheel_ang = -2.0 * math.tau * u
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Coast_Freewheel", 31)

    # --- 4. Steer_Left (40f: smooth turn into -28° left + -14° left bank, hold, return) ---
    begin_clip("Steer_Left")
    for i in range(21):
        f = 1 + i * 2
        u = i / 20.0
        env = math.sin(u * math.pi)  # 0 -> 1 -> 0 smooth bell
        # Blender +Z turns front wheel left (-X); -Y leans bike left (-X)
        set_rot_delta(steer, dz=math.radians(28.0) * env)
        set_rot_delta(tilt, dy=math.radians(-14.0) * env)
        wheel_ang = -2.0 * math.tau * u
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Steer_Left", 41)

    # --- 5. Steer_Right (40f: smooth turn into +28° right + +14° right bank, hold, return) ---
    begin_clip("Steer_Right")
    for i in range(21):
        f = 1 + i * 2
        u = i / 20.0
        env = math.sin(u * math.pi)
        set_rot_delta(steer, dz=math.radians(-28.0) * env)
        set_rot_delta(tilt, dy=math.radians(14.0) * env)
        wheel_ang = -2.0 * math.tau * u
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Steer_Right", 41)

    # --- 6. Brake_Stop (45f: decelerating wheels to 0 + forward braking pitch dip & rebound) ---
    begin_clip("Brake_Stop")
    for i in range(16):
        f = 1 + i * 3
        u = i / 15.0
        # Deceleration curve: fast initial spin -> stops smoothly around u=0.72
        u_stop = min(1.0, u / 0.72)
        wheel_ang = -1.8 * math.tau * (1.0 - (1.0 - u_stop) ** 2)
        # Forward pitch dip (-X in Blender) peaking during hard brake, slight rebound after stop
        if u < 0.72:
            pitch = math.radians(-4.8) * math.sin((u / 0.72) * math.pi)
        else:
            rebound = (u - 0.72) / 0.28
            pitch = math.radians(1.1) * math.sin(rebound * math.pi)
        set_rot_delta(tilt, dx=pitch)
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Brake_Stop", 46)

    # --- 7. Walk_Push (40f seamless loop: slow roll + gentle walking push sway) ---
    begin_clip("Walk_Push")
    for i in range(21):
        f = 1 + i * 2
        u = i / 20.0
        wheel_ang = -1.0 * math.tau * u
        sway = math.radians(2.8) * math.sin(u * math.tau)
        set_rot_delta(tilt, dy=sway)
        set_rot_delta(steer, dz=math.radians(3.0) * math.sin(u * math.tau + 0.5))
        set_rot_delta(fw, dx=wheel_ang)
        set_rot_delta(bw, dx=wheel_ang)
        key_all(f)
    end_clip("Walk_Push", 41)


# ---------------------------------------------------------------------------
# Studio Lighting, Camera, Export & Animation Verification Strip
# ---------------------------------------------------------------------------
def setup_studio(bike_root):
    scene = bpy.context.scene
    try:
        scene.render.engine = 'CYCLES'
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'OPTIX'
        prefs.get_devices()
        for d in prefs.devices:
            d.use = (d.type == 'OPTIX')
        scene.cycles.device = 'GPU'
        scene.cycles.samples = 48
        scene.cycles.use_denoising = True
    except Exception:
        scene.render.engine = 'BLENDER_EEVEE'

    scene.render.resolution_x = 960
    scene.render.resolution_y = 720
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    try:
        scene.view_settings.look = 'AgX - Punchy'
    except Exception:
        pass
    scene.view_settings.exposure = -0.18

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = hex_to_rgba("#D8E0EB")
    bg.inputs["Strength"].default_value = 0.65

    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, radius=12.0, segments=48)
    floor_mat = make_mat("Studio_Floor", "#CBD4E1", roughness=0.72, metallic=0.0)
    floor = link_mesh_obj("StudioFloor", bm, floor_mat, smooth=True)
    floor.location = (0, 0, -0.001)

    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    bpy.context.view_layer.update()
    for obj in bpy.data.objects:
        if obj.type == 'MESH' and obj.name != "StudioFloor":
            for corner in obj.bound_box:
                wc = obj.matrix_world @ Vector(corner)
                for k in range(3):
                    min_v[k] = min(min_v[k], wc[k])
                    max_v[k] = max(max_v[k], wc[k])
    center = (min_v + max_v) * 0.5
    extent = max_v - min_v
    radius = max(extent.y * 0.50, extent.z * 0.65, 0.68)

    def add_area_light(name, loc, target, energy, size, color_hex):
        ldata = bpy.data.lights.new(name=name, type='AREA')
        ldata.energy = energy
        ldata.size = size
        ldata.color = hex_to_rgba(color_hex)[:3]
        lobj = bpy.data.objects.new(name, ldata)
        bpy.context.collection.objects.link(lobj)
        lobj.location = Vector(loc)
        direction = Vector(target) - lobj.location
        lobj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()

    add_area_light("KeyLight", (2.8, 1.9, 3.1), center, 340, 2.0, "#FFF6EB")
    add_area_light("FillLight", (-2.8, 0.8, 1.8), center, 130, 2.6, "#D8E8FF")
    add_area_light("RimLight", (-1.8, -2.5, 2.5), center, 240, 1.8, "#FFFFFF")

    cam_data = bpy.data.cameras.new("StudioCam")
    cam_data.lens = 52.0
    cam_obj = bpy.data.objects.new("StudioCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    cam_dir = Vector((0.88, 0.42, 0.22)).normalized()
    dist = radius * 3.10
    cam_obj.location = center + cam_dir * dist
    look = center - cam_obj.location
    cam_obj.rotation_euler = look.to_track_quat('-Z', 'Y').to_euler()
    return cam_obj


def export_bike(bike_root, slug):
    bpy.ops.object.select_all(action='DESELECT')
    def sel_rec(obj):
        obj.select_set(True)
        for ch in obj.children:
            sel_rec(ch)
    sel_rec(bike_root)

    glb_path = os.path.join(MODELS_DIR, f"{slug}.glb")
    fbx_path = os.path.join(MODELS_DIR, f"{slug}.fbx")

    bpy.ops.export_scene.gltf(
        filepath=glb_path,
        use_selection=True,
        export_format='GLB',
        export_apply=False,
        export_animations=True,
        export_animation_mode='NLA_TRACKS',
        export_nla_strips_merged_animation_name='',
    )
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='Y',
        axis_up='Z',
        bake_space_transform=False,
        bake_anim=True,
        bake_anim_use_all_bones=False,
        bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.5,
    )
    for o in bpy.data.objects:
        o.animation_data_clear()
    bpy.ops.export_scene.fbx(filepath=os.path.join(GAME_DIR, f"{slug}.fbx"), use_selection=True, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='Y', axis_up='Z', bake_anim=False)
    return glb_path, fbx_path


def material_table():
    out = {}
    for m in bpy.data.materials:
        n = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
        if not n or m.name.startswith("Studio"):
            continue
        g = lambda k: n.inputs[k].default_value
        out[m.name] = dict(color=[round(v, 4) for v in g("Base Color")[:3]], roughness=round(g("Roughness"), 3), metallic=round(g("Metallic"), 3),
                           emission=round(g("Emission Strength"), 2) if sum(g("Emission Color")[:3]) < 2.99 else 0.0)
    return out


BIKES = [
    ("01_Mamachari_Deluxe", "Mamachari Deluxe", "ماماتشاري كلاسيكية", "City",
     dict(speedMult=0.96, accelMult=0.98, brakeMult=1.05, handlingMult=1.05), create_bike_01_mamachari),
    ("02_Road_Racer", "Aero Road Racer", "دراجة سباق هوائية", "Sport",
     dict(speedMult=1.18, accelMult=1.14, brakeMult=1.08, handlingMult=0.96), create_bike_02_road_racer),
    ("03_Mountain_Trail", "Mountain Trail MTB", "دراجة جبلية بمساعدات", "Offroad",
     dict(speedMult=1.02, accelMult=1.05, brakeMult=1.16, handlingMult=1.10), create_bike_03_mountain_trail),
    ("04_BMX_Street", "Freestyle Street BMX", "بي إم إكس ستريت", "Trick",
     dict(speedMult=0.95, accelMult=1.18, brakeMult=1.05, handlingMult=1.22), create_bike_04_bmx_street),
    ("05_Student_Crossbike", "Student Crossbike", "كروس بايك طلابي", "Commuter",
     dict(speedMult=1.08, accelMult=1.06, brakeMult=1.12, handlingMult=1.06), create_bike_05_student_crossbike),
    ("06_Electric_Mamachari", "Electric-Assist Mamachari", "ماماتشاري كهربائية ببطارية", "E-Assist",
     dict(speedMult=1.04, accelMult=1.22, brakeMult=1.08, handlingMult=1.02), create_bike_06_electric_mamachari),
    ("07_Beach_Cruiser", "Retro Beach Cruiser", "بيتش كروزر كلاسيكية", "Cruiser",
     dict(speedMult=0.94, accelMult=0.94, brakeMult=1.00, handlingMult=1.04), create_bike_07_beach_cruiser),
    ("08_Tokyo_Urban", "Tokyo Urban Commuter", "دراجة شبابية عصرية", "Urban",
     dict(speedMult=1.06, accelMult=1.08, brakeMult=1.06, handlingMult=1.10), create_bike_08_tokyo_urban),
    ("09_Vintage_Tourer", "Vintage Tourer", "دراجة سياحية ريترو", "Touring",
     dict(speedMult=1.04, accelMult=1.00, brakeMult=1.04, handlingMult=1.02), create_bike_09_vintage_tourer),
    ("10_Fat_Scrambler", "Fat-Tire Scrambler", "سكرامبلر بإطارات عريضة", "Scrambler",
     dict(speedMult=1.06, accelMult=1.12, brakeMult=1.14, handlingMult=0.98), create_bike_10_fat_scrambler),
]


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    skip_render = "--no-render" in args
    only = {a for a in args if not a.startswith("--")}

    manifest = {
        "schemaVersion": 1,
        "blenderVersion": "5.2.3 LTS",
        "coordinateSystem": {
            "blender": "+Y forward, +Z up, +X right, ground Z=0, units=meters",
            "unityAfterFbxImport": "+Z forward, +Y up, +X right, ground Y=0, scale=1.0",
        },
        "rigContract": {
            "root": "Bike_XX_<Name>",
            "tiltPivot": "TiltPivot",
            "framePaint": "TiltPivot/Frame/FramePaint (single material for CyclawWardrobe bike paint)",
            "frameDetails": "TiltPivot/Frame/FrameDetails",
            "chain": "TiltPivot/Frame/Chain_Mesh",
            "steerPivot": "TiltPivot/SteerPivot (local up axis pre-tilted to true head-tube angle)",
            "headlightLens": "TiltPivot/SteerPivot/HeadlightLens (single material for L-key headlight toggle)",
            "headlightSpot": "TiltPivot/SteerPivot/HeadlightSpot (empty marker for Unity SpotLight)",
            "frontWheel": "TiltPivot/SteerPivot/FrontWheel (spins around local X)",
            "backWheel": "TiltPivot/BackWheel (spins around local X)",
            "crankPivot": "TiltPivot/CrankPivot (spins around local X)",
            "pedalL": "TiltPivot/CrankPivot/PedalL (counter-rotates to stay level)",
            "pedalR": "TiltPivot/CrankPivot/PedalR (counter-rotates to stay level)",
            "seatPoint": "TiltPivot/SeatPoint (pelvis IK target)",
            "gripL": "TiltPivot/SteerPivot/GripL (left hand IK target)",
            "gripR": "TiltPivot/SteerPivot/GripR (right hand IK target)",
        },
        "animations": [
            {"name": n, "frames": f, "fps": 30, "durationSec": round(f / 30.0, 2), "loop": lp, "description": desc}
            for (n, f, lp, desc) in ANIMATION_SPECS
        ],
        "bicycles": [],
    }

    for slug, name_en, name_ar, category, stats, fn in BIKES:
        if only and slug not in only:
            continue
        clear_scene()
        rig = fn()
        bake_bike_animations(rig)
        manifest.setdefault("materials", {}).update(material_table())
        glb, fbx = export_bike(rig["root"], slug)
        png_path = os.path.join(RENDERS_DIR, f"{slug}.png")
        if not skip_render:
            setup_studio(rig["root"])
            bpy.context.scene.render.filepath = png_path
            bpy.ops.render.render(write_still=True)

        manifest["bicycles"].append({
            "id": slug,
            "displayName": name_en,
            "displayNameAr": name_ar,
            "category": category,
            "fbx": f"Tools/Bicycles/Models/{slug}.fbx",
            "glb": f"Tools/Bicycles/Models/{slug}.glb",
            "previewPng": f"Tools/Bicycles/Renders/{slug}.png",
            "defaultPaintHex": rig["paint_hex"],
            "wheelRadius": rig["wheel_r"],
            "wheelbase": rig["wheelbase"],
            "headAngleDeg": rig["head_angle_deg"],
            "seatHeight": rig["seat_h"],
            "handlebarHeight": rig["bar_h"],
            "suggestedStats": stats,
        })
        print(f"[OK] {slug} -> GLB ({os.path.getsize(glb)//1024}KB), FBX ({os.path.getsize(fbx)//1024}KB), 7 anims")

    if not only:
        mpath = os.path.join(BASE_DIR, "bicycles_manifest.json")
        with open(mpath, "w", encoding="utf-8") as fp:
            json.dump(manifest, fp, ensure_ascii=False, indent=2)
        print(f"[OK] Wrote {mpath}")


if __name__ == "__main__":
    main()
