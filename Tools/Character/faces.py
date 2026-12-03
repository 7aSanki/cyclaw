"""Draws the face sheets (2x2: normal, blink / shock, happy). Run: python faces.py"""
from PIL import Image, ImageDraw, ImageFilter, ImageChops
import math, os
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/Resources/Cyclaw/Character/')
os.makedirs(OUT, exist_ok=True)
C, S = 512, 4; N = C * S
X = lambda m: (.5 + m / .36) * N                      # metres on the head -> pixels
Y = lambda m: (1 - (m + .005) / .36) * N
M = N / .36
INK = (44, 28, 34, 255)


def layer(): return Image.new('RGBA', (N, N), (0, 0, 0, 0))


def arc(d, pts, w, c=INK):
    d.line([(X(a), Y(b)) for a, b in pts], fill=c, width=int(w * M), joint='curve')
    for a, b in (pts[0], pts[-1]): r = w * M / 2; d.ellipse((X(a) - r, Y(b) - r, X(a) + r, Y(b) + r), fill=c)


def curve(x0, x1, y, h, n=24, k=2.0): return [(x0 + (x1 - x0) * i / n, y + h * (1 - abs(2 * i / n - 1) ** k)) for i in range(n + 1)]


def eye(im, s, girl, iris, state):
    cx, cy, w, h = .0715 * s, .168, .0315 if girl else .0300, .0430 if girl else .0395
    if state == 'shock': w *= 1.10; h *= 1.16
    d = ImageDraw.Draw(im)
    if state in ('blink', 'happy'):
        up = state == 'happy'; arc(d, curve(cx - w, cx + w, cy - (.002 if up else .006), .020 if up else -.014), .0088)
        if girl: arc(d, [(cx + s * w, cy + (.000 if up else -.006)), (cx + s * (w + .011), cy + (.006 if up else .001))], .0060)
        return
    box = (X(cx - w), Y(cy + h), X(cx + w), Y(cy - h))
    m = Image.new('L', (N, N), 0); ImageDraw.Draw(m).ellipse(box, fill=255)
    e = Image.new('RGBA', (N, N), (255, 255, 255, 255)); q = ImageDraw.Draw(e)
    iw, ih = (w * .80, h * .86) if state != 'shock' else (w * .52, h * .50); ix, iy = cx - s * .0035, cy - .0015
    dk = tuple(int(v * .42) for v in iris); lt = tuple(min(255, int(v * 1.22 + 34)) for v in iris)
    for i in range(60):                                # iris: dark on top, glowing at the bottom
        t = i / 59; r = 1 - t * .985; col = tuple(int(dk[k] + (iris[k] - dk[k]) * min(1, t * 1.6)) for k in range(3)) + (255,)
        q.ellipse((X(ix - iw * r), Y(iy + ih * r), X(ix + iw * r), Y(iy - ih * r)), fill=col)
    g = Image.new('L', (N, N), 0); ImageDraw.Draw(g).ellipse((X(ix - iw * .74), Y(iy - ih * .06), X(ix + iw * .74), Y(iy - ih * .92)), fill=215)
    e.paste(lt + (255,), mask=g.filter(ImageFilter.GaussianBlur(7 * S / 2))); q = ImageDraw.Draw(e)
    q.ellipse((X(ix - iw * .44), Y(iy + ih * .42), X(ix + iw * .44), Y(iy - ih * .40)), fill=(26, 16, 24, 255))
    sh = Image.new('L', (N, N), 0); ImageDraw.Draw(sh).rectangle((box[0], box[1], box[2], Y(cy + h * .52)), fill=70); e.paste((60, 40, 70, 255), mask=sh.filter(ImageFilter.GaussianBlur(6 * S)))
    q.ellipse((X(ix - iw * .62), Y(iy + ih * .78), X(ix - iw * .02), Y(iy + ih * .16)), fill=(255, 255, 255, 255)); q.ellipse((X(ix + iw * .18), Y(iy - ih * .34), X(ix + iw * .52), Y(iy - ih * .68)), fill=(255, 255, 255, 235))
    im.paste(e, mask=m); d = ImageDraw.Draw(im)
    d.arc((box[0], box[1], box[2], box[3]), 0, 360, fill=(74, 48, 56, 150), width=int(.0022 * M))
    lid = [(cx + math.cos(a) * w * 1.04, cy + math.sin(a) * h * 1.02) for a in [math.radians(v) for v in range(8, 173, 5)]]
    arc(d, lid, .0092 if girl else .0082)
    if girl:
        for a, L in ((18, .0135), (40, .0105)):
            a = a if s > 0 else 180 - a; r = math.radians(a); arc(d, [(cx + math.cos(r) * w * 1.04, cy + math.sin(r) * h), (cx + math.cos(r) * (w + L), cy + math.sin(r) * h + L * .75)], .0056)


