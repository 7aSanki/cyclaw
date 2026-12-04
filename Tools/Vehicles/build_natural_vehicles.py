"""Ten Japanese street vehicles with one smooth body each: windows, lamps, grille and door lines lie on the body surface.
Same node names and axes as generate_vehicles.py (+Y forward in Blender, +Z forward in Unity, tyres at 0).
  blender -b --python build_natural_vehicles.py -- [--fbx <folder>] [--sheet <png>] [--rear] [id ...]
Nodes: Body/BodyPaint, Body/BodyDetails, Body/HeadLamp, Body/TailLamp, Body/SirenL, Body/SirenR, Wheel_FL..RR, Far (light version)"""
import bpy, bmesh, math, sys, os, json
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

COL = {  # name: hex, roughness, metallic
    'Paint': ('#D8DDE2', .25, .1), 'Glass': ('#1E2C38', .06, 0), 'Black': ('#1B1D21', .55, 0), 'Trim': ('#33373D', .6, 0),
    'Chrome': ('#C9CED3', .2, .8), 'Silver': ('#AEB5BC', .35, .6), 'Tyre': ('#17181A', .85, 0), 'Head': ('#F4F8FF', .1, 0),
    'Tail': ('#C3131E', .2, 0), 'Amber': ('#F08A1D', .3, 0), 'Reverse': ('#E9EDF0', .2, 0), 'White': ('#F3F4F2', .3, 0),
    'Red': ('#D2202A', .28, 0), 'PlateW': ('#F2F2EC', .5, 0), 'PlateY': ('#F3C730', .5, 0), 'PlateG': ('#2E7A4B', .5, 0),
    'Ink': ('#25352C', .6, 0), 'SirenL': ('#E3202C', .2, 0), 'SirenR': ('#E3202C', .2, 0), 'PoliceBlack': ('#1A1C20', .25, 0),
    'Green': ('#2F8F62', .35, 0), 'PaleGreen': ('#CFE6D6', .4, 0), 'Gold': ('#C9A54A', .3, .5), 'Card': ('#C79D68', .8, 0),
    'BlueTarp': ('#3B79C4', .6, 0), 'Navy': ('#24305A', .25, 0)}


def lin(c): return c/12.92 if c <= .04045 else ((c+.055)/1.055)**2.4
def rgba(h): return tuple(lin(int(h[i:i+2], 16)/255) for i in (1, 3, 5))+(1,)


def mat(n):
    m = bpy.data.materials.get(n)
    if m: return m
    m = bpy.data.materials.new(n); h, r, me = COL[n]; m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = rgba(h); b.inputs['Roughness'].default_value = r; b.inputs['Metallic'].default_value = me
    m.diffuse_color = rgba(h)
    return m


class Part:
    """Collects geometry per material."""
    def __init__(s): s.v = []; s.f = []; s.m = []
    def add(s, verts, faces, name):
        b = len(s.v); s.v += [tuple(v) for v in verts]; s.f += [tuple(b+i for i in f) for f in faces]; s.m += [name]*len(faces)
    def join(s, o):
        b = len(s.v); s.v += o.v; s.f += [tuple(b+i for i in f) for f in o.f]; s.m += o.m
    def bm(s, bm, name, mtx=None):
        bm.verts.index_update()
        s.add([(mtx @ v.co if mtx else v.co) for v in bm.verts], [[v.index for v in f.verts] for f in bm.faces], name)
    def box(s, c, size, name, r=.02, rot=None, seg=2, taper=(1, 1)):
        bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            k = taper if v.co.z > 0 else (1, 1); v.co = Vector((v.co.x*size[0]*k[0], v.co.y*size[1]*k[1], v.co.z*size[2]))
        if r > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(r, min(size)*.48), segments=seg, affect='EDGES', profile=.5)
        s.bm(bm, name, Matrix.Translation(c) @ (rot or Matrix())); bm.free()
    def tube(s, a, b, r, name, n=10):
        a = Vector(a); b = Vector(b); bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=n, radius1=r, radius2=r, depth=(b-a).length)
        s.bm(bm, name, Matrix.Translation((a+b)/2) @ (b-a).to_track_quat('Z', 'Y').to_matrix().to_4x4()); bm.free()


def lathe(part, prof, name, n=28):
    """Closed ring: (radius, x) pairs turned round the X axis. Closed and wound outwards, so nothing looks hollow from any side."""
    bm = bmesh.new(); k = len(prof); rows = [[bm.verts.new((x, r*math.cos(2*math.pi*i/n), r*math.sin(2*math.pi*i/n))) for r, x in prof] for i in range(n)]
    for i in range(n):
        for j in range(k): bm.faces.new((rows[i][j], rows[i][(j+1) % k], rows[(i+1) % n][(j+1) % k], rows[(i+1) % n][j]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0015); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); part.bm(bm, name); bm.free()


