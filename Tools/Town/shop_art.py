"""Signs and shop windows for the two shops on Tohachi-doro, plus the tiling ground of the town."""
import math, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont
D = sys.argv[1]
B = lambda s: ImageFont.truetype("C:/Windows/Fonts/NotoSansJP-Black.otf", s)
L = lambda s: ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", s)
h = lambda s: tuple(int(s[i:i+2], 16) for i in (1, 3, 5))
mix = lambda a, b, k: tuple(int(a[i]+(b[i]-a[i])*k) for i in range(3))
rng = random.Random(3)
def centre(d, x, y, t, f, c, **k):
    w = d.textbbox((0, 0), t, font=f); d.text((x-(w[2]+w[0])/2, y-(w[3]+w[1])/2), t, font=f, fill=c, **k)
def save(im, n, size): im.resize(size, Image.LANCZOS).save(f'{D}/{n}.png')

OR, GR, RD = h('#F58220'), h('#008C4A'), h('#E5202B')
def seven(d, cx, cy, s):
    d.rectangle((cx-s, cy-s, cx+s, cy+s), fill=GR); m = s*.07; d.rectangle((cx-s+m, cy-s+m, cx+s-m, cy+s-m), fill=(255, 255, 255))
    p = lambda x, y: (cx+x*s, cy+y*s)
    d.polygon([p(-.62, -.74), p(.64, -.74), p(.64, -.44), p(.30, .0), p(.12, .0), p(.36, -.40), p(-.62, -.40)], fill=OR)
    d.polygon([p(.30, .0), p(.12, .0), p(-.04, .30), p(-.12, .78), p(.26, .78), p(.28, .42), p(.46, .02)], fill=RD)
    centre(d, cx, cy+s*.12, 'ELEVEN', L(int(s*.40)), GR, stroke_width=int(s*.05), stroke_fill=(255, 255, 255))

# fascia: white band, orange / green / red stripes, logo in the middle
im = Image.new('RGB', (4096, 256), (250, 250, 248)); d = ImageDraw.Draw(im)
for y, c in ((150, OR), (182, GR), (214, RD)): d.rectangle((0, y, 4096, y+26), fill=c)
d.rectangle((1880, 0, 2216, 256), fill=(250, 250, 248)); seven(d, 2048, 128, 118)
for x in (560, 3536): centre(d, x, 76, 'セブン-イレブン', B(84), h('#3B3B3B'))
save(im, 'shop_seven_fascia', (2048, 128))
im = Image.new('RGB', (1024, 1024), (255, 255, 255)); seven(ImageDraw.Draw(im), 512, 512, 500); save(im, 'shop_seven_pole', (512, 512))
# bright shop windows with shelves
im = Image.new('RGB', (2048, 640), h('#FFF6DF')); d = ImageDraw.Draw(im)
d.rectangle((0, 0, 2048, 70), fill=h('#FFFFFF'))
for k in range(0, 2048, 170): d.rectangle((k+20, 22, k+130, 44), fill=h('#FFFDF2'))
for k in range(7):
    x = 30+k*290; d.rectangle((x, 250, x+250, 600), fill=h('#E8DFC8'))
    for r in range(5):
        for c in range(9): d.rectangle((x+8+c*27, 262+r*66, x+30+c*27, 312+r*66), fill=h(rng.choice(['#E4572E', '#2E9CCA', '#F2B134', '#5FAD56', '#B86BD1', '#F28CA6', '#FFFFFF', '#6FC5B5'])))
        d.rectangle((x, 314+r*66, x+250, 322+r*66), fill=h('#C9BFA5'))
for x, c, t in ((120, '#E5202B', '肉まん'), (700, '#F58220', '淹れたて\nコーヒー'), (1280, '#008C4A', 'おにぎり'), (1800, '#2E6FC9', 'ATM')):
    d.rectangle((x, 380, x+190, 620), fill=h(c)); d.rectangle((x+10, 390, x+180, 610), outline=(255, 255, 255), width=5)
    for i, s in enumerate(t.split('\n')): centre(d, x+95, 480+i*52, s, B(44), (255, 255, 255))
for k in range(0, 2049, 256): d.rectangle((k-9, 0, k+9, 640), fill=h('#5B6168'))
d.rectangle((0, 0, 2048, 12), fill=h('#5B6168')); d.rectangle((0, 622, 2048, 640), fill=h('#5B6168'))
save(im, 'shop_seven_glass', (2048, 640))

# Asahi: corner panel with the blue mark and the yellow-green-blue band
BL, AR = h('#0E5CAD'), h('#E2231A')
def band(d, W, y0, y1):
    cols = [h('#FFD400'), h('#8CC63F'), h('#1FA36A'), h('#1B8FD0'), BL]
    for y in range(y0, y1):
        t = (y-y0)/(y1-y0)*(len(cols)-1); i = min(int(t), len(cols)-2); d.line((0, y, W, y), fill=mix(cols[i], cols[i+1], t-i))
