"""Turns open map data into the compact town file the Unity step reads.
Sources (attribution is shown in the game's credits line):
  buildings  国土地理院 ベクトルタイル (fetch_gsi.py -> gsi.json)
  streets, parking, parks, trees, stop signs  (c) OpenStreetMap contributors, ODbL (overpass_query.txt -> osm.json)
Usage: python build_town.py <folder with gsi.json + osm.json> <output .txt>"""
import json, math, sys, random, collections, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fetch_gsi import uni
src, out = sys.argv[1], sys.argv[2]
gsi = json.load(open(src + '/gsi.json'))
osm = json.load(open(src + '/osm.json', encoding='utf-8'))['elements']
X0, X1, Z0, Z1 = -560, 840, -960, 1010
inb = lambda p, m=0: X0 - m < p[0] < X1 + m and Z0 - m < p[1] < Z1 + m
def area(r): return sum(r[i][0]*r[(i+1) % len(r)][1] - r[(i+1) % len(r)][0]*r[i][1] for i in range(len(r))) / 2
def cen(r): return (sum(p[0] for p in r)/len(r), sum(p[1] for p in r)/len(r))
def inside(p, r):
    c = False; j = len(r) - 1
    for i in range(len(r)):
        (xi, zi), (xj, zj) = r[i], r[j]
        if (zi > p[1]) != (zj > p[1]) and p[0] < (xj-xi)*(p[1]-zi)/(zj-zi)+xi: c = not c
        j = i
    return c
def simplify(r):
    r = [p for i, p in enumerate(r) if i == 0 or math.dist(p, r[i-1]) > 0.35]
    if len(r) > 2 and math.dist(r[0], r[-1]) < 0.35: r.pop()
    ch = True
    while ch and len(r) > 4:
        ch = False
        for i in range(len(r)):
            a, b, c = r[i-1], r[i], r[(i+1) % len(r)]
            t = abs((b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])) / max(0.01, math.dist(a, c))
            if t < 0.22: r.pop(i); ch = True; break
    return r
WID = {'primary': 13.5, 'secondary': 11, 'tertiary': 8, 'residential': 5.2, 'unclassified': 5.4, 'service': 3.6, 'living_street': 4.6}
roads = []; seg = collections.defaultdict(list)
for e in osm:
    t = e.get('tags', {})
    if e['type'] == 'way' and t.get('highway') in WID and e.get('geometry'):
        g = [uni(q['lon'], q['lat']) for q in e['geometry']]
        if not any(inb(p) for p in g): continue
        roads.append((t['highway'], WID[t['highway']], g))
        for a, b in zip(g, g[1:]):
            n = max(1, int(math.dist(a, b) / 10))
            for k in range(n + 1):
                c = (int((a[0]+(b[0]-a[0])*k/n)//20), int((a[1]+(b[1]-a[1])*k/n)//20))
                s = (a, b, WID[t['highway']])
                if s not in seg[c]: seg[c].append(s)
def clear(p):
    """metres outside the nearest carriageway edge (negative = on it)"""
    best = 99; c = (int(p[0]//20), int(p[1]//20))
    for dx in (-1, 0, 1):
        for dz in (-1, 0, 1):
            for a, b, w in seg.get((c[0]+dx, c[1]+dz), ()):
                vx, vz = b[0]-a[0], b[1]-a[1]; L = vx*vx+vz*vz or 1
                t = max(0, min(1, ((p[0]-a[0])*vx+(p[1]-a[1])*vz)/L))
                best = min(best, math.hypot(p[0]-a[0]-vx*t, p[1]-a[1]-vz*t) - w/2)
    return best
lv = []
for e in osm:
    t = e.get('tags', {})
    if 'building' in t and e.get('geometry') and t.get('building:levels', '').split('.')[0].isdigit():
        lv.append(([uni(q['lon'], q['lat']) for q in e['geometry']], int(t['building:levels'].split('.')[0])))
cand = []
for t, r, g in gsi['building']:
    b = simplify([tuple(p) for p in r[0]])
    if len(b) < 3 or not inb(cen(b)): continue
    a = area(b)
    if abs(a) < 7: continue
    if a < 0: b.reverse()
    cand.append((abs(a), b, g.get('ftCode')))
cand.sort(key=lambda c: -c[0])
grid = collections.defaultdict(list); B = []; moved = dropped = 0
for a, b, code in cand:
    c = cen(b); k = (int(c[0]//25), int(c[1]//25))
    if any(inside(c, o) for dx in (-3, -2, -1, 0, 1, 2, 3) for dz in (-3, -2, -1, 0, 1, 2, 3) for o in grid.get((k[0]+dx, k[1]+dz), ())): continue
    for _ in range(9):
        m = min(min(clear(p) for p in b), min(clear(((b[i-1][0]+b[i][0])/2, (b[i-1][1]+b[i][1])/2)) for i in range(len(b))))
        if m > 0.35: break
        b = [(p[0]+(c[0]-p[0])*0.06, p[1]+(c[1]-p[1])*0.06) for p in b]; moved += 1
    else: dropped += 1; continue
    grid[k].append(b)
    rng = random.Random(int(c[0]*13+c[1]*7))
    fl = next((l for r, l in lv if inside(c, r)), 0)
    if not fl:
        if code == 3102: fl = rng.choice((3, 3, 4, 4, 5) if a < 420 else (3, 4, 5, 6)); fl += rng.choice((1, 2, 3)) if c[1] < -480 and c[0] < 60 and a < 900 else 0
        elif code == 3111: fl = 1
        else: fl = 1 if a < 24 else 1 if a > 420 and rng.random() < .6 else 3 if a < 62 and rng.random() < .4 else 2
    kind = 2 if code == 3111 else 1 if code == 3102 or a > 260 else 0
    B.append((kind, fl, rng.randrange(1000), b))
L = []
f = lambda g: ' '.join('%.1f %.1f' % p for p in g)
for kind, fl, seed, b in B: L.append(f'B {kind} {fl} {seed} {f(b)}')
for k, w, g in roads: L.append(f'R {k} {w} {f(g)}')
cnt = collections.Counter(l[0] for l in L)
for e in osm:
    t = e.get('tags', {})
    if e['type'] == 'way' and e.get('geometry'):
        g = [uni(q['lon'], q['lat']) for q in e['geometry']]
        if len(g) < 4 or not inb(cen(g)): 
            continue
        if math.dist(g[0], g[-1]) < 1: g.pop()
        if abs(area(g)) < 20: continue
        if area(g) < 0: g.reverse()
        c = 'P' if t.get('amenity') == 'parking' else 'F' if t.get('landuse') == 'farmland' else 'C' if t.get('landuse') == 'cemetery' else \
            'G' if t.get('leisure') in ('park', 'garden', 'playground') or t.get('landuse') in ('forest', 'grass') or t.get('natural') in ('wood', 'scrub') else \
            'S' if t.get('leisure') == 'pitch' else ''
        if c: L.append(f'{c} {f(g)}'); cnt[c] += 1
    elif e['type'] == 'node':
        p = uni(e['lon'], e['lat'])
        if not inb(p): continue
        c = 'T' if t.get('natural') == 'tree' else 'O' if t.get('highway') == 'stop' else 'V' if t.get('amenity') == 'vending_machine' else ''
        if c: L.append('%s %.1f %.1f' % (c, *p)); cnt[c] += 1
open(out, 'w').write('\n'.join(L))
print(len(B), 'buildings', dict(cnt), 'shrunk', moved, 'dropped', dropped, os.path.getsize(out)//1024, 'KB')