# ---------------------------------------------------------------- the body shell
def shell(st, levels=2, arches=(), bulge=.012):
    """st: stations front to rear, dict(y, zb, zs, zt, wl, ws, wt, side, top, c, sharp). One closed body: Paint / Glass / Black."""
    K = 8; n2 = 2*K-2; rings = []
    for q in st:
        wm = max(q['wl'], q['ws'])+bulge; up = q['zt']-q['zs']; house = up > .18; e = min(.05, up*.45)
        rings.append([(0, q['zb']), (q['wl']-.09, q['zb']), (q['wl'], q['zb']+.085), (wm, q['zb']+(q['zs']-q['zb'])*.58), (q['ws'], q['zs']),
                      (q['wt'], q['zt']-e), (q['wt']-(.10 if house else .16), q['zt']), (0, q['zt']+q.get('c', .015))])
    def idx(i, k, s): return i*n2+(k if s > 0 or k in (0, K-1) else K-1+k)
    V = []; F = []; M = []; code = {'p': 0, 'g': 1, 'b': 2}
    for i, q in enumerate(st):
        V += [(x, q['y'], z) for x, z in rings[i]]+[(-x, q['y'], z) for x, z in rings[i][1:K-1]]
    for i in range(len(st)-1):
        for k in range(K-1):
            m = code[st[i].get('side', 'p')] if k == 4 else code[st[i].get('top', 'p')] if k == 6 else 0
            for s in (1, -1):
                q = [idx(i, k, s), idx(i, k+1, s), idx(i+1, k+1, s), idx(i+1, k, s)]; F.append(q if s < 0 else q[::-1]); M.append(m)
    for i in (0, len(st)-1):
        for k in range(K-1):
            q = [idx(i, k, 1), idx(i, k+1, 1), idx(i, k+1, -1), idx(i, k, -1)]; F.append([a for n, a in enumerate(q) if a not in q[:n]]); M.append(0)
    me = bpy.data.meshes.new('Shell'); me.from_pydata(V, [], F); me.update()
    for n in ('Paint', 'Glass', 'Black'): me.materials.append(mat(n))
    for p, m in zip(me.polygons, M): p.material_index = m
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    cr = bm.edges.layers.float.get('crease_edge') or bm.edges.layers.float.new('crease_edge')
    def loc(v): i, r = divmod(v.index, n2); return i, (r if r < K else r-K+1)
    for e in bm.edges:
        (i, k), (j, l) = loc(e.verts[0]), loc(e.verts[1]); c = 0
        if i != j and k == l:
            a = min(i, j); house = st[a]['zt']-st[a]['zs'] > .18 and st[a+1]['zt']-st[a+1]['zs'] > .18
            c = {1: .5, 2: .25, 4: .85 if house else .35, 5: .55 if house else .2, 6: .35 if house else .1}.get(k, 0)
            if k == 6 and st[a].get('top') == 'g': c = .9
            if k in (4, 5) and st[a].get('side') in ('g', 'b'): c = max(c, .9 if k == 4 else .8)
        elif i == j:
            lo = min(k, l); s0 = st[i-1] if i else {}; s1 = st[i]
            if lo == 4 and s0.get('side', 'p') != s1.get('side', 'p'): c = .95
            if lo == 6 and s0.get('top', 'p') != s1.get('top', 'p'): c = .9
            if lo == 5 and s0.get('top', 'p') != s1.get('top', 'p'): c = .5
            c = max(c, s1.get('sharp', 0))
            if i in (0, len(st)-1): c = max(c, .35)
        e[cr] = c
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new('Shell', me); bpy.context.scene.collection.objects.link(o)
    m = o.modifiers.new('s', 'SUBSURF'); m.levels = m.render_levels = levels
    cuts = []
    for y, z, r, hw in arches:
        for side in (1, -1):
            b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=40, radius1=r, radius2=r, depth=.34)
            bmesh.ops.transform(b, matrix=Matrix.Translation((side*(hw-.10), y, z)) @ Matrix.Rotation(math.pi/2, 4, 'Y'), verts=b.verts)
            cm = bpy.data.meshes.new('cut'); b.to_mesh(cm); b.free(); cm.materials.append(mat('Black')); d = bpy.data.objects.new('cut', cm); bpy.context.scene.collection.objects.link(d); cuts.append(d)
            q = o.modifiers.new('b', 'BOOLEAN'); q.operation = 'DIFFERENCE'; q.solver = 'EXACT'; q.object = d; q.material_mode = 'TRANSFER'
    bpy.context.view_layer.update()
    ev = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(o)
    for c in cuts: bpy.data.objects.remove(c)
    zb = min(q['zb'] for q in st[2:-2]); names = [m.name for m in ev.materials]
    for p in ev.polygons:
        if p.center.z < zb+.055 or (p.normal.z < -.7 and p.center.z < zb+.12): p.material_index = names.index('Black')
    return ev


AX = {'F': (Vector((0, -1, 0)), Vector((1, 0, 0))), 'R': (Vector((0, 1, 0)), Vector((1, 0, 0))), 'S': (Vector((-1, 0, 0)), Vector((0, 1, 0))),
      'L': (Vector((1, 0, 0)), Vector((0, 1, 0))), 'T': (Vector((0, 0, -1)), Vector((1, 0, 0)))}


