"""Centre lines of the main roads and the real signalled junctions, for the whole free-roam area.
Source: (c) OpenStreetMap contributors, ODbL (overpass_query.txt -> osm.json).
Usage: python main_roads.py <folder with osm.json> koganei_main_roads.txt
  M <id> <traffic 0/1> <half width of the carriageway> <pavement width> <name>  x z x z ...
  J <x> <z> <name>"""
import json, math, sys
src, out = sys.argv[1], sys.argv[2]
uni = lambda lon, lat: (-(lon-139.5025)*90480, -(lat-35.694)*110940)
osm = json.load(open(src + '/osm.json', encoding='utf-8'))['elements']
W = {e['id']: [uni(q['lon'], q['lat']) for q in e['geometry']] for e in osm if e['type'] == 'way' and e.get('geometry')}

def chain(ids, start):
    """Joins ways end to end, beginning at the end nearest to start."""
    left = [W[i] for i in ids]; pts = []; at = start
    while left:
        g = min(left, key=lambda g: min(math.dist(g[0], at), math.dist(g[-1], at)))
        left.remove(g)
        if math.dist(g[-1], at) < math.dist(g[0], at): g = g[::-1]
        pts += g if not pts else g[1:]
        at = pts[-1]
    return pts

def clip(p, x0=-590, x1=850, z0=-968, z1=1045):
    r = []
    ins = lambda q: x0 <= q[0] <= x1 and z0 <= q[1] <= z1
    for a, b in zip(p, p[1:]):
        n = max(1, int(math.dist(a, b) / 4))
        for k in range(n):
            q = (a[0]+(b[0]-a[0])*k/n, a[1]+(b[1]-a[1])*k/n)
            if ins(q): r.append(q)
    if ins(p[-1]): r.append(p[-1])
    # corners of the survey line are rounded off, points every 8 m are enough
    for _ in range(3): r = [r[0]] + [((r[i-1][0]+2*r[i][0]+r[i+1][0])/4, (r[i-1][1]+2*r[i][1]+r[i+1][1])/4) for i in range(1, len(r)-1)] + [r[-1]]
    o = [r[0]]
    for q in r[1:-1]:
        if math.dist(q, o[-1]) >= 7.5: o.append(q)
    return o + [r[-1]]

def along(p, step=12):
    r = []; d = 0
    for a, b in zip(p, p[1:]):
        L = math.dist(a, b)
        while d < L: r.append((a[0]+(b[0]-a[0])*d/L, a[1]+(b[1]-a[1])*d/L)); d += step
        d -= L
    return r

def near(p, q):
    best = 1e9
    for a, b in zip(p, p[1:]):
        vx, vz = b[0]-a[0], b[1]-a[1]; L = vx*vx+vz*vz or 1
        t = max(0, min(1, ((q[0]-a[0])*vx+(q[1]-a[1])*vz)/L)); c = (a[0]+vx*t, a[1]+vz*t)
        if math.dist(c, q) < best: best = math.dist(c, q); at = c
    return at

roads = []
# 0: Shin-Koganei Kaido beyond both ends of the surveyed course road (the game joins the pieces)
roads.append(('0S', 1, 3.6, 1.8, '新小金井街道', clip(chain([172517818, 172517817], (323, 1832)))))
roads.append(('0N', 1, 3.6, 1.8, '新小金井街道', clip(chain([726898719, 192647211, 148051396, 55500872, 572748901, 857923094, 55500886, 146351372, 857927289], (378, 508)))))
roads.append(('1S', 1, 3.6, 1.8, '小金井街道', clip(chain([1426899755, 172523223], (980, 1602)))))
roads.append(('1N', 1, 3.6, 1.8, '小金井街道', clip(chain([572748902, 269803296, 153174427, 161938268, 1053538105], (-348, -522)))))
# 2: Tohachi-doro west: middle of the two carriageways
n, s = chain([233586751, 233586754], (381, 494)), chain([233586762, 726898720], (378, 508))
roads.append(('2W', 1, 10.6, 0, '東八道路', [q for q in clip([((a[0]+near(s, a)[0])/2, (a[1]+near(s, a)[1])/2) for a in along(n, 12)][::-1]) if q[0] < -200]))
roads.append(('3', 1, 3.6, 1.8, '連雀通り', clip(chain([259716374, 1429039211, 259860804, 328870253, 894032291], (-1779, -43)))))
ids = [146901615, 1584920163, 1584920164, 161938275, 328858213, 328870252, 859441942, 859455690, 1429030513, 857927288, 54182585]
roads.append(('4', 1, 3.1, 1.1, '武蔵小金井停車場線', clip(chain(ids, (-706, -827)))))
roads.append(('5', 0, 3.0, 1.0, '霊園通り', clip(chain([269803286, 148051763, 199983147], (-508, 518)))))
roads.append(('6', 0, 3.0, 1.0, '駅東通り', clip(chain([62224137], (-153, -820)))))

J = [(343, 654, '前原交番西'), (379, 501, '東八貫井南'), (532, 506, '貫井南町三丁目'), (150, 510, '前原交番前'), (402, 352, ''), (404, 222, '貫井南町一丁目'), (407, 54, ''), (409, -86, ''), (414, -314, ''),
     (423, -630, '小金井警察署前'), (460, -907, '貫井北町一丁目'), (-2, 328, '前原町五丁目'), (-160, 91, '前原小入口'), (-260, -93, '前原坂下'), (-348, -522, '前原坂上'), (-399, -643, ''), (-424, -822, ''),
     (-483, -473, '福祉会館前'), (-196, -544, ''), (-100, -555, ''), (94, -574, '小金井工高東'), (295, -597, '滄浪泉園前'), (646, -665, '小金井四小前'), (-153, -820, ''), (51, -809, ''), (-353, 122, ''),
     (-508, 518, ''), (195, -364, ''), (720, 95, ''), (-13, 514, ''), (-336, 522, ''), (281, 917, '')]
f = open(out, 'w', encoding='utf-8')
for i, t, h, w, name, p in roads:
    print(i, name, len(p), 'points', '%.0f,%.0f > %.0f,%.0f' % (*p[0], *p[-1]), 'longest step %.1f' % max(math.dist(a, b) for a, b in zip(p, p[1:])))
    f.write(f'M {i} {t} {h} {w} {name} ' + ' '.join('%.1f %.1f' % q for q in p) + '\n')
for x, z, name in J: f.write(f'J {x} {z} {name or "-"}\n')