im = Image.new('RGB', (900, 1500), (252, 252, 252)); d = ImageDraw.Draw(im); band(d, 900, 800, 1260); d.rectangle((0, 1260, 900, 1500), fill=BL)
cx = 450
d.polygon([(cx-40, 130), (cx+70, 130), (cx+300, 560), (cx+170, 560)], fill=BL); d.polygon([(cx-60, 190), (cx+10, 320), (cx-110, 560), (cx-250, 560)], fill=BL)
d.ellipse((cx-150, 360, cx+30, 540), outline=(252, 252, 252), width=26); d.ellipse((cx-128, 382, cx+8, 518), outline=BL, width=30)
centre(d, cx, 660, 'あさひ', B(170), AR); centre(d, cx, 1370, 'サイクルベース', B(100), (255, 255, 255))
save(im, 'shop_asahi_panel', (614, 1024))
im = Image.new('RGB', (4096, 512), (252, 252, 252)); d = ImageDraw.Draw(im); band(d, 4096, 440, 512)
centre(d, 1450, 215, 'サイクルベース', B(270), BL); centre(d, 3020, 215, 'あさひ', B(330), AR)
save(im, 'shop_asahi_sign', (2048, 256))
# showroom window: rows of bicycles in a bright hall
im = Image.new('RGB', (2048, 640), h('#EEF3F7')); d = ImageDraw.Draw(im)
d.rectangle((0, 520, 2048, 640), fill=h('#C9D2D8')); d.rectangle((0, 0, 2048, 60), fill=h('#FFFFFF'))
for k in range(0, 2048, 200): d.rectangle((k+30, 18, k+160, 40), fill=h('#FFFFF6'))
def bike(x, y, s, c):
    w = int(9*s); r = 62*s
    for q in (x-95*s, x+95*s): d.ellipse((q-r, y-r, q+r, y+r), outline=h('#2B3038'), width=w); d.ellipse((q-r+w, y-r+w, q+r-w, y+r-w), outline=h('#AEB8C6'), width=max(1, w//3))
    P = [(x-95*s, y), (x-20*s, y), (x-45*s, y-110*s), (x+70*s, y-115*s), (x-20*s, y)]
    d.line(P, fill=c, width=w, joint='curve'); d.line([(x-95*s, y), (x-45*s, y-110*s)], fill=c, width=w); d.line([(x+62*s, y-150*s), (x+95*s, y)], fill=c, width=w)
    d.line([(x-75*s, y-140*s), (x-25*s, y-140*s)], fill=h('#3A2A20'), width=int(14*s)); d.line([(x+40*s, y-155*s), (x+85*s, y-150*s)], fill=h('#3A3F46'), width=w)
for k in range(8): bike(130+k*262, 330, .8, h(rng.choice(['#E8463C', '#2F7BE0', '#3FB08B', '#C7A57E', '#8A63D2', '#F2C14E', '#23252A'])))
for k in range(7): bike(250+k*270, 545, 1.15, h(rng.choice(['#E8463C', '#2F7BE0', '#3FB08B', '#C7A57E', '#8A63D2', '#F2C14E', '#23252A'])))
for x, t in ((90, '新生活\nフェア'), (1760, '電動\nアシスト')):
    d.rectangle((x, 90, x+200, 230), fill=AR)
    for i, s in enumerate(t.split('\n')): centre(d, x+100, 128+i*60, s, B(50), (255, 255, 255))
for k in range(0, 2049, 341): d.rectangle((k-8, 0, k+8, 640), fill=h('#E9ECEF'))
save(im, 'shop_asahi_glass', (2048, 640))

# flags
for n, t, c in (('shop_flag_a', '自転車安全整備', BL), ('shop_flag_b', '肉まん あります', RD)):
    im = Image.new('RGB', (200, 640), c); d = ImageDraw.Draw(im); d.rectangle((0, 0, 200, 26), fill=(255, 255, 255)); s = t.replace(' ', ''); st = 590/len(s)
    for i, ch in enumerate(s): centre(d, 100, 40+st*(i+.5), ch, B(int(min(120, st*.95))), (255, 255, 255))
    save(im, n, (100, 320))

# brick tile and corrugated cladding (tiling)
im = Image.new('RGB', (512, 512), h('#A9714F')); d = ImageDraw.Draw(im)
for r in range(16):
    for c in range(-1, 8):
        x = c*64+(32 if r % 2 else 0); d.rectangle((x+2, r*32+2, x+61, r*32+29), fill=mix(h('#B9714A'), h(rng.choice(['#8E4F33', '#D08A5C', '#B9714A'])), rng.random()*.6))
        if x < 0: d.rectangle((x+514, r*32+2, x+573, r*32+29), fill=h('#B46E48'))
save(im, 'shop_brick', (512, 512))
im = Image.new('RGB', (256, 256)); d = ImageDraw.Draw(im)
for x in range(256): k = .5+.5*math.sin(x/32*math.tau); d.line((x, 0, x, 256), fill=mix(h('#AEB6BD'), h('#D4DADF'), k))
save(im, 'shop_cladding', (256, 256))

# ground: warm packed earth with soft grass, seamless
N = 1024; im = Image.new('RGB', (N, N), h('#DCCFB2')); d = ImageDraw.Draw(im)
def blob(x, y, r, c):
    for dx in (-N, 0, N):
        for dy in (-N, 0, N): d.ellipse((x+dx-r, y+dy-r, x+dx+r, y+dy+r), fill=c)
for _ in range(260): blob(rng.randrange(N), rng.randrange(N), rng.randrange(14, 70), mix(h('#DCCFB2'), h(rng.choice(['#CFC09E', '#E6DBC2', '#D3CBA6', '#C6C79A'])), .7))
for _ in range(26):
    x, y = rng.randrange(N), rng.randrange(N)
    for _ in range(40): blob(x+rng.gauss(0, 46), y+rng.gauss(0, 30), rng.randrange(8, 26), h(rng.choice(['#A9C57C', '#9CBD70', '#B6CE8C'])))
big = Image.new('RGB', (N*3, N*3)); [big.paste(im, (i*N, j*N)) for i in range(3) for j in range(3)]
im = big.filter(ImageFilter.GaussianBlur(7)).crop((N, N, 2*N, 2*N)); px = im.load()
for _ in range(60000): x, y = rng.randrange(N), rng.randrange(N); px[x, y] = mix(px[x, y], (90, 70, 50) if rng.random() < .5 else (255, 255, 255), .12)
im.save(D+'/town_ground.png')