class Car:
    def __init__(s, ev):
        s.p = Part(); s.paint = Part(); s.head = Part(); s.tail = Part(); s.sl = Part(); s.sr = Part()
        for q in ev.polygons:
            n = ev.materials[q.material_index].name
            (s.paint if n == 'Paint' else s.p).add([ev.vertices[i].co for i in q.vertices], [list(range(len(q.vertices)))], n)
        s._v = [x.co.copy() for x in ev.vertices]; s._f = [tuple(q.vertices) for q in ev.polygons]; s.tree = BVHTree.FromPolygons(s._v, s._f)
    def solid(s, part):
        """Boxes added later also carry stripes and lamps."""
        s._f = s._f+[tuple(i+len(s._v) for i in q) for q in part.f]; s._v = s._v+[Vector(x) for x in part.v]; s.tree = BVHTree.FromPolygons(s._v, s._f)
    def hit(s, view, a, b):
        d, u = AX[view]; w = Vector((0, 1, 0)) if view == 'T' else Vector((0, 0, 1)); return s.tree.ray_cast(u*a+w*b-d*9, d)
    def patch(s, poly, view, name, t=.010, to=None, step=.05, deep=.02):
        """Polygon drawn in the view plane and laid on the body."""
        d, u = AX[view]; bm = bmesh.new(); bm.faces.new([bm.verts.new((a, b, 0)) for a, b in poly]); bmesh.ops.triangulate(bm, faces=bm.faces)
        for _ in range(6):
            lg = [e for e in bm.edges if e.calc_length() > step]
            if not lg: break
            bmesh.ops.subdivide_edges(bm, edges=lg, cuts=1); bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
        bad = []
        for v in bm.verts:
            h = s.hit(view, v.co.x, v.co.y)
            if h[0] is None: bad.append(v); continue
            v.co = h[0]+(h[1] if h[1].dot(d) < 0 else -h[1])*t
        bmesh.ops.delete(bm, geom=bad, context='VERTS')
        if not bm.faces: bm.free(); return
        for f in bm.faces: f.normal_update()
        if sum(f.normal.dot(d)*f.calc_area() for f in bm.faces) > 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        if deep > 0:
            r = bmesh.ops.extrude_edge_only(bm, edges=[e for e in bm.edges if e.is_boundary])
            for v in r['geom']:
                if isinstance(v, bmesh.types.BMVert): v.co += d*(t+deep)
        (to or s.p).bm(bm, name); bm.free()
    def both(s, poly, name, **k): s.patch(poly, 'S', name, **k); s.patch(poly, 'L', name, **k)
    def line(s, pts, w=.013, name='Black', view='SL'):
        for p, q in zip(pts, pts[1:]):
            a = Vector(p); b = Vector(q); e = (b-a).normalized(); n = Vector((-e.y, e.x))*w/2; e = e*w*.3
            for v in view: s.patch([a-n-e, b-n+e, b+n+e, a+n-e], v, name, t=.0022, deep=0, step=.12)
    def plate(s, z, col='PlateW', front=True, y=None):
        if y is None:
            h = s.hit('F' if front else 'R', 0, z)
            if h[0] is None: return
            y = h[0].y+(.018 if front else -.018)
        s.p.box((0, y, z), (.33, .016, .165), col, .006); ink = 'PlateW' if col == 'PlateG' else 'Ink'; o = .0095 if front else -.0095
        s.p.box((0, y+o, z+.045), (.13, .002, .025), ink, 0)
        for i in range(4): s.p.box((-.085+i*.062, y+o, z-.022), (.036, .002, .062), ink, 0)
    def mirror(s, y, z, hw, col='Paint', big=False):
        for k in (1, -1):
            c = (k*(hw+.115), y, z+.02); sz = (.14, .07, .27) if big else (.17, .085, .125)
            (s.paint if col == 'Paint' else s.p).box(c, sz, col, .035, seg=3)
            s.p.box((c[0], c[1]-sz[1]*.5-.001, c[2]), (sz[0]*.82, .006, sz[2]*.78), 'Silver', .002); s.p.box((k*(hw+.02), y+.01, z-.035), (.10, .05, .035), 'Black', .012)
    def wiper(s, y, hw):
        for x in (-hw*.35, hw*.30):
            a = s.tree.ray_cast(Vector((x, y, 4)), Vector((0, 0, -1))); b = s.tree.ray_cast(Vector((x+hw*.42, y-.16, 4)), Vector((0, 0, -1)))
            if a[0] and b[0]: s.p.tube(a[0]+Vector((0, 0, .012)), b[0]+Vector((0, 0, .014)), .006, 'Black', 6)
    def handles(s, ys, z, col='Paint'):
        for y in ys:
            for k, v in ((1, 'S'), (-1, 'L')):
                h = s.hit(v, y, z)
                if h[0]: (s.paint if col == 'Paint' else s.p).box(h[0]+Vector((k*.012, 0, 0)), (.028, .16, .028), col, .01)
    def doors(s, front, mid, rear, z0, z1, slide=False):
        s.line([(front, z1), (front, z0+.16), (front-.05, z0), (mid, z0), (mid, z1)])
        s.line([(mid, z0), (rear+(.04 if slide else .28), z0), (rear+(0 if slide else .10), z0+.24), (rear, z1)])


def rr(cx, cz, w, h, r=.02, n=4):
    r = min(r, w*.49, h*.49); o = []
    for i, (sx, sz) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        for k in range(n+1): a = math.pi/2*(i+k/n); o.append((cx+sx*(w/2-r)+r*math.cos(a), cz+sz*(h/2-r)+r*math.sin(a)))
    return o
def mir(p): return [(-a, b) for a, b in p][::-1]


def wheel(part, R, W, kind):
    """Tyre with tread, rim barrel, brake disc, and a real face: alloy spokes, hub cap or steel disc."""
    w = W/2; r = R*.68
    lathe(part, [(r-.004, -w+.012), (r+.014, -w+.002), (R-.045, -w-.008), (R-.014, -w+.012), (R-.002, -w+.038), (R-.002, w-.038), (R-.014, w-.012), (R-.045, w+.008), (r+.014, w-.002), (r-.004, w-.012)], 'Tyre', 32)
    for x in (-w*.42, 0, w*.42): lathe(part, [(R-.006, x-.005), (R+.0012, x-.005), (R+.0012, x+.005), (R-.006, x+.005)], 'Black', 32)  # grooves
    lathe(part, [(r+.006, w-.004), (r+.004, w+.002), (r-.014, w), (r-.026, w-.020), (r-.026, -w+.012), (r+.004, -w+.006)], 'Silver', 32)  # rim barrel and lip
    lathe(part, [(r-.028, -w+.030), (.001, -w+.030), (.001, -w+.020), (r-.028, -w+.020)], 'Black', 24)  # back plate
    lathe(part, [(r*.70, w-.095), (.001, w-.095), (.001, w-.107), (r*.70, w-.107)], 'Chrome', 24)  # brake disc
    part.box((w-.10, -r*.50, r*.30), (.05, .07, .11), 'Trim', .012)  # caliper
    if kind == 'steel':
        lathe(part, [(r-.022, w-.034), (r*.80, w-.044), (r*.56, w-.020), (r*.34, w-.008), (.001, w-.008), (.001, w-.022), (r*.34, w-.022), (r*.56, w-.034), (r*.80, w-.058), (r-.022, w-.048)], 'Silver', 32)
        for i in range(10): a = i*math.pi/5; part.box((w-.036, r*.80*math.cos(a), r*.80*math.sin(a)), (.016, .032, .032), 'Black', .012)
        lathe(part, [(.050, w-.010), (.046, w+.008), (.001, w+.010), (.001, w-.010)], 'Trim', 18)
    elif kind == 'cap':
        lathe(part, [(r-.012, w-.016), (r*.92, w-.002), (r*.45, w+.006), (.001, w+.008), (.001, w-.006), (r*.92, w-.018)], 'Silver', 32)
        for i in range(10): a = i*math.pi/5; part.box((w+.000, r*.70*math.cos(a), r*.70*math.sin(a)), (.012, r*.36, .030), 'Black', .010, Matrix.Rotation(a, 4, 'X'))
        lathe(part, [(.042, w+.002), (.038, w+.012), (.001, w+.013), (.001, w+.002)], 'Chrome', 18)
    else:
        n = int(kind)
        for i in range(n):
            a = i*2*math.pi/n
            for d in (-.15, .15): part.box((w-.026, r*.55*math.cos(a+d*.62), r*.55*math.sin(a+d*.62)), (.040, r*.92, .036), 'Silver', .010, Matrix.Rotation(a+d*.85, 4, 'X'))
        lathe(part, [(.072, w-.046), (.068, w-.008), (.050, w-.004), (.001, w-.004), (.001, w-.046)], 'Silver', 20); lathe(part, [(.032, w-.006), (.029, w+.002), (.001, w+.003), (.001, w-.006)], 'Trim', 16)
    for i in range(5): a = i*2*math.pi/5+.3; part.box((w-.002 if kind != 'cap' else w+.004, .058*math.cos(a), .058*math.sin(a)), (.012, .014, .014), 'Chrome' if kind != 'cap' else 'Silver', .004)


