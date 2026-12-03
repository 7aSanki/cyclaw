"""
Sculpts the Cyclaw heroes (boy / girl) and their gear as signed-distance shapes, turns them into smooth skinned meshes
and writes them for Unity. Run with Maya's python (it ships numpy):
    mayapy sculpt.py <output folder>
Then in Unity: Cyclaw > Import Character Meshes.

Space: Unity axes in metres, feet at the origin, +Z forward, +X the character's right side.
"""
import json, os, sys, time
import numpy as np

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
F = np.float32

# ----------------------------------------------------------------------- skeleton (must match ChunkyCharacter.cs)
THIGH = SHIN = 0.41
ARM = 0.30
HIP_Y = 0.91                                            # rest pose: legs straight, ankles 5 cm above ground
SHX, SHY = 0.168, 0.335                                 # shoulder offset from the chest node
A = np.radians(38)
HIPS = np.array([0, HIP_Y, 0]); CHEST = HIPS + [0, .05, 0]; HEAD = CHEST + [0, .44, .005]
BONES = ['Hips', 'Chest', 'Head', 'LUpperArm', 'LForeArm', 'RUpperArm', 'RForeArm', 'LThigh', 'LShin', 'RThigh', 'RShin', 'LFoot', 'RFoot', 'Tail1', 'Tail2']
J = {}
for s, n in ((-1, 'L'), (1, 'R')):
    sh = CHEST + [SHX * s, SHY, 0]; d = np.array([np.sin(A) * s, -np.cos(A), 0])
    J[n + 'Sh'], J[n + 'El'], J[n + 'Wr'], J[n + 'Dir'] = sh, sh + d * ARM, sh + d * ARM * 2, d
    hp = HIPS + [.10 * s, -.04, 0]
    J[n + 'Hp'], J[n + 'Kn'], J[n + 'An'] = hp, hp - [0, THIGH, 0], hp - [0, THIGH + SHIN, 0]
TAIL0 = HEAD + [0, .20, -.235]; TAIL1 = TAIL0 + [0, -.13, -.075]; TAIL2 = TAIL1 + [0, -.20, -.02]
SEG = {'Hips': (HIPS + [0, -.05, 0], HIPS + [0, .04, 0]), 'Chest': (CHEST + [0, .06, 0], CHEST + [0, .36, 0]), 'Head': (HEAD + [0, .02, 0], HEAD + [0, .3, 0]),
       'LUpperArm': (J['LSh'], J['LEl']), 'LForeArm': (J['LEl'], J['LWr']), 'RUpperArm': (J['RSh'], J['REl']), 'RForeArm': (J['REl'], J['RWr']),
       'LThigh': (J['LHp'], J['LKn']), 'LShin': (J['LKn'], J['LAn']), 'RThigh': (J['RHp'], J['RKn']), 'RShin': (J['RKn'], J['RAn']),
       'LFoot': (J['LAn'], J['LAn'] + [0, -.02, .12]), 'RFoot': (J['RAn'], J['RAn'] + [0, -.02, .12]), 'Tail1': (TAIL0, TAIL1), 'Tail2': (TAIL1, TAIL2)}


# ----------------------------------------------------------------------- distance functions, p = (N,3)
def ln(v): return np.sqrt((v * v).sum(-1))
def sph(p, c, r): return ln(p - np.asarray(c, F)) - r
def ell(p, c, r):
    q = p - np.asarray(c, F); r = np.asarray(r, F); k0 = ln(q / r); k1 = ln(q / (r * r)); return k0 * (k0 - 1) / np.maximum(k1, 1e-6)
def cone(p, a, b, ra, rb, sq=None):
    """capsule whose radius blends from ra to rb; sq squashes z (z radius = r*sq)"""
    a, b = np.asarray(a, F), np.asarray(b, F); q = p - a; ab = b - a
    t = np.clip((q @ ab) / float(ab @ ab), 0, 1); v = q - t[:, None] * ab
    if sq: v = v * np.array([1, 1, 1 / sq], F)
    return ln(v) - (ra + (rb - ra) * t)
def box(p, c, h, r=0.0, R=None):
    q = p - np.asarray(c, F)
    if R is not None: q = q @ np.asarray(R, F)
    q = np.abs(q) - (np.asarray(h, F) - r); return ln(np.maximum(q, 0)) + np.minimum(q.max(-1), 0) - r
def tor(p, c, R, r, tilt=0.0, sx=1.0, sz=1.0):
    q = p - np.asarray(c, F); ca, sa = np.cos(tilt), np.sin(tilt); y = q[:, 1] * ca - q[:, 2] * sa; z = q[:, 1] * sa + q[:, 2] * ca
    return np.sqrt((np.sqrt((q[:, 0] / sx) ** 2 + (z / sz) ** 2) - R) ** 2 + y * y) - r