def sheet(name, girl, iris, brow):
    out = Image.new('RGBA', (C * 2, C * 2), (0, 0, 0, 0))
    for i, st in enumerate(('normal', 'blink', 'shock', 'happy')):
        im = layer(); bl = Image.new('RGBA', (N, N), (255, 120, 104, 0)); b = ImageDraw.Draw(bl)
        for s in (-1, 1): b.ellipse((X(.112 * s - .026), Y(.112 + .015), X(.112 * s + .026), Y(.112 - .015)), fill=(255, 120, 104, 132 if girl else 98))
        im.alpha_composite(bl.filter(ImageFilter.GaussianBlur(5 * S))); d = ImageDraw.Draw(im)
        if not girl:
            for s in (-1, 1):
                for k in (-1, 0, 1): x, y = .098 * s + k * .0105, .124 - abs(k) * .0045; r = .0021 * M; d.ellipse((X(x) - r, Y(y) - r, X(x) + r, Y(y) + r), fill=(176, 98, 70, 150))       # freckles
        for s in (-1, 1): eye(im, s, girl, iris, st)
        d = ImageDraw.Draw(im)
        for s in (-1, 1):
            up = {'normal': 0, 'blink': -.001, 'shock': .014, 'happy': .006}[st]; x0, x1 = .040 * s, .104 * s
            arc(d, [(x0 + (x1 - x0) * t, .2235 + up + (.0085 if girl else .006) * math.sin(math.pi * (t * .85 + .12)) - t * (.004 if girl else .003)) for t in [k / 10 for k in range(11)]], .0062 if girl else .0090, brow + (255,))
        if st == 'shock': d.ellipse((X(-.017), Y(.083), X(.017), Y(.042)), fill=(112, 30, 40, 255)); d.ellipse((X(-.011), Y(.058), X(.011), Y(.044)), fill=(232, 112, 112, 255))
        elif st == 'happy':
            m = Image.new('L', (N, N), 0); q = ImageDraw.Draw(m); q.pieslice((X(-.034), Y(.108), X(.034), Y(.040)), 0, 180, fill=255); f = Image.new('RGBA', (N, N), (128, 34, 44, 255)); z = ImageDraw.Draw(f)
            z.rectangle((X(-.04), Y(.076), X(.04), Y(.066)), fill=(255, 255, 255, 255)); z.ellipse((X(-.020), Y(.058), X(.020), Y(.030)), fill=(236, 112, 112, 255)); im.paste(f, mask=m); d = ImageDraw.Draw(im); arc(d, [(-.034, .074), (.034, .074)], .0045)
        else: arc(d, [(-.026 + .052 * k / 16, .0735 - .0115 * math.sin(math.pi * k / 16) + (0 if girl else .0035 * (k / 16 - .5))) for k in range(17)], .0058 if girl else .0064, (126, 46, 52, 255))
        out.paste(im.resize((C, C), Image.LANCZOS), ((i % 2) * C, (i // 2) * C))
    # bleed colour under transparent pixels so mip-maps stay clean
    a = out.getchannel('A'); rgb = out.convert('RGB'); blur = Image.composite(rgb, Image.new('RGB', out.size, (214, 150, 120)), a.point(lambda v: 255 if v > 8 else 0)); blur.putalpha(a); blur.save(OUT + name + '.png')


sheet('face_boy', False, (58, 120, 196), (66, 42, 34)); sheet('face_girl', True, (52, 150, 112), (104, 60, 46))
p = Image.new('RGB', (1400, 700), (246, 204, 170)); [p.paste(Image.open(OUT + n + '.png').resize((700, 700)), (i * 700, 0), Image.open(OUT + n + '.png').resize((700, 700))) for i, n in enumerate(('face_boy', 'face_girl'))]
import sys
if len(sys.argv) > 1: p.save(sys.argv[1])