# ---------------------------------------------------------------- passenger cars
def two_box(L, W, H, zb, cowl, head, pill, rr_y, tail_y, belt, nose, tail, hw_top, wb, wr, hood=None, rise=.05, axle=None, roofdrop=.04, kind='5', ww=.185):
    """cowl / head: (y, z) of windscreen base and header; pill: black pillars (y0, y1); rr_y: end of the roof; tail_y: base of the rear window."""
    h = W/2; F = L/2; R = -F; nz, nd = nose; tz, td = tail; hz = hood or (nz+(cowl[1]-nz)*.6)
    def q(y, zb_, zs, zt, w, wt, **k): return dict(y=y, zb=zb_, zs=zs, zt=zt, wl=w*h-.012, ws=w*h, wt=wt, **k)
    S = [q(F, zb+.10, nz-.14, nz-.09, .80, .80*h-.10), q(F-.07, zb+.02, nz-.05, nz, .90, .90*h-.08), q(F-nd, zb, nz, nz+.055, .965, .965*h-.07),
         q(F-nd-(F-nd-cowl[0])*.5, zb, (nz+belt)/2, hz, .995, h-.09), q(cowl[0]+.02, zb, belt-.02, cowl[1], 1, h-.10, top='g', c=.03), q(head[0], zb, belt, head[1], 1, hw_top, side='g', c=.03)]
    for a, b in pill: S += [q(a, zb, belt+rise*.3, H-.012, 1, hw_top+.004, side='b', c=.02), q(b, zb, belt+rise*.4, H-.012, 1, hw_top+.004, side='g', c=.02)]
    S += [q(rr_y+.16, zb, belt+rise, H-roofdrop*.5, .995, hw_top-.005, c=.02), q(rr_y, zb, belt+rise, H-roofdrop, .985, hw_top-.02, top='g', c=.02),
          q(tail_y, zb, belt+rise-.01, tz, .965, .965*h-.09 if tz < belt+.2 else hw_top-.03), q(R+td, zb, min(tz-.06, belt), tz-.03, .955, .955*h-.08),
          q(R+.02, zb+.04, tz-.34, tz-.30, .93, .93*h-.10), q(R, zb+.10, zb+.34, zb+.39, .86, .86*h-.12)]
    S.sort(key=lambda k: -k['y'])
    ax = axle or (wb/2+.02, -wb/2+.02); c = Car(shell(S, 2, [(y, wr, wr+.045, h) for y in ax])); return finish(c, L, W, H, ax, wr, ww, kind)


def finish(c, L, W, H, ax, wr, ww, kind='steel'):
    c.L = L; c.W = W; c.H = H; c.ax = ax; c.wr = wr; c.ww = ww; c.kind = kind; c.track = W/2-ww/2-.012; return c


def lamps(c, z, x0, x1, h, tz=0, tx0=0, tx1=0, th=0):
    for k in (1, -1):
        a = [(x0, z-h*.42), (x1, z-h*.25), (x1+.03, z+h*.5), (x0+.05, z+h*.30)]; b = [(x0+.03, z-h*.22), (x1-.02, z-h*.10), (x1+.005, z+h*.34), (x0+.07, z+h*.18)]
        c.patch(a if k > 0 else mir(a), 'F', 'Black', t=.006, step=.04); c.patch(b if k > 0 else mir(b), 'F', 'Head', t=.013, to=c.head, step=.04)
        if th:
            c.patch(rr(k*(tx0+tx1)/2, tz, tx1-tx0, th, .025), 'R', 'Tail', t=.012, to=c.tail, step=.04)
            c.patch(rr(k*(tx0+tx1)/2-k*(tx1-tx0)*.12, tz-th*.30, (tx1-tx0)*.5, th*.14, .008), 'R', 'Reverse', t=.016)


def grille(c, z, w, h, bars=3, bar='Chrome', r=.03):
    c.patch(rr(0, z, w, h, r), 'F', 'Black', t=.006)
    for i in range(bars): c.patch(rr(0, z-h/2+(i+.5)*h/bars, w*.94, h/bars*.28, .006), 'F', bar, t=.014, step=.06)


def low(c, zf, zr, w, fog=True, rear=True):
    c.patch(rr(0, zf, w, .10, .03), 'F', 'Black', t=.006)
    if rear: c.patch(rr(0, zr, w*1.05, .12, .03), 'R', 'Trim', t=.006)
    for k in (1, -1):
        if fog: c.patch(rr(k*(w/2+.13), zf, .11, .07, .03), 'F', 'Black', t=.006); c.patch(rr(k*(w/2+.13), zf, .065, .045, .02), 'F', 'Reverse', t=.013)
        if rear: c.patch(rr(k*(w/2+.06), zr, .13, .03, .01), 'R', 'Tail', t=.011)


def bar(c, y, z, w):
    c.p.box((0, y, z+.03), (w, .26, .05), 'Black', .02); c.p.box((0, y, z+.005), (w*.6, .16, .05), 'Trim', .01)
    for k, p, n in ((-1, c.sl, 'SirenL'), (1, c.sr, 'SirenR')): p.box((k*w*.27, y, z+.105), (w*.42, .23, .11), n, .045, seg=3, taper=(.94, .8))
    c.p.box((0, y, z+.10), (w*.10, .20, .10), 'Silver', .03)


def v01():
    c = two_box(3.94, 1.695, 1.50, .19, (.93, .965), (.20, 1.43), [(-.28, -.38)], -1.42, -1.80, .90, (.74, .34), (1.02, .10), .565, 2.55, .305, rise=.07, roofdrop=.05)
    lamps(c, .72, .42, .74, .17, .86, .50, .78, .26); grille(c, .47, .86, .20, 2, 'Trim'); low(c, .33, .36, .70); c.doors(.72, -.33, -1.02, .36, .92); c.handles((-.16, -.92), .80); c.mirror(.62, .95, .80)
    c.patch(rr(0, .74, .10, .07, .03), 'F', 'Chrome', t=.012); c.plate(.45); c.plate(.70, front=False); c.wiper(.90, .7); c.paint.box((0, -1.50, 1.455), (1.0, .16, .03), 'Paint', .012)
    return c, '#C9323C'


