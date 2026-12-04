"""Draws the map behind the HUD navigator from the same open data as the town (GSI buildings, OpenStreetMap streets and parks).
Usage: python minimap.py koganei_town.txt koganei_main_roads.txt river_rail.txt <Assets/Resources/Cyclaw/UI/minimap.png>"""
import sys
from PIL import Image, ImageDraw
X0, X1, Z0, Z1, K, A = -600, 860, -980, 1050, 2, 2          # metres, pixels per metre, oversampling. MiniMap.cs uses the same numbers.
W, H = (X1-X0)*K, (Z1-Z0)*K
im = Image.new('RGB', (W*A, H*A), '#F3EDDF'); d = ImageDraw.Draw(im)
T = lambda x, z: ((x-X0)*K*A, (Z1-z)*K*A)
def line(p, w, c):
    q = [T(*a) for a in p]; r = w*K*A/2
    d.line(q, fill=c, width=max(1, round(r*2)), joint='curve')
    for x, y in (q[0], q[-1]): d.ellipse((x-r, y-r, x+r, y+r), fill=c)
R = []; B = []; P = []
for l in open(sys.argv[1]):
    w = l.split(); n = lambda i: [(float(w[k]), float(w[k+1])) for k in range(i, len(w)-1, 2)]
    if w[0] == 'R': R.append((float(w[2]), n(3)))
    elif w[0] == 'B': B.append(n(4))
    elif w[0] in 'GSFCP': P.append((w[0], n(1)))
M = []
for l in open(sys.argv[2], encoding='utf-8'):
    w = l.split()
    if w[0] == 'M': M.append((w[1], [(float(w[k]), float(w[k+1])) for k in range(6, len(w)-1, 2)]))
tri = [l.split() for l in open(sys.argv[3]) if l[0] in 'WJ']
for k, p in P:
    if len(p) > 2: d.polygon([T(*a) for a in p], fill={'G': '#C3E3A6', 'S': '#EBD9A8', 'F': '#DDE3B0', 'C': '#CFDDB6', 'P': '#E3DED6'}[k])
for w in tri:
    if w[0] == 'W': d.polygon([T(float(w[i]), float(w[i+1])) for i in (1, 3, 5)], fill='#8FCBF2')
for b in B: d.polygon([T(*a) for a in b], fill='#DCD2C1', outline='#C9BDA9')
R.sort(key=lambda r: r[0]); big = [r for r in R if r[0] >= 8]; small = [r for r in R if r[0] < 8 and r[0] > 3.7]; path = [r for r in R if r[0] <= 3.7]
for w, p in path: line(p, 2.2, '#FFFFFF')
for w, p in small: line(p, w+1.8, '#C4BAA8')
for w, p in small: line(p, w+.2, '#FFFFFF')
for w in tri:
    if w[0] == 'J': d.polygon([T(float(w[i]), float(w[i+1])) for i in (1, 3, 5)], fill='#A9B1BC')
for w, p in big: line(p, w+3, '#C88F3A' if w > 9 else '#C4BAA8')
for w, p in big: line(p, w+.6, '#FFD47A' if w > 9 else '#FFF3CF')
im.resize((W, H), Image.LANCZOS).quantize(64, dither=Image.Dither.NONE).save(sys.argv[4], optimize=True); print(W, H)