def su(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b + (a - b) * h - k * h * (1 - h)
def ss(a, b, k): return -su(-a, b, k)                    # a minus b
def si(a, b, k): return -su(-a, -b, k)
def mir(p): q = p.copy(); q[:, 0] = np.abs(q[:, 0]); return q
def many(p, items, k):
    d = None
    for it in items: d = it if d is None else su(d, it, k)
    return d
def lock(p, pts, r0, r1, flat=.62, k=.012):
    """hair lock: tapered strand through points, a little flat"""
    d = None; n = len(pts) - 1
    for i in range(n):
        a, b = r0 + (r1 - r0) * i / n, r0 + (r1 - r0) * (i + 1) / n; c = cone(p, pts[i], pts[i + 1], a, b); d = c if d is None else su(d, c, k)
    return d


# ----------------------------------------------------------------------- body parts. every part: (slot, fn, (lo, hi), bones, voxel)
SLOT = dict(skin=0, hair=1, top=2, trim=3, bottom=4, shoes=5, sole=6, socks=7, ink=8, bag=9, bagtrim=10, gear=11, geartrim=12, hair2=13)
ARMS = {'L': ('LUpperArm', 'LForeArm'), 'R': ('RUpperArm', 'RForeArm')}; LEGS = {'L': ('LThigh', 'LShin'), 'R': ('RThigh', 'RShin')}
H = HEAD


def head_parts(girl):
    def skull(p):
        q = p - H.astype(F); m = mir(q)
        d = ell(q, (0, .205, -.005), (.178, .182, .178)); d = su(d, ell(q, (0, .125, .028), (.150 if girl else .155, .108, .138)), .07)
        d = su(d, ell(m, (.075, .105, .085), (.062, .052, .055)), .05)                        # cheeks
        d = su(d, ell(q, (0, .040, .085), (.052, .034, .042)), .05)                           # chin
        d = ss(d, ell(m, (.073, .178, .205), (.052, .050, .035)), .04)                        # soft eye sockets
        d = su(d, ell(q, (0, .118, .176), (.017, .015, .020)), .022)                          # nose
        e = ell(m, (.180, .140, -.005), (.028, .044, .030)); e = ss(e, ell(m, (.206, .142, .010), (.016, .026, .016)), .012); d = su(d, e, .015)
        return su(d, cone(q, (0, -.09, -.012), (0, .06, -.005), .060, .054), .03)
    yield 'skin', skull, (H + [-.23, -.12, -.21], H + [.23, .40, .22]), ('Head', 'Chest'), .0068


def hair_parts(girl, helmet):
    clip = lambda q, d: np.maximum(d, (q[:, 1] - (.262 + .28 * q[:, 2]))) if helmet else d      # keep only what shows under the helmet rim

    def boy(p):
        q = p - H.astype(F); d = ell(q, (0, .228, -.020), (.196, .188, .196))
        d = ss(d, ell(q, (0, .095, .165), (.168, .168, .150)), .02); d = np.maximum(d, -(q[:, 1] - .045))
        L = []
        for x0, y0, x1, y1, x2, y2, r in ((-.135, .345, -.165, .27, -.150, .205, .042), (-.075, .375, -.100, .300, -.068, .232, .046), (-.005, .385, -.025, .312, .012, .244, .046), (.065, .372, .060, .300, .098, .238, .044), (.130, .340, .150, .272, .168, .214, .038)):
            z = lambda x, y: .205 - .62 * abs(x) ** 1.5 - max(0, y - .28) * .9
            L.append(lock(q, [(x0, y0, z(x0, y0) - .04), (x1, y1, z(x1, y1) - .006), (x2, y2, z(x2, y2) - .006)], r, .007))
        for s in (-1, 1):
            L += [lock(q, [(.168 * s, .27, .055), (.190 * s, .19, .052), (.183 * s, .115, .060)], .036, .006), lock(q, [(.178 * s, .25, -.03), (.205 * s, .16, -.045), (.196 * s, .075, -.052)], .044, .008), lock(q, [(.130 * s, .20, -.13), (.160 * s, .10, -.150), (.140 * s, .015, -.160)], .050, .008)]
        L += [lock(q, [(x, .20, -.16), (x * 1.1, .09, -.192), (x * .9, -.005, -.180)], .052, .008) for x in (-.055, .055)]
        if not helmet:                                                                         # tousled crown
            for x, y, z, X, Y, Z in ((0, .37, .07, .03, .452, .115), (-.07, .375, .03, -.11, .450, .060), (.08, .37, .02, .135, .438, .035), (-.02, .39, -.04, -.03, .468, -.035), (.06, .365, -.09, .10, .435, -.130), (-.08, .35, -.10, -.135, .412, -.135), (0, .33, -.15, .01, .390, -.215), (.13, .30, -.06, .200, .352, -.085), (-.14, .30, -.04, -.208, .350, -.060)):
                L.append(lock(q, [(x, y - .03, z), ((x + X) / 2, (y + Y) / 2 + .006, (z + Z) / 2), (X, Y, Z)], .058, .009))
        return clip(q, su(d, many(q, L, .010), .022))

    def girlh(p):
        q = p - H.astype(F); d = ell(q, (0, .226, -.018), (.197, .188, .196))
        d = ss(d, ell(q, (0, .080, .170), (.160, .182, .155)), .02); d = np.maximum(d, -(q[:, 1] - .055))
        L = []; z = lambda x, y: .206 - .60 * abs(x) ** 1.5 - max(0, y - .28) * .9
        for x0, y0, x1, y1, x2, y2, r in ((.075, .372, .020, .318, -.050, .250, .050), (.080, .368, -.030, .312, -.112, .232, .048), (.085, .360, -.070, .302, -.158, .205, .044), (.095, .362, .110, .300, .150, .228, .046), (.085, .370, .075, .308, .095, .248, .040)):
            L.append(lock(q, [(x0, y0, z(x0, y0) - .04), (x1, y1, z(x1, y1) - .004), (x2, y2, z(x2, y2) - .004)], r, .008))
        for s in (-1, 1):                                                                      # long face-framing locks
            L += [lock(q, [(.168 * s, .25, .068), (.193 * s, .16, .078), (.180 * s, .060, .088), (.160 * s, -.030, .080)], .034, .007), lock(q, [(.182 * s, .24, -.01), (.206 * s, .15, -.020), (.196 * s, .07, -.035)], .042, .010), lock(q, [(.13 * s, .18, -.13), (.140 * s, .085, -.150), (.085 * s, .045, -.165)], .056, .016)]
        return clip(q, su(d, many(q, L, .010), .022))
    yield 'hair', girlh if girl else boy, (H + [-.27, -.08, -.28], H + [.27, .52, .26]), ('Head',), .0068
    if girl:                                                                                   # ponytail, swings on its own two bones
        t0, t1, t2 = TAIL0, TAIL1, TAIL2
        def tail(p):
            d = cone(p, t0 + [0, -.015, .055], t0 + [0, .012, -.012], .034, .046); d = su(d, cone(p, t0 + [0, .012, -.012], t1, .046, .066), .03); d = su(d, cone(p, t1, t2, .066, .010), .03)
            for x, r in ((-.034, .036), (.036, .034)): d = su(d, lock(p, [t0 + [x * .5, 0, -.02], t1 + [x, 0, -.012], t2 + [x * 1.1, .045, -.012]], r, .006), .012)
            return d
        yield 'hair', tail, (t2 + [-.12, -.05, -.13], t0 + [.12, .09, .13]), ('Tail1', 'Tail2', 'Head'), .0068
        yield 'trim', lambda p: tor(p, t0 + [0, -.002, .016], .034, .017, np.radians(64)), (t0 - .08, t0 + .08), ('Tail1',), .0055


def body_parts(girl):
    w = .90 if girl else 1.0

    # ------------------------------------------------- hands: relaxed grip, thumb forward
    for n, s in (('L', -1), ('R', 1)):
        d, wr = J[n + 'Dir'], J[n + 'Wr']; fw = np.array([0, 0, 1.0]); md = np.cross(d, -fw) * (1 if n == 'L' else -1) * 1.0
        md = np.array([-s * np.cos(A), -np.sin(A), 0])                                          # towards the body
        P = lambda a, b, c, d=d, md=md, wr=wr: wr + d * a + fw * b + md * c
        def hand(p, P=P):
            h = cone(p, P(-.06, 0, 0), P(.012, 0, 0), .035, .034); h = su(h, cone(p, P(.032, -.018, .004), P(.032, .022, .004), .035, .036), .02)
            for k, (b, L) in enumerate(((.036, .050), (.012, .056), (-.012, .054), (-.034, .044))):
                h = su(h, cone(p, P(.055, b, 0), P(.055 + L * .62, b * .95, .012), .0165, .0155), .008); h = su(h, cone(p, P(.055 + L * .62, b * .95, .012), P(.050 + L * .70, b * .9, .040), .0155, .0135), .006)
            h = su(h, cone(p, P(.015, .040, .012), P(.048, .062, .026), .0175, .0150), .012); return su(h, cone(p, P(.048, .062, .026), P(.078, .052, .038), .0150, .0125), .006)
        c = P(.04, 0, 0); yield 'skin', hand, (c - .14, c + .14), (n + 'ForeArm',), .0055

    # ------------------------------------------------- top
    y0 = HIPS[1]; cz = CHEST
    def torso(p):
        q = p.copy(); q[:, 2] = q[:, 2] / (.80 if not girl else .78)
        a = cone(q, (0, y0 + .035, 0), (0, y0 + .13, 0), .168 * w, .160 * w); a = su(a, cone(q, (0, y0 + .13, 0), (0, y0 + .30, .004), .155 * w, .150 * w), .05)
        m = mir(p); a = su(a, ell(m, (.085 * w, y0 + .335, -.002), (.098, .062, .092)), .05)
        return su(a, cone(p, (0, y0 + .33, -.01), (0, y0 + .405, -.012), .085, .070), .04)
    def sleeves(p):
        m = mir(p); s, e, k = J['RSh'], J['REl'], J['RWr']; dd = J['RDir']
        a = cone(m, s + [-.012, -.004, 0], e, .078 if not girl else .070, .066 if not girl else .058); a = su(a, cone(m, e, k - dd * .035, .066 if not girl else .058, .058 if not girl else .052), .02)
        t = (m - s) @ dd; fold = np.sin(t * 74 + m[:, 2] * 26) * .0042 * np.exp(-((t - .30) / .075) ** 2) + np.sin(t * 95) * .0032 * np.exp(-((t - .515) / .04) ** 2); return a + fold
    def top(p):
        a = su(torso(p), sleeves(p), .035); t = p[:, 1] - y0
        a = a + np.sin(t * 88 + p[:, 0] * 22) * .0036 * np.exp(-((t - .075) / .045) ** 2)
        if not girl: return np.maximum(a, -(p[:, 1] - (y0 - .035)))
        return np.maximum(a, -(p[:, 1] - (y0 + .020)))                                          # cropped jacket
    lo, hi = np.array([-.62, y0 - .10, -.21]), np.array([.62, y0 + .47, .21])
    yield 'top', top, (lo, hi), ('Hips', 'Chest', 'LUpperArm', 'LForeArm', 'RUpperArm', 'RForeArm'), .0082
    hem = y0 - .035 if not girl else y0 + .020
    yield 'trim', lambda p: np.maximum(torso(p) - (.009 if girl else .020), np.abs(p[:, 1] - hem - .012) - .020) + np.sin(np.arctan2(p[:, 0], p[:, 2]) * 46) * .0014, (np.array([-.22, hem - .03, -.19]), np.array([.22, hem + .05, .19])), ('Hips', 'Chest'), .0062
    def cuffs(p):
        m = mir(p); k, dd = J['RWr'], J['RDir']; t = (m - k) @ dd; return np.maximum(cone(m, k - dd * .05, k, .050, .047), np.abs(t + .020) - .022) + np.cos(np.arctan2(m[:, 2], (m - k) @ np.array([np.cos(A), np.sin(A), 0])) * 16) * .0012
    yield 'trim', cuffs, (np.array([-.62, J['RWr'][1] - .08, -.08]), np.array([.62, J['RWr'][1] + .12, .08])), ('LForeArm', 'RForeArm'), .006

    if not girl:                                                                                # ---- hoodie
        def hood(p):
            a = tor(p, (0, y0 + .418, -.020), .098, .042, np.radians(-20), 1.08, 1.0); a = su(a, ell(p, (0, y0 + .375, -.118), (.128, .095, .062)), .045)
            return ss(a, ell(p, (0, y0 + .470, -.068), (.088, .085, .052)), .022)
        yield 'top', hood, (np.array([-.2, y0 + .25, -.22]), np.array([.2, y0 + .52, .14])), ('Chest',), .0072
        yield 'trim', lambda p: np.maximum(torso(p) - .007, np.abs(p[:, 1] - (y0 + .215)) - .026), (np.array([-.19, y0 + .17, -.18]), np.array([.19, y0 + .26, .18])), ('Chest',), .0062      # chest band
        def pocket(p): return np.maximum(torso(p) - .012, np.maximum(box(p, (0, y0 + .072, .15), (.098, .048, .08), .02), np.abs(p[:, 0]) * .75 + (p[:, 1] - y0 - .075) * .8 - .092))
        yield 'top', pocket, (np.array([-.14, y0 + .01, .05]), np.array([.14, y0 + .15, .19])), ('Hips', 'Chest'), .0062
        def strings(p): m = mir(p); a = cone(m, (.030, y0 + .375, .098), (.040, y0 + .30, .132), .0075, .0075); a = su(a, cone(m, (.040, y0 + .30, .132), (.037, y0 + .245, .137), .0075, .0075), .004); return su(a, cone(m, (.037, y0 + .245, .137), (.037, y0 + .222, .138), .0105, .0105), .003)
        yield 'sole', strings, (np.array([-.08, y0 + .19, .06]), np.array([.08, y0 + .42, .17])), ('Chest',), .0045
    else:                                                                                       # ---- sporty jacket: stand collar, zip, colour-block yoke
        def collar(p): a = np.abs(cone(p, (0, y0 + .37, -.012), (0, y0 + .452, -.004), .080, .086)) - .0105; a = np.maximum(a, np.abs(p[:, 1] - (y0 + .418)) - .036); return ss(a, box(p, (0, y0 + .45, .11), (.016, .07, .07)), .01)
        yield 'trim', collar, (np.array([-.13, y0 + .35, -.13]), np.array([.13, y0 + .49, .13])), ('Chest', 'Head'), .0058
        yield 'trim', lambda p: np.maximum(np.maximum(su(torso(p), sleeves(p), .035) - .0065, -(p[:, 1] - (y0 + .262 - np.abs(p[:, 0]) * .10))), np.abs(p[:, 0]) - .262), (np.array([-.29, y0 + .19, -.19]), np.array([.29, y0 + .46, .19])), ('Chest', 'LUpperArm', 'RUpperArm'), .0066
        yield 'sole', lambda p: np.maximum(torso(p) - .0125, np.maximum(np.abs(p[:, 0]) - .0080, .02 - p[:, 2])), (np.array([-.03, y0 + .02, .05]), np.array([.03, y0 + .40, .19])), ('Hips', 'Chest'), .0045
        yield 'sole', lambda p: np.maximum(np.maximum(sleeves(p) - .0062, np.abs(p[:, 2] + .004) - .012), .265 - np.abs(p[:, 0])) , (np.array([-.62, y0 - .10, -.05]), np.array([.62, y0 + .33, .05])), ('LUpperArm', 'LForeArm', 'RUpperArm', 'RForeArm'), .0058
        yield 'socks', lambda p: np.maximum(torso(p) + .012, np.abs(p[:, 1] - (y0 - .005)) - .05), (np.array([-.2, y0 - .07, -.17]), np.array([.2, y0 + .06, .17])), ('Hips', 'Chest'), .0075          # shirt under the crop

    # ------------------------------------------------- shorts
    kn = .205 if not girl else .115                                                             # leg length below the hip joint
    def shorts(p):
        m = mir(p); hp = J['RHp']; a = cone(m, hp + [-.004, .012, 0], hp + [.010, -kn, .004], .104 if not girl else .100, .100 if not girl else .104)
        a = su(a, ell(p, (0, y0 - .03, -.004), (.168 * w + .012, .105, .128)), .035); t = p[:, 1] - hp[1]
        a = a + np.sin(t * 70 + m[:, 2] * 34) * .0035 * np.exp(-((t + .05) / .05) ** 2); a = np.maximum(a, -(p[:, 1] - (hp[1] - kn)))
        return ss(np.maximum(a, p[:, 1] - (y0 + (.045 if girl else -.018))), cone(m, hp + [.010, -kn - .06, .004], hp + [.008, -kn + .022, .004], .088 if not girl else .092, .080), .006)
    yield 'bottom', shorts, (np.array([-.25, J['RHp'][1] - kn - .03, -.18]), np.array([.25, y0 + .07, .18])), ('Hips', 'LThigh', 'RThigh'), .0078
    def stripe(p): m = mir(p); hp = J['RHp']; return np.maximum(np.maximum(shorts(p) - .0060, np.abs(m[:, 2] - .004) - .016), np.maximum(-(m[:, 0] - .150), p[:, 1] - (y0 - .06)))
    yield 'trim', stripe, (np.array([-.24, J['RHp'][1] - kn - .01, -.04]), np.array([.24, y0 - .04, .05])), ('Hips', 'LThigh', 'RThigh'), .0056

    # ------------------------------------------------- legs
    def legs(p):
        m = mir(p); hp, k, a = J['RHp'], J['RKn'], J['RAn']; t = .90 if girl else 1.0
        d = cone(m, hp, k + [0, .02, .004], .074 * t, .052 * t); d = su(d, ell(m, k + [0, 0, .010], (.050 * t, .056, .052 * t)), .025); d = su(d, cone(m, k, a + [0, .06, -.004], .049 * t, .036 * t), .02)
        return su(d, ell(m, k + [.002, -.115, -.016], (.050 * t, .095, .050 * t)), .03)
    bb = (np.array([-.20, J['RAn'][1] + .02, -.12]), np.array([.20, J['RHp'][1] + .02, .12])); allb = ('LThigh', 'LShin', 'RThigh', 'RShin', 'LFoot', 'RFoot')
    if girl: yield 'socks', legs, bb, allb, .0078                                               # sports tights
    else:
        yield 'skin', lambda p: np.maximum(legs(p), -(p[:, 1] - .17)), bb, allb, .0078
        yield 'socks', lambda p: np.maximum(legs(p) - .0075, p[:, 1] - .205) + np.where(p[:, 1] > .172, np.sin(np.arctan2(p[:, 2], np.abs(p[:, 0]) - .1) * 18) * .0012, 0), (np.array([-.17, .03, -.10]), np.array([.17, .225, .10])), ('LShin', 'RShin', 'LFoot', 'RFoot'), .006

    # ------------------------------------------------- high-top trainers
    def shoe(p):
        m = mir(p); c = np.array([.102, 0, 0]); d = ell(m, c + [.003, .048, .128], (.058, .048, .085)); d = su(d, ell(m, c + [0, .058, -.006], (.049, .056, .066)), .05)
        d = su(d, cone(m, c + [0, .06, -.004], c + [0, .118, -.006], .050, .050), .035); d = su(d, cone(m, c + [0, .085, .045], c + [0, .112, .012], .036, .040), .03)
        d = np.maximum(d, p[:, 1] - .142); return ss(d, cone(m, c + [0, .12, -.006], c + [0, .2, -.006], .040, .044), .006)
    sb = (np.array([-.19, -.01, -.10]), np.array([.19, .16, .24])); fb = ('LFoot', 'RFoot', 'LShin', 'RShin')
    yield 'shoes', shoe, sb, fb, .0062
    def foot2(m): c = np.array([.102, 0, 0]); q = m.copy(); q[:, 1] = 0; return su(ell(q, c + [.003, 0, .128], (.064, .064, .090)), ell(q, c + [0, 0, -.006], (.054, .054, .072)), .07)
    yield 'sole', lambda p: np.maximum(foot2(mir(p)), np.abs(p[:, 1] - .016) - .016) - .003, sb, ('LFoot', 'RFoot'), .006
    yield 'sole', lambda p: np.maximum(shoe(p) - .0070, np.maximum(-(p[:, 2] - .158 + (p[:, 1] - .03) * .55), p[:, 1] - .062)), sb, ('LFoot', 'RFoot'), .0058                                           # toe cap
    def swoosh(p): m = mir(p); return np.maximum(shoe(p) - .0062, np.minimum(np.abs(m[:, 2] - .030 - (m[:, 1] - .05) * .5), np.abs(m[:, 2] - .062 - (m[:, 1] - .05) * .5)) - .0085)
    yield 'trim', lambda p: np.maximum(np.maximum(swoosh(p), p[:, 1] - .092), -(p[:, 1] - .03)), sb, ('LFoot', 'RFoot'), .0052
    def laces(p): m = mir(p); d = None; return many(m, [cone(m, (.102 - .026, .092 + i * .0085, .078 - i * .020), (.102 + .026, .092 + i * .0085, .078 - i * .020), .0062, .0062) for i in range(3)], .001)
    yield 'sole', laces, sb, ('LFoot', 'RFoot'), .0045
    yield 'trim', lambda p: np.maximum(np.maximum(shoe(p) - .0065, np.abs(p[:, 1] - .132) - .011), -cone(mir(p), (.102, .10, -.006), (.102, .2, -.006), .036, .040)), sb, fb, .0055


# ----------------------------------------------------------------------- gear, rigid on one bone
def helmet():
    c = np.array([0, .262, -.012]); rim = lambda q: -(q[:, 1] - (.232 + .30 * q[:, 2] + 1.1 * np.maximum(0, np.abs(q[:, 0]) - .15) * np.clip(1 - np.abs(q[:, 2] + .02) / .12, 0, 1) * -1.0))
    out = lambda q: ell(q, c, (.222, .192, .252))
    def vents(q):
        m = mir(q); v = many(m, [cone(m, (.000, .46, .13), (.000, .48, -.02), .020, .022), cone(m, (.078, .43, .16), (.088, .46, -.01), .020, .023), cone(m, (.145, .37, .13), (.162, .39, -.03), .017, .021), cone(m, (.060, .45, -.09), (.052, .39, -.20), .022, .019), cone(m, (.140, .38, -.10), (.118, .31, -.19), .020, .017)], .001); return v
    def shell(p): q = p - H.astype(F); d = np.maximum(out(q), rim(q)) - .004; d = ss(d, vents(q), .012); return np.maximum(d, -ell(q, c - [0, .004, 0], (.206, .178, .236)))
    bb = (H + [-.25, .12, -.29], H + [.25, .50, .33])
    yield 'gear', shell, bb, ('Head',), .0066
    yield 'ink', lambda p: np.maximum(ell(p - H.astype(F), c, (.211, .182, .241)), rim(p - H.astype(F)) + .004), bb, ('Head',), .0085
    def ridge(p): q = p - H.astype(F); return np.maximum(np.maximum(out(q) - .0105, rim(q) + .012), np.minimum(np.abs(np.abs(q[:, 0]) - .042 - .02 * np.abs(q[:, 2])) - .0095, 9))
    yield 'geartrim', ridge, bb, ('Head',), .0058
    def rimband(p): q = p - H.astype(F); return np.maximum(np.maximum(out(q) - .0105, np.abs(rim(q)) - .0110), -ell(q, c - [0, .004, 0], (.200, .174, .230)))
    yield 'geartrim', rimband, bb, ('Head',), .0062
    def visor(p): q = p - H.astype(F); y = .318 - (q[:, 2] - .20) * .42 - q[:, 0] ** 2 * 2.2; return np.maximum(np.abs(q[:, 1] - y) - .0065, np.maximum(ell(q * np.array([1, 0, 1], F), (0, 0, .150), (.165, 1, .165)), -(q[:, 2] - .185))) - .002
    yield 'geartrim', visor, bb, ('Head',), .0055
    def strap(p): q = p - H.astype(F); m = mir(q); return many(m, [cone(m, (.196, .225, .045), (.172, .055, .035), .0075, .0075), cone(m, (.172, .055, .035), (.058, -.004, .078), .0075, .0075), cone(m, (.058, -.004, .078), (0, -.002, .092), .0075, .0085), cone(m, (.194, .200, -.07), (.176, .075, .028), .0070, .0070)], .004)
    yield 'ink', strap, (H + [-.23, -.03, -.10], H + [.23, .26, .13]), ('Head',), .005


def cap(kind):
    q0 = H.astype(F)
    if kind == 'yellow':                                                                        # school hat
        yield 'gear', lambda p: np.maximum(ell(p - q0, (0, .250, -.015), (.222, .205, .224)), -(p[:, 1] - H[1] - .245)), (H + [-.25, .22, -.26], H + [.25, .48, .24]), ('Head',), .008
        yield 'gear', lambda p: np.maximum(np.abs((p - q0)[:, 1] - .252 + ((p - q0)[:, 0] ** 2 + ((p - q0)[:, 2] + .01) ** 2) * .9 - .03) - .006, ln((p - q0)[:, [0, 2]] + np.array([0, .012], F)) - .300) - .003, (H + [-.32, .16, -.33], H + [.32, .31, .31]), ('Head',), .0075
        yield 'geartrim', lambda p: np.maximum(np.abs(ell(p - q0, (0, .250, -.015), (.222, .205, .224)) - .002) - .006, np.abs((p - q0)[:, 1] - .275) - .016), (H + [-.25, .24, -.26], H + [.25, .32, .24]), ('Head',), .0065
    elif kind == 'police':
        yield 'gear', lambda p: su(np.maximum(ell(p - q0, (0, .300, -.01), (.212, .30, .216)), np.abs((p - q0)[:, 1] - .292) - .035), box(p - q0, (0, .368, .0), (.255, .030, .255), .03) + (ln((p - q0)[:, [0, 2]]) > .262) * 1.0 * np.maximum(ln((p - q0)[:, [0, 2]]) - .262, 0), .03), (H + [-.30, .22, -.30], H + [.30, .43, .30]), ('Head',), .0085
        yield 'ink', lambda p: np.maximum(np.abs((p - q0)[:, 1] - .262 + ((p - q0)[:, 2] - .20) * .55) - .006, np.maximum(ell((p - q0) * np.array([1, 0, 1], F), (0, 0, .165), (.165, 1, .135)), -((p - q0)[:, 2] - .19))) - .002, (H + [-.2, .14, .14], H + [.2, .32, .34]), ('Head',), .0058
        yield 'geartrim', lambda p: np.minimum(ell(p - q0, (0, .318, .214), (.026, .032, .014)), np.maximum(np.abs(ell(p - q0, (0, .300, -.01), (.212, .30, .216)) - .003) - .006, np.maximum(np.abs((p - q0)[:, 1] - .272) - .008, -(p - q0)[:, 2]))), (H + [-.25, .25, -.02], H + [.25, .37, .25]), ('Head',), .0055
    else:
        yield 'gear', lambda p: np.maximum(ell(p - q0, (0, .245, -.018), (.214, .200, .216)), -((p - q0)[:, 1] - (.235 + .10 * (p - q0)[:, 2]))) + np.sin(np.arctan2((p - q0)[:, 0], (p - q0)[:, 2]) * 40) * .0016, (H + [-.25, .18, -.26], H + [.25, .48, .24]), ('Head',), .0078
        yield 'geartrim', lambda p: np.maximum(np.abs(ell(p - q0, (0, .245, -.018), (.214, .200, .216)) - .004) - .013, np.abs((p - q0)[:, 1] - (.258 + .10 * (p - q0)[:, 2])) - .026), (H + [-.25, .18, -.26], H + [.25, .34, .24]), ('Head',), .0072
        yield 'geartrim', lambda p: sph(p - q0, (0, .462, -.02), .045) + np.sin((p * 210).sum(-1)) * .003, (H + [-.07, .40, -.09], H + [.07, .52, .05]), ('Head',), .007


def make_torso(w, girl):
    y0 = HIPS[1]
    def torso(p):
        q = p.copy(); q[:, 2] = q[:, 2] / (.80 if not girl else .78)
        a = cone(q, (0, y0 + .035, 0), (0, y0 + .13, 0), .168 * w, .160 * w); a = su(a, cone(q, (0, y0 + .13, 0), (0, y0 + .30, .004), .155 * w, .150 * w), .05)
        m = mir(p); a = su(a, ell(m, (.085 * w, y0 + .335, -.002), (.098, .062, .092)), .05)
        return su(a, cone(p, (0, y0 + .33, -.01), (0, y0 + .405, -.012), .085, .070), .04)
    return torso
torso_boy, torso_girl = make_torso(1.0, False), make_torso(.90, True)


def bag(girl):
    c = CHEST + [0, .20, -.205]
    yield 'bag', lambda p: su(box(p, c, (.128, .165, .066), .05), ell(p, c + [0, .135, -.004], (.120, .062, .068)), .03), (c - .24, c + .24), ('Chest',), .0078
    yield 'bag', lambda p: box(p, c + [0, -.068, -.066], (.094, .062, .030), .024), (c + [-.13, -.16, -.12], c + [.13, .02, .0]), ('Chest',), .0066
    yield 'bagtrim', lambda p: np.maximum(np.abs(box(p, c, (.128, .165, .066), .05) - .001) - .0065, np.abs(p[:, 1] - (c[1] + .062) + np.abs(p[:, 0]) * .10) - .012), (c - .22, c + .22), ('Chest',), .0058
    yield 'bagtrim', lambda p: np.maximum(tor(p, c + [0, .190, .004], .030, .0085, np.radians(90)), -(p[:, 1] - c[1] - .18)), (c + [-.06, .16, -.04], c + [.06, .25, .05]), ('Chest',), .0048
    yield 'sole', lambda p: np.maximum(sph(p, c + [.052, -.060, -.098], .026), np.abs(p[:, 2] - (c[2] - .098)) - .006) - .002, (c + [.01, -.1, -.12], c + [.10, -.02, -.07]), ('Chest',), .0048
    tr = torso_boy if not girl else torso_girl
    def straps(p):
        m = mir(p); t = p[:, 1] - HIP_Y; x = .098 + np.clip(.22 - t, 0, 1) * .28
        return np.maximum(np.maximum(su(tr(p), cone(m, (.085, HIP_Y + .36, 0), (.12, HIP_Y + .35, 0), .075, .072), .03) - .0135, np.abs(m[:, 0] - x) - .0185), .075 - t)
    yield 'bagtrim', straps, (np.array([-.19, HIP_Y + .05, -.20]), np.array([.19, HIP_Y + .48, .20])), ('Chest',), .0062
    yield 'sole', lambda p: np.maximum(np.maximum(straps(p) - .004, np.abs(p[:, 1] - HIP_Y - .165) - .010), .03 - p[:, 2]), (np.array([-.19, HIP_Y + .13, .02]), np.array([.19, HIP_Y + .20, .20])), ('Chest',), .0050


def randoseru():
    c = CHEST + [0, .20, -.215]
    yield 'bag', lambda p: box(p, c, (.135, .165, .080), .030), (c - .22, c + .22), ('Chest',), .0085
    yield 'bag', lambda p: np.maximum(box(p, c + [0, .010, -.012], (.140, .175, .088), .045), -(p[:, 1] - c[1] + .105)), (c - .24, c + .24), ('Chest',), .0085
    yield 'bagtrim', lambda p: np.minimum(box(p, c + [0, -.105, -.094], (.022, .020, .010), .006), box(p, c + [0, .176, .02], (.036, .010, .012), .006)), (c - .22, c + .22), ('Chest',), .0055


# ----------------------------------------------------------------------- meshing
def nets(fn, lo, hi, h):
    lo = np.asarray(lo, float) - h * 1.5; n = np.ceil((np.asarray(hi) + h * 1.5 - lo) / h).astype(int) + 1
    ax = [lo[i] + h * np.arange(n[i]) for i in range(3)]; V = np.empty(n, F)
    Y, Z = np.meshgrid(ax[1], ax[2], indexing='ij'); base = np.stack([np.zeros_like(Y), Y, Z], -1).reshape(-1, 3).astype(F)
    for i in range(n[0]): base[:, 0] = ax[0][i]; V[i] = fn(base).reshape(n[1], n[2])
    S = V < 0; c = np.zeros(n - 1, bool); e = np.ones(n - 1, bool); corners = [(a, b, d) for a in (0, 1) for b in (0, 1) for d in (0, 1)]
    sl = lambda o: tuple(slice(o[i], n[i] - 1 + o[i]) for i in range(3))
    for o in corners: c |= S[sl(o)]; e &= S[sl(o)]
    act = c & ~e; idx = -np.ones(n - 1, int); cells = np.argwhere(act); idx[act] = np.arange(len(cells))
    if not len(cells): raise RuntimeError('empty part')
    acc = np.zeros((len(cells), 3)); cnt = np.zeros(len(cells))
    for a in range(3):
        for o in corners:
            if o[a]: continue
            p0 = cells + o; p1 = p0.copy(); p1[:, a] += 1; v0, v1 = V[tuple(p0.T)], V[tuple(p1.T)]; m = (v0 < 0) != (v1 < 0); t = np.where(m, v0 / np.where(m, v0 - v1, 1), 0)
            q = np.asarray(o, float)[None].repeat(len(cells), 0); q[:, a] += t; acc[m] += q[m]; cnt[m] += 1
    P = lo + h * (cells + acc / cnt[:, None]); quads = []
    for a in range(3):
        b, d = (a + 1) % 3, (a + 2) % 3; s0 = [slice(None)] * 3; s1 = [slice(None)] * 3; s0[a] = slice(0, n[a] - 1); s1[a] = slice(1, n[a]); A0, A1 = S[tuple(s0)], S[tuple(s1)]
        E = np.argwhere(A0 != A1); E = E[(E[:, b] > 0) & (E[:, d] > 0) & (E[:, b] < n[b] - 1) & (E[:, d] < n[d] - 1)]; f = A0[tuple(E.T)]
        def ce(i, j): k = E.copy(); k[:, b] -= i; k[:, d] -= j; return idx[tuple(k.T)]
        q = np.stack([ce(1, 1), ce(0, 1), ce(0, 0), ce(1, 0)], 1); q[~f] = q[~f][:, ::-1]; quads.append(q)
    Q = np.concatenate(quads); Q = Q[(Q >= 0).all(1)]
    # pull vertices onto the true surface and take normals from the field
    g = lambda p, e: np.stack([fn((p + np.eye(3)[i] * e).astype(F)) - fn((p - np.eye(3)[i] * e).astype(F)) for i in range(3)], 1) / (2 * e)
    for _ in range(3):
        G = g(P, h * .5); L = np.maximum((G * G).sum(1), .05); P = P - np.clip(fn(P.astype(F)) / L, -h * .45, h * .45)[:, None] * G
    G = g(P, h * .7); N = G / np.maximum(ln(G), 1e-6)[:, None]
    tri = np.concatenate([Q[:, [0, 1, 2]], Q[:, [0, 2, 3]]]); fnm = np.cross(P[tri[:, 1]] - P[tri[:, 0]], P[tri[:, 2]] - P[tri[:, 0]]); flip = (fnm * N[tri].mean(1)).sum(1) < 0
    return P, N, tri if flip.mean() < .5 else tri[:, ::-1]


def weights(P, names):
    D = []
    for b in names:
        a, e = SEG[b]; ab = e - a; t = np.clip((P - a) @ ab / (ab @ ab), 0, 1); D.append(ln(P - a - t[:, None] * ab))
    D = np.stack(D, 1); W = 1 / (D + .012) ** 6
    if 'Chest' in names and any('Arm' in n for n in names):                                     # sleeves must not pull the ribs
        for s, n in ((-1, 'LUpperArm'), (1, 'RUpperArm')):
            if n in names: W[:, names.index(n)] *= (lambda t: t * t * (3 - 2 * t))(np.clip((P[:, 0] * s - .080) / .125, 0, 1))
            m = n.replace('Upper', 'Fore')
            if m in names: W[:, names.index(m)] *= np.clip((P[:, 0] * s - .20) / .06, 0, 1)
    for s, a in ((-1, 'L'), (1, 'R')):                                                          # legs never borrow from the other side
        for n in (a + 'Thigh', a + 'Shin', a + 'Foot'):
            if n in names: W[:, names.index(n)] *= np.clip((P[:, 0] * s + .030) / .060, 0, 1)
    W += 1e-30; W /= W.sum(1, keepdims=True); k = min(4, len(names)); o = np.argsort(-W, 1)[:, :k]; w = np.take_along_axis(W, o, 1); w /= w.sum(1, keepdims=True)
    I = np.zeros((len(P), 4), np.int32); R = np.zeros((len(P), 4), F); I[:, :k] = np.array([BONES.index(n) for n in names])[o]; R[:, :k] = w; return I, R


def bake(name, parts, q=1.0, occl=None):
    t0 = time.time(); parts = list(parts); occ = list(occl or []) + parts; out = [[] for _ in range(7)]; off = 0
    for slot, fn, (lo, hi), bones, h in parts:
        P, N, T = nets(fn, lo, hi, h * q); I, W = weights(P, list(bones))
        ao = np.ones(len(P))                                                                    # soft occlusion from everything nearby
        for r, k in ((.018, .30), (.045, .30), (.095, .25)):
            x = (P + N * r).astype(F); d = np.full(len(P), 9.0)
            for s2, f2, (l2, h2), _b, _h in occ:
                m = ((x > np.asarray(l2) - .12) & (x < np.asarray(h2) + .12)).all(1)
                if m.any(): d[m] = np.minimum(d[m], f2(x[m]))
            ao -= k * np.clip(1 - d / r, 0, 1)
        uv = np.stack([.5 + (P[:, 0] - H[0]) / .36, (P[:, 1] - H[1] + .005) / .36], 1)          # face projection, used by skin on the front of the head
        face = ((slot == 'skin') & (P[:, 1] > H[1] - .01) & (N[:, 2] > -.1)).astype(F)
        for a, v in zip(out, (P, N, uv, np.stack([np.full(len(P), SLOT[slot]), np.clip(ao, 0, 1), face], 1), I, W, T + off)): a.append(v)
        off += len(P)
    P, N, U, C, I, W, T = (np.concatenate(a) for a in out)
    with open(os.path.join(OUT, name + '.bytes'), 'wb') as f:
        np.array([len(P), len(T) * 3], np.int32).tofile(f)
        for a, ty in ((P, F), (N, F), (U, F), (C, F), (I, np.int32), (W, F), (T, np.int32)): a.astype(ty).tofile(f)
    print('%-18s %6d verts %6d tris  %.0fs' % (name, len(P), len(T), time.time() - t0), flush=True)


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True); only = sys.argv[2].split(',') if len(sys.argv) > 2 else None
    ok = lambda n: only is None or any(n.startswith(o) for o in only)
    J2 = dict(bones=BONES, hips=HIPS.tolist(), chest=CHEST.tolist(), head=HEAD.tolist(), tail=[TAIL0.tolist(), TAIL1.tolist(), TAIL2.tolist()], joints={k: np.asarray(v).tolist() for k, v in J.items()})
    json.dump(J2, open(os.path.join(OUT, 'rig.json'), 'w'), indent=1)
    for g, n in ((0, 'boy'), (1, 'girl')):
        for lod, q in (('', 1.30), ('_lo', 3.2)):
            core = list(head_parts(g)) + list(body_parts(g))
            if ok(n + '_body'): bake(n + '_body' + lod, core, q)
            for hv, hl in ((0, '_hair'), (1, '_hairhelmet')):
                if ok(n + hl): bake(n + hl + lod, hair_parts(g, hv), q, occl=list(head_parts(g)))
    for n, f in (('helmet', helmet), ('cap_yellow', lambda: cap('yellow')), ('cap_police', lambda: cap('police')), ('beanie', lambda: cap('beanie')), ('bag_boy', lambda: bag(0)), ('bag_girl', lambda: bag(1)), ('randoseru', randoseru)):
        if ok(n): bake(n, f(), 1.4 if n[:3] in ('hel', 'bag') else 1.7)