def v02():
    c = two_box(3.395, 1.475, 1.79, .18, (1.10, 1.09), (.70, 1.72), [(-.05, -.14)], -1.50, -1.63, 1.02, (.88, .20), (1.12, .05), .61, 2.52, .285, rise=0, roofdrop=.03, axle=(1.27, -1.25), kind='cap', ww=.155, hood=.99)
    lamps(c, .80, .40, .63, .20, 1.10, .56, .67, .46); grille(c, .70, .62, .10, 2); low(c, .34, .40, .62, False); c.doors(.92, -.10, -1.24, .34, 1.02, True); c.handles((.06, -.24), .90); c.mirror(.80, 1.07, .715)
    c.both([(-1.36, .93), (-.14, .93), (-.14, .955), (-1.36, .955)], 'Trim', t=.004, deep=0); c.plate(.46, 'PlateY'); c.plate(.62, 'PlateY', False); c.wiper(1.05, .6); c.patch(rr(0, .84, .09, .07, .02), 'F', 'Chrome', t=.013)
    return c, '#E8DCC4'


def v04():
    c = two_box(4.69, 1.695, 1.86, .18, (1.52, 1.08), (.72, 1.77), [(.02, -.08), (-1.12, -1.20)], -2.10, -2.27, 1.02, (.88, .30), (1.14, .06), .66, 2.87, .325, rise=.02, roofdrop=.05, axle=(1.46, -1.41), ww=.19, hood=1.00)
    lamps(c, .84, .46, .76, .13, 1.08, .62, .78, .42); grille(c, .64, 1.02, .30, 4); low(c, .34, .40, .80); c.doors(1.14, -.03, -1.22, .34, 1.02, True); c.handles((.14, -.16), .90, 'Chrome'); c.mirror(1.02, 1.07, .81)
    c.both([(-2.0, .94), (-.10, .94), (-.10, .96), (-2.0, .96)], 'Trim', t=.004, deep=0); c.plate(.44); c.plate(.74, front=False); c.wiper(1.46, .7); c.patch(rr(0, .90, 1.0, .03, .01), 'F', 'Chrome', t=.012)
    return c, '#28324A'


def v05():
    c = two_box(4.80, 1.78, 1.46, .17, (1.02, .98), (.20, 1.39), [(-.32, -.41)], -1.02, -1.72, .90, (.76, .36), (1.00, .22), .56, 2.85, .325, rise=.05, roofdrop=.07, axle=(1.44, -1.41), ww=.20)
    lamps(c, .72, .48, .80, .14, .84, .46, .78, .13); grille(c, .58, .84, .22, 4); low(c, .31, .36, .72); c.doors(.78, -.365, -1.20, .34, .92); c.handles((-.20, -1.06), .80, 'Chrome'); c.mirror(.66, .95, .84)
    keep = Part()  # black lower half, as on every Japanese patrol car
    for f, m in zip(c.paint.f, c.paint.m):
        vs = [c.paint.v[i] for i in f]; x, y, z = (sum(v[k] for v in vs)/len(vs) for k in range(3)); dark = z < .735 and (abs(x) > .60 or abs(y) > 2.1)
        (c.p if dark else keep).add(vs, [list(range(len(f)))], 'PoliceBlack' if dark else 'Paint')
    c.paint = keep; c.patch(rr(0, .745, .07, .07, .03), 'F', 'Gold', t=.018); c.plate(.42); c.plate(.62, front=False); c.wiper(.96, .7); bar(c, -.15, 1.47, 1.08)
    return c, '#F2F3F2'


def v09():
    c = two_box(4.40, 1.695, 1.75, .18, (1.22, 1.04), (.58, 1.67), [(-.02, -.12), (-1.10, -1.18)], -1.86, -2.05, .99, (.84, .30), (1.08, .08), .62, 2.75, .31, rise=0, roofdrop=.05, axle=(1.36, -1.39), kind='cap', ww=.175, hood=.96)
    lamps(c, .80, .48, .74, .17, 1.02, .60, .76, .32); grille(c, .58, .98, .26, 5); low(c, .33, .38, .74); c.doors(.94, -.07, -1.16, .34, .99, True); c.handles((.10, -.20), .87, 'Chrome'); c.mirror(.82, 1.03, .80)
    c.both([(-1.95, .69), (1.10, .69), (1.10, .705), (-1.95, .705)], 'Gold', t=.004, deep=0); c.plate(.42, 'PlateG'); c.plate(.70, 'PlateG', False); c.wiper(1.16, .7); c.p.box((0, .30, 1.81), (.46, .15, .13), 'White', .05, seg=3)
    for y in (.378, .222): c.p.box((0, y, 1.81), (.30, .004, .06), 'Navy', 0)
    c.patch(rr(-.38, 1.14, .18, .06, .01), 'F', 'Amber', t=.012)
    return c, '#26335E'


def van(L, W, H, wr, ax):
    F = L/2
    return two_box(L, W, H, .20, (F-.40, 1.13), (F-1.06, H-.10), [(F-1.50, F-1.60), (-.62, -.70)], -F+.16, -F+.06, 1.10, (.95, .14), (1.22 if H < 2.2 else 1.35, .03), W/2-.14, 2.6, wr, rise=0, roofdrop=.03, axle=ax, kind='steel', ww=.195, hood=1.05)


def v10():
    c = van(4.695, 1.695, 1.98, .32, (1.36, -1.21)); c.both([(-2.12, 1.10), (.74, 1.10), (.74, 1.88), (-2.08, 1.88)], 'Paint', t=.006, to=c.paint, step=.10)  # closed load space
    lamps(c, .84, .46, .74, .20, 1.02, .68, .78, .44); grille(c, .84, .80, .12, 2); low(c, .40, .42, .80, False); c.doors(1.80, .80, -.60, .36, 1.10, True); c.handles((.92, .62), .96, 'Black'); c.mirror(1.78, 1.18, .80, 'Black', True)
    c.both([(-2.22, .52), (1.00, .52), (1.00, .86), (-2.22, .86)], 'Green', t=.005, deep=.004, step=.10); c.both([(-2.22, .88), (1.00, .88), (1.00, .93), (-2.22, .93)], 'Amber', t=.005, deep=.004, step=.12)
    c.both(rr(-.75, 1.46, .95, .42, .05), 'Green', t=.011, deep=.004); c.both(rr(-.75, 1.46, .55, .10, .02), 'White', t=.015, deep=.003)
    c.plate(.52, 'PlateG'); c.plate(.58, 'PlateG', False); c.wiper(1.90, .7); c.patch([(-.64, 1.28), (.64, 1.28), (.60, 1.74), (-.60, 1.74)], 'R', 'Glass', t=.006); c.line([(0, .46), (0, 1.86)], view='R')
    return c, '#F0EDE4'


