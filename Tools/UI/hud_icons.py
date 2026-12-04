"""White HUD glyphs (128 px, drawn at 8x and scaled down) -> Assets/Resources/Cyclaw/UI/hud_*.png"""
import math, os, sys
from PIL import Image, ImageDraw
OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'Resources', 'Cyclaw', 'UI')
K = 8; N = 128 * K

class G:
    def __init__(s): s.m = Image.new('L', (N, N), 0); s.d = ImageDraw.Draw(s.m)
    def line(s, pts, w, f=255):
        p = [(x * K, y * K) for x, y in pts]; s.d.line(p, fill=f, width=int(w * K))
        for x, y in p: r = w * K / 2; s.d.ellipse((x - r, y - r, x + r, y + r), fill=f)
    def poly(s, pts, f=255): s.d.polygon([(x * K, y * K) for x, y in pts], fill=f)
    def dot(s, x, y, r, f=255): s.d.ellipse(((x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K), fill=f)
    def oval(s, x, y, a, b, f=255): s.d.ellipse(((x - a) * K, (y - b) * K, (x + a) * K, (y + b) * K), fill=f)
    def box(s, x0, y0, x1, y1, r, f=255): s.d.rounded_rectangle((x0 * K, y0 * K, x1 * K, y1 * K), r * K, fill=f)
    def arc(s, x, y, r, a0, a1, w, f=255):
        s.line([(x + r * math.cos(math.radians(a0 + (a1 - a0) * i / 40)), y + r * math.sin(math.radians(a0 + (a1 - a0) * i / 40))) for i in range(41)], w, f)
    def save(s, name, flip=False):
        m = s.m.resize((128, 128), Image.LANCZOS)
        if flip: m = m.transpose(Image.FLIP_LEFT_RIGHT)
        im = Image.new('RGBA', (128, 128), (255, 255, 255, 0)); im.putalpha(m); im.save(os.path.join(OUT, 'hud_' + name + '.png'))

g = G(); g.line([(64, 112), (64, 46)], 17); g.poly([(64, 8), (102, 54), (26, 54)]); g.save('straight')
g = G(); g.line([(86, 112), (86, 72)], 17); g.arc(64, 72, 22, 0, -90, 17); g.line([(64, 50), (48, 50)], 17); g.poly([(10, 50), (52, 14), (52, 86)]); g.save('left'); g.save('right', True)
g = G(); g.line([(92, 112), (92, 50)], 16); g.arc(66, 50, 26, 0, -180, 16); g.line([(40, 50), (40, 72)], 16); g.poly([(40, 108), (10, 68), (70, 68)]); g.save('uturn')
g = G(); g.line([(34, 14), (34, 116)], 9); g.poly([(38, 18), (108, 40), (38, 64)]); g.save('flag')
# head lamp with its beam
g = G(); g.d.pieslice((14 * K, 28 * K, 86 * K, 100 * K), 90, 270, fill=255); g.poly([(49, 28), (58, 28), (58, 100), (49, 100)])
for y, e in ((34, 26), (54, 52), (74, 78), (94, 104)): g.line([(72, y + 2), (112, y + 10)], 8)
g.save('light')
# raised hand
g = G()
for x, y in ((44, 34), (60, 24), (76, 30), (91, 44)): g.line([(x, y), (x + (64 - x) * 0.12, 78)], 13)
g.box(37, 62, 98, 112, 24); g.line([(24, 66), (46, 92)], 14); g.save('hand')
# walking person, and the same one beside a bicycle wheel
def person(g, dx, k=1.0):
    P = lambda x, y: (dx + x * k, 64 + (y - 64) * k)
    x, y = P(60, 18); g.dot(x, y, 12 * k)
    g.line([P(60, 40), P(58, 72)], 18 * k); g.line([P(58, 72), P(74, 92), P(76, 116)], 11 * k); g.line([P(56, 72), P(48, 94), P(34, 114)], 11 * k)
    g.line([P(62, 40), P(80, 56), P(92, 60)], 9 * k); g.line([P(56, 40), P(38, 56), P(36, 70)], 9 * k)
g = G(); person(g, 2); g.save('walk')
g = G(); person(g, -14, 0.92)
for x, r in ((96, 22),): g.dot(x, 92, r); g.dot(x, 92, r - 7, 0)
g.line([(96, 92), (84, 50), (70, 50)], 7); g.save('push')
g = G(); g.line([(30, 26), (64, 56), (98, 26)], 15); g.line([(30, 68), (64, 98), (98, 68)], 15); g.save('slow')
# warning triangle
g = G(); g.line([(64, 20), (114, 106), (14, 106), (64, 20)], 12); g.poly([(64, 20), (114, 106), (14, 106)]); g.line([(64, 46), (64, 74)], 12, 0); g.dot(64, 93, 7, 0); g.save('warn')
# cat head
g = G(); g.oval(64, 72, 46, 38); g.poly([(20, 70), (22, 16), (56, 40)]); g.poly([(108, 70), (106, 16), (72, 40)])
g.oval(46, 68, 6, 9, 0); g.oval(82, 68, 6, 9, 0); g.poly([(57, 82), (71, 82), (64, 90)], 0); g.save('cat')
# ball
g = G(); g.dot(64, 64, 50); g.arc(20, 64, 38, -62, 62, 7, 0); g.arc(108, 64, 38, 118, 242, 7, 0); g.line([(64, 16), (64, 112)], 7, 0); g.save('ball')
# siren
g = G(); g.box(24, 92, 104, 112, 6); g.d.pieslice((34 * K, 42 * K, 94 * K, 130 * K), 180, 360, fill=255); g.d.rectangle((24 * K, 86 * K, 104 * K, 90 * K), fill=0)
g.line([(64, 10), (64, 26)], 9); g.line([(26, 22), (36, 36)], 9); g.line([(102, 22), (92, 36)], 9); g.line([(8, 56), (22, 60)], 9); g.line([(120, 56), (106, 60)], 9); g.save('siren')
# lorry
g = G(); g.box(6, 32, 76, 88, 7); g.poly([(82, 46), (104, 46), (122, 68), (122, 88), (82, 88)]); g.poly([(89, 53), (101, 53), (112, 67), (89, 67)], 0)
for x in (32, 98): g.dot(x, 92, 18, 0); g.dot(x, 92, 12)
g.save('truck')
# two lanes, arrows to the own (left) side
g = G(); g.line([(64, 10), (64, 28)], 8); g.line([(64, 52), (64, 74)], 8); g.line([(64, 98), (64, 116)], 8); g.line([(34, 112), (34, 52)], 13); g.poly([(34, 14), (60, 54), (8, 54)]); g.line([(94, 16), (94, 70)], 13, 120); g.poly([(94, 112), (68, 72), (120, 72)], 120); g.save('lane')
g = G(); g.line([(24, 66), (52, 96), (104, 34)], 17); g.save('check')
g = G(); g.line([(64, 22), (64, 106)], 17); g.line([(22, 64), (106, 64)], 17); g.save('plus')
g = G(); g.line([(22, 64), (106, 64)], 17); g.save('minus')
# speech bubble
g = G(); g.box(10, 18, 118, 92, 22); g.poly([(34, 86), (64, 86), (30, 118)])
for x in (40, 64, 88): g.dot(x, 55, 7, 0)
g.save('talk')
g = G(); g.box(32, 8, 96, 120, 14); g.d.rectangle((40 * K, 24 * K, 88 * K, 98 * K), fill=0); g.dot(64, 109, 6, 0); g.save('phone')
if len(sys.argv) > 1:
    import glob
    f = sorted(glob.glob(os.path.join(OUT, 'hud_*.png'))); W = Image.new('RGB', (130 * 8, 130 * 3), (20, 32, 56))
    for i, p in enumerate(f): im = Image.open(p); W.paste(im, (i % 8 * 130, i // 8 * 130), im)
    W.save(sys.argv[1]); print([os.path.basename(x)[4:-4] for x in f])