def v06():
    c = van(5.60, 1.895, 2.30, .345, (1.75, -1.36)); c.both([(-2.60, 1.10), (1.16, 1.10), (1.16, 2.20), (-2.56, 2.20)], 'Paint', t=.006, to=c.paint, step=.12)
    c.both([(-2.74, .90), (2.36, .90), (2.36, 1.06), (-2.74, 1.06)], 'Red', t=.009, deep=.008, step=.10); c.both(rr(-.10, 1.50, 1.10, .46, .06), 'Glass', t=.012, deep=.006)
    c.both(rr(-1.75, 1.62, .42, .13, .01), 'Red', t=.013, deep=.006); c.both(rr(-1.75, 1.62, .13, .42, .01), 'Red', t=.014, deep=.006); c.patch([(-.80, .92), (.80, .92), (.80, 1.02), (-.80, 1.02)], 'F', 'Red', t=.005, deep=.004)
    lamps(c, .80, .50, .82, .20, 1.10, .78, .88, .50); grille(c, .64, .86, .18, 3); low(c, .40, .42, .86); c.doors(2.24, 1.22, -.72, .36, 1.10, True); c.handles((1.34, 1.04), .82, 'Black'); c.mirror(2.20, 1.20, .90, 'Black', True)
    c.plate(.46); c.plate(.56, front=False); c.wiper(2.34, .8); c.patch([(-.70, 1.30), (.70, 1.30), (.66, 1.98), (-.66, 1.98)], 'R', 'Glass', t=.006); c.line([(0, .46), (0, 2.15)], view='R'); c.patch([(-.76, 1.10), (.76, 1.10), (.76, 1.22), (-.76, 1.22)], 'R', 'Red', t=.007, deep=.004)
    bar(c, 1.45, 2.31, 1.42); c.p.box((0, -.6, 2.35), (1.0, .7, .12), 'White', .05, seg=3)
    for k, p, n in ((-1, c.sl, 'SirenL'), (1, c.sr, 'SirenR')): p.box((k*.62, -2.56, 2.34), (.22, .14, .11), n, .04)
    return c, '#F6F7F7'


# ---------------------------------------------------------------- trucks
def cab(F, W, zb, H, depth, belt, rake, wr, ax, nose=.10):
    """Cab-over: flat face, big windscreen, two doors."""
    h = W/2; B = F-depth; t = h-.10
    def q(y, zb_, zs, zt, w, wt, **k): return dict(y=y, zb=zb_, zs=zs, zt=zt, wl=w*h-.01, ws=w*h, wt=wt, **k)
    return Car(shell([q(F, zb+.08, belt-.24, belt-.19, .90, .90*h-.10), q(F-.05, zb, belt-.10, belt-.05, .965, .965*h-.08), q(F-nose, zb, belt-.02, belt+.04, .99, h-.10, top='g', c=.03), q(F-nose-rake, zb, belt, H-.06, 1, t, side='g', c=.03),
        q(F-nose-rake-.18, zb, belt, H-.005, 1, t, side='g', c=.02), q(B+.20, zb, belt, H, 1, t, c=.02), q(B+.04, zb, belt, H-.01, 1, t, c=.02), q(B, zb+.02, belt, H-.04, .985, t-.03, sharp=.5)], 2, [(ax, wr, wr+.05, h)]))


def back_lamps(c, y, x, z):
    for k in (1, -1): c.tail.box((k*x, y, z), (.15, .05, .22), 'Tail', .02); c.p.box((k*x, y, z+.17), (.15, .05, .09), 'Amber', .02)


def v03():
    F = 3.395/2; c = finish(cab(F, 1.475, .30, 1.77, 1.24, 1.04, .36, .275, 1.10), 3.395, 1.475, 1.77, (1.10, -.92), .275, .155); lamps(c, .70, .44, .64, .17); grille(c, .84, .70, .06, 1, 'Trim'); low(c, .42, 0, .62, False, False)
    c.line([(1.42, 1.04), (1.42, .60), (1.30, .42)]); c.line([(.56, .40), (.56, 1.04)]); c.handles((.70,), .92, 'Black'); c.mirror(1.34, 1.12, .71, 'Black', True); c.plate(.52, 'PlateY'); c.wiper(1.48, .6)
    c.p.box((0, -.55, .46), (.62, 2.25, .12), 'Black', .02); b = c.paint; b.box((0, -.70, .66), (1.42, 1.98, .05), 'Paint', .01)
    for k in (1, -1):
        b.box((k*.715, -.70, .80), (.035, 1.98, .27), 'Paint', .012); c.p.box((k*.60, -F+.01, .50), (.20, .05, .10), 'Black', .015); c.tail.box((k*.60, -F-.018, .505), (.17, .02, .07), 'Tail', .012); c.p.box((k*.60, -.92, .62), (.17, .62, .03), 'Black', .01)
        for i in range(4): b.box((k*.737, -1.45+i*.50, .80), (.014, .035, .25), 'Paint', .004)
    b.box((0, -F+.02, .80), (1.46, .035, .27), 'Paint', .012); b.box((0, .31, .86), (1.42, .035, .40), 'Paint', .012)
    for x in (-.68, 0, .68): c.p.tube((x, .33, .66), (x, .33, 1.56), .016, 'White')
    for z in (1.56, 1.25): c.p.tube((-.68, .33, z), (.68, .33, z), .014, 'White')
    c.p.box((-.30, -.10, .88), (.55, .50, .38), 'Card', .015); c.p.box((.30, -.16, .84), (.50, .42, .30), 'Card', .015); c.p.box((-.22, -.80, .80), (.62, .60, .22), 'BlueTarp', .06, seg=3); c.p.box((0, -F-.005, .56), (1.0, .03, .08), 'Black', .01); c.plate(.40, 'PlateY', False, -F-.02)
    return c, '#F1F2EF'


def v08():
    F = 2.875; c = finish(cab(F, 1.88, .36, 2.06, 1.45, 1.22, .30, .37, 2.02), 5.75, 1.88, 2.45, (2.02, -1.20), .37, .21); lamps(c, .72, .56, .84, .17); grille(c, .98, .92, .12, 2, 'Trim'); low(c, .46, 0, .9, False, False)
    c.line([(2.55, 1.22), (2.55, .70)]); c.line([(1.58, .50), (1.58, 1.22)]); c.handles((1.72,), 1.06, 'Black'); c.mirror(2.50, 1.36, .90, 'Black', True); c.plate(.58, 'PlateG'); c.wiper(2.68, .8); c.p.box((0, -.7, .56), (.85, 4.2, .20), 'Black', .02)
    b = Part(); b.box((0, -.42, 1.50), (1.84, 3.10, 1.56), 'Green', .16, seg=4, taper=(.92, .99)); b.box((0, -2.26, 1.46), (1.80, .98, 1.56), 'Green', .16, seg=4, taper=(.94, .60)); c.solid(b); c.p.join(b)
    c.both([(-1.92, 1.16), (1.06, 1.16), (1.06, 1.42), (-1.92, 1.42)], 'PaleGreen', t=.006, deep=.004, step=.15); c.both(rr(-.45, 1.82, 1.2, .16, .03), 'White', t=.008, deep=.004)
    for i in range(6): c.both(rr(-1.72+i*.52, 1.50, .05, 1.30, .02), 'Green', t=.026, step=.2)
    for k in (1, -1): c.p.box((k*.72, -1.20, .74), (.30, .95, .04), 'Black', .015); c.p.tube((k*.86, -2.76, 1.1), (k*.84, -2.62, 1.9), .025, 'Amber')
    c.p.box((0, -2.76, 1.02), (1.46, .10, .80), 'Black', .04); c.p.box((0, -2.78, .56), (1.62, .20, .07), 'Silver', .02); back_lamps(c, -2.80, .80, .74); c.p.box((0, -2.80, .47), (.42, .04, .26), 'Black', .01); c.plate(.44, 'PlateG', False, -2.83); bar(c, 2.02, 2.06, 1.15)
    return c, '#F3F4F1'


def v07():
    F = 2.95; c = finish(cab(F, 1.90, .36, 2.16, 2.25, 1.28, .26, .39, 2.06), 5.9, 1.90, 2.5, (2.06, -1.42), .39, .22); lamps(c, .80, .56, .84, .17); grille(c, 1.00, 1.00, .22, 4); c.p.box((0, F-.02, .50), (1.86, .20, .22), 'Chrome', .05, seg=3)
    c.line([(2.60, 1.28), (2.60, .74)]); c.line([(1.62, .50), (1.62, 2.0)]); c.line([(.80, .50), (.80, 1.28)]); c.handles((1.76, .94), 1.10, 'Chrome'); c.mirror(2.56, 1.42, .91, 'Black', True); c.plate(.50, y=F+.09); c.wiper(2.74, .8); c.patch(rr(0, 1.17, .13, .13, .05), 'F', 'Gold', t=.014)
    c.p.box((0, -.7, .56), (.85, 4.3, .20), 'Black', .02); b = Part(); b.box((0, -1.12, 1.42), (1.88, 3.60, 1.52), 'Paint', .06, seg=3); c.solid(b); c.paint.join(b)
    for v, k in (('S', 1), ('L', -1)):
        for y in (-2.28, -.02):
            c.patch(rr(y, 1.54, 1.0, 1.02, .03), v, 'Silver', t=.012, deep=.01, step=.3)
            for i in range(9): c.patch([(y-.47, 1.11+i*.105), (y+.47, 1.11+i*.105), (y+.47, 1.122+i*.105), (y-.47, 1.122+i*.105)], v, 'Trim', t=.014, deep=0, step=.5)
        c.patch(rr(-1.15, 1.54, 1.05, 1.02, .03), v, 'Trim', t=.010, deep=.01, step=.3)
        for y in (-1.45, -1.15, -.85): c.p.tube((k*.93, y, 1.28), (k*1.0, y, 1.28), .07, 'Chrome', 14); c.p.tube((k*.94, y, 1.74), (k*.965, y, 1.74), .065, 'White', 14); c.p.tube((k*.96, y, 1.74), (k*.97, y, 1.74), .050, 'Black', 14)
        c.patch([(-2.90, .78), (2.60, .78), (2.60, .90), (-2.90, .90)], v, 'White', t=.006, deep=.004, step=.15); c.p.box((k*.72, -1.42, .70), (.34, 1.0, .04), 'Black', .015); c.p.tube((k*.70, -2.94, 1.0), (k*.70, -2.94, 2.1), .02, 'Silver')
    for x in (-.42, .10): c.p.tube((x, -2.75, 2.34), (x, .55, 2.34), .028, 'Silver')
    for i in range(11): c.p.tube((-.42, -2.65+i*.31, 2.34), (.10, -2.65+i*.31, 2.34), .018, 'Silver', 8)
    c.p.box((.60, -1.1, 2.25), (.40, 2.4, .18), 'Silver', .04)
    for y in (-2.4, -1.1, .2): c.p.box((-.16, y, 2.24), (.7, .10, .14), 'Trim', .02)
    c.p.box((0, -2.935, 1.45), (1.1, .03, 1.1), 'Silver', .02); c.p.box((0, -2.95, .56), (1.8, .10, .07), 'Silver', .02); back_lamps(c, -2.93, .80, .72); c.p.box((0, -2.94, .47), (.42, .04, .26), 'Black', .01); c.plate(.44, 'PlateW', False, -2.97); bar(c, 2.05, 2.16, 1.45)
    return c, '#CE2029'


ALL = {'01_JP_Compact_Hatch': v01, '02_JP_Kei_TallWagon': v02, '03_JP_Kei_Truck': v03, '04_JP_Minivan_MPV': v04, '05_JP_Police_Crown': v05, '06_JP_Ambulance_HiMedic': v06, '07_JP_Fire_Pumper': v07, '08_JP_Garbage_Packer': v08, '09_JP_Tokyo_Taxi': v09, '10_JP_Delivery_Van': v10}


# ---------------------------------------------------------------- output
def obj(part, name, parent, loc=(0, 0, 0)):
    if not part.f: return None
    me = bpy.data.meshes.new(name); me.from_pydata(part.v, [], part.f); names = sorted(set(part.m))
    for n in names: me.materials.append(mat(n))
    for p, m in zip(me.polygons, part.m): p.material_index = names.index(m); p.use_smooth = True
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0004); bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=.0003)
    for e in bm.edges: e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0) < math.radians(38)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4]); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.parent = parent; o.location = loc; return o


def build(slug):
    c, paint = ALL[slug](); link = bpy.context.scene.collection.objects.link
    root = bpy.data.objects.new('Vehicle_'+slug, None); link(root); body = bpy.data.objects.new('Body', None); link(body); body.parent = root
    for p, n in ((c.paint, 'BodyPaint'), (c.p, 'BodyDetails'), (c.head, 'HeadLamp'), (c.tail, 'TailLamp'), (c.sl, 'SirenL'), (c.sr, 'SirenR')): obj(p, n, body)
    w = Part(); wheel(w, c.wr, c.ww, c.kind)
    for n, x, y in (('FL', -1, 0), ('FR', 1, 0), ('RL', -1, 1), ('RR', 1, 1)):
        e = bpy.data.objects.new('Wheel_'+n, None); link(e); e.parent = root; e.location = (x*c.track, c.ax[y], c.wr)
        m = Part(); m.v = [(v[0]*x, v[1]*x, v[2]) for v in w.v]; m.f = w.f; m.m = w.m; obj(m, 'Wheel_%s_Mesh' % n, e)
    # one light mesh for the distance and for parked cars
    bpy.context.view_layer.update(); far = Part(); same = {'SirenL': 'Tail', 'SirenR': 'Tail', 'Reverse': 'White', 'Trim': 'Black', 'Chrome': 'Silver', 'Tyre': 'Black'}
    for o in [o for o in root.children_recursive if o.type == 'MESH']:
        me = o.data; b = len(far.v); far.v += [tuple(o.matrix_world @ v.co) for v in me.vertices]; far.f += [tuple(i+b for i in p.vertices) for p in me.polygons]
        for p in me.polygons: n = me.materials[p.material_index].name; far.m.append(same.get(n, n))
    f = obj(far, 'Far', root); d = f.modifiers.new('d', 'DECIMATE'); d.ratio = .22; d.use_collapse_triangulate = True; bpy.context.view_layer.update()
    f.data = bpy.data.meshes.new_from_object(f.evaluated_get(bpy.context.evaluated_depsgraph_get())); f.modifiers.clear()
    def tris(o): return sum(len(p.vertices)-2 for p in o.data.polygons)
    print('CAR %-26s near %6d far %5d triangles' % (slug, sum(tris(o) for o in root.children_recursive if o.type == 'MESH' and o != f), tris(f)))
    return root, dict(id=slug, paint=paint, length=c.L, width=c.W, height=c.H, wheelRadius=c.wr)


def export(root, path):
    bpy.ops.object.select_all(action='DESELECT'); root.select_set(True)
    for o in root.children_recursive: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='Y', axis_up='Z', bake_space_transform=False, bake_anim=False, mesh_smooth_type='OFF', object_types={'EMPTY', 'MESH'})


def main():
    a = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    def opt(k): return a[a.index(k)+1] if k in a else None
    fbx, sheet = opt('--fbx'), opt('--sheet'); rear = '--rear' in a; ids = [x for x in a if x[:2].isdigit()] or list(ALL); info = []; roots = []
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for s in ids:
        key = next(k for k in ALL if k.startswith(s)); r, d = build(key); info.append(d)
        if fbx: os.makedirs(fbx, exist_ok=True); export(r, os.path.join(fbx, key+'.fbx'))
        for o in list(r.children_recursive)+[r]: o.name = key+'|'+o.name
        roots.append((r, d))
    if fbx: json.dump(info, open(os.path.join(fbx, 'vehicles.json'), 'w'), indent=1)
    if not sheet: return
    sc = bpy.context.scene; cols = min(3, len(roots)); rows = (len(roots)+cols-1)//cols
    for i, (r, d) in enumerate(roots):
        for o in r.children_recursive:
            if o.type != 'MESH': continue
            if '|Far' in o.name: o.hide_render = True
            for sl in o.material_slots:
                if sl.material.name == 'Paint':
                    m = mat('Paint').copy(); m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = rgba(d['paint']); sl.link = 'OBJECT'; sl.material = m
        r.location = ((i % cols)*7.2, -(i//cols)*6.4, 0); r.rotation_euler = (0, 0, math.radians(35 if rear else 215))
    bpy.ops.mesh.primitive_plane_add(size=200); g = bpy.context.object; m = bpy.data.materials.new('g'); m.use_nodes = True; n = m.node_tree.nodes['Principled BSDF']; n.inputs['Base Color'].default_value = (.32, .34, .36, 1); n.inputs['Roughness'].default_value = .9; g.data.materials.append(m)
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; bg = w.node_tree.nodes.get('Background') or w.node_tree.nodes.new('ShaderNodeBackground'); bg.inputs[0].default_value = (.62, .76, .95, 1); bg.inputs[1].default_value = .9
    l = bpy.data.lights.new('s', 'SUN'); l.energy = 3.2; l.angle = .05; lo = bpy.data.objects.new('s', l); lo.rotation_euler = (math.radians(42), math.radians(12), math.radians(-25)); sc.collection.objects.link(lo)
    cam = bpy.data.cameras.new('c'); co = bpy.data.objects.new('c', cam); sc.collection.objects.link(co); sc.camera = co; cam.type = 'ORTHO'
    t = Vector(((cols-1)*3.6, -(rows-1)*3.2, .9)); co.location = t+Vector((0, -30, 17)); co.rotation_euler = (t-co.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = True; sc.render.resolution_x = cols*560; sc.render.resolution_y = rows*300+60; cam.ortho_scale = max(cols*7.0, rows*3.6)
    sc.view_settings.view_transform = 'Standard'; sc.render.filepath = sheet; bpy.ops.render.render(write_still=True)


main()
