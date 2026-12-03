"""Draws the 8x8 facade atlas (2048 px) and its night-light mask used by every town building.
Rows 0-5: house styles, row 6: concrete flats, row 7: flat colours (roofs, asphalt, car paint...).
Columns: 0 wide window, 1 small window, 2 balcony, 3 plain + pipe, 4 front door, 5 garage shutter, 6 window + air conditioner, 7 shop glass."""
import random, sys, os
from PIL import Image, ImageDraw, ImageFilter
T = 512; N = 8   # drawn at 2x, saved at 2048
im = Image.new('RGB', (T*N, T*N)); em = Image.new('RGB', (T*N, T*N)); d = ImageDraw.Draw(im); e = ImageDraw.Draw(em)
rng = random.Random(4)
h = lambda s: tuple(int(s[i:i+2], 16) for i in (1, 3, 5))
mix = lambda a, b, k: tuple(int(a[i]+(b[i]-a[i])*k) for i in range(3))
WALL = ['#EFE6D3', '#FAF7F0', '#D9DEE2', '#C98F66', '#8C9BA8', '#F3DDB0', '#E3E2DD']
TEX = ['siding', 'stucco', 'tile', 'brick', 'siding', 'stucco', 'tile']
FRAME = ['#6B4B38', '#FFFFFF', '#3A434F', '#F6F1E6', '#2C333D', '#8A5A3A', '#707A86']
def wall(x, y, c, tex):
    d.rectangle((x, y, x+T, y+T), fill=c)
    dk, lt = mix(c, (0, 0, 0), .10), mix(c, (255, 255, 255), .35)
    if tex == 'siding':
        for k in range(0, T, 32): d.rectangle((x, y+k+28, x+T, y+k+31), fill=dk); d.rectangle((x, y+k, x+T, y+k+2), fill=lt)
    elif tex in ('tile', 'brick'):
        hh, ww = (32, 64) if tex == 'tile' else (21.33, 64)
        r = 0; yy = 0
        while yy < T:
            for k in range(-1, 9):
                xx = k*ww + (ww/2 if r % 2 else 0); s = mix(c, (0, 0, 0) if rng.random() < .5 else (255, 255, 255), rng.random()*.07)
                d.rectangle((max(x, x+xx), y+yy, min(x+T, x+xx+ww-3), min(y+T, y+yy+hh-3)), fill=s) if x+xx+ww-3 > x and x+xx < x+T else None
            yy += hh; r += 1
    else:
        for _ in range(900):
            px, py = x+rng.randrange(T-4), y+rng.randrange(T-4); d.rectangle((px, py, px+3, py+2), fill=mix(c, (0, 0, 0), rng.random()*.06))
    d.rectangle((x, y+T-12, x+T, y+T), fill=mix(c, (0, 0, 0), .16))
def glass(x0, y0, x1, y1, fr, lit, curtain=None, bars=1):
    d.rectangle((x0-10, y0-10, x1+10, y1+10), fill=fr); d.rectangle((x0-16, y1+10, x1+16, y1+20), fill=mix(fr, (255, 255, 255), .25))
    for k in range(int(y1-y0)): d.line((x0, y0+k, x1, y0+k), fill=mix(h('#9CC8E4'), h('#3C6688'), k/(y1-y0)))
    w = x1-x0
    if curtain:
        for s in (0, 1):
            cx = x0 if s == 0 else x1-w*.24
            for k in range(6): d.rectangle((cx+k*w*.04, y0, cx+(k+1)*w*.04, y1), fill=mix(h(curtain), (0, 0, 0), .05 if k % 2 else .16))
    d.polygon([(x0+w*.30, y0), (x0+w*.48, y0), (x0+w*.30, y1), (x0+w*.12, y1)], fill=None, outline=None)
    for k in range(bars): cx = x0+w*(k+1)/(bars+1); d.rectangle((cx-6, y0, cx+6, y1), fill=fr)
    if lit:
        warm = h(rng.choice(['#FFD89A', '#FFE9C4', '#FFC978', '#F4F0E0']))
        for k in range(int(y1-y0)): e.line((x0, y0+k, x1, y0+k), fill=mix(warm, (40, 24, 8), abs(k/(y1-y0)-.35)*.8))
        for k in range(bars): cx = x0+w*(k+1)/(bars+1); e.rectangle((cx-6, y0, cx+6, y1), fill=(0, 0, 0))
for r in range(7):
    c, fr = h(WALL[r]), h(FRAME[r]); flat = r == 6
    for col in range(8):
        x, y = col*T, r*T; wall(x, y, c, TEX[r]); cur = rng.choice(['#F3EFE2', '#E9C9A8', '#C9D8C0', '#E6D5DE'])
        if col == 0: glass(x+96, y+150, x+416, y+390, fr, True, cur)
        elif col == 1: glass(x+176, y+150, x+336, y+310, fr, r % 2 == 0, None, 1)
        elif col == 2:
            glass(x+80, y+110, x+432, y+440, fr, r % 3 != 1, cur)
            rail = h('#F2F2EE') if r % 2 else h('#59626E')
            if flat: d.rectangle((x, y+318, x+T, y+470), fill=mix(c, (255, 255, 255), .3)); d.rectangle((x, y+306, x+T, y+322), fill=h('#8E979F')); e.rectangle((x, y+306, x+T, y+470), fill=(0, 0, 0))
            else:
                d.rectangle((x, y+322, x+T, y+336), fill=rail); d.rectangle((x, y+462, x+T, y+476), fill=rail)
                for k in range(0, T, 22): d.rectangle((x+k, y+336, x+k+7, y+462), fill=rail)
        elif col == 3:
            d.rectangle((x+70, y, x+86, y+T), fill=mix(c, (90, 90, 90), .35))
            for k in (120, 380): d.rectangle((x+62, y+k, x+94, y+k+10), fill=mix(c, (60, 60, 60), .5))
            d.rectangle((x+330, y+200, x+390, y+240), fill=mix(c, (0, 0, 0), .22))
            for k in range(5): d.line((x+334, y+206+k*7, x+386, y+206+k*7), fill=mix(c, (0, 0, 0), .45), width=2)
        elif col == 4:
            dc = h(rng.choice(['#6B3F26', '#2E4A3D', '#8B2F2F', '#24364F', '#4A4038']))
            d.rectangle((x+120, y+80, x+400, y+104), fill=mix(c, (0, 0, 0), .3))
            d.rectangle((x+164, y+120, x+348, y+T), fill=fr); d.rectangle((x+178, y+132, x+334, y+T), fill=dc)
            d.rectangle((x+228, y+160, x+284, y+430), fill=h('#B9D3DE')); d.rectangle((x+196, y+300, x+206, y+360), fill=h('#E6E6E6'))
            d.ellipse((x+392, y+180, x+432, y+232), fill=h('#FFF3CF')); e.ellipse((x+384, y+172, x+440, y+240), fill=h('#FFD892')); e.rectangle((x+228, y+160, x+284, y+430), fill=h('#C88F48'))
            d.rectangle((x+392, y+300, x+440, y+340), fill=h('#B23B34'))
            d.rectangle((x+110, y+T-26, x+402, y+T), fill=h('#B9B2A6'))
        elif col == 5:
            d.rectangle((x+30, y+90, x+T-30, y+T), fill=mix(c, (0, 0, 0), .4)); s = h('#C6CCD2') if r % 2 else h('#9A8F80')
            for k in range(100, T, 20): d.rectangle((x+42, y+k, x+T-42, y+k+15), fill=mix(s, (0, 0, 0), .05*(k//20 % 2)))
        elif col == 6:
            glass(x+70, y+150, x+290, y+360, fr, r % 2 == 1, cur)
            d.rectangle((x+336, y+340, x+484, y+450), fill=h('#E9EBEA')); d.ellipse((x+350, y+350, x+436, y+440), fill=h('#A9B0B5')); d.ellipse((x+366, y+366, x+420, y+424), fill=h('#70787E'))
            d.rectangle((x+404, y, x+414, y+340), fill=h('#EDEBE4'))
        else:
            ac = h(['#E0533D', '#2F7BC4', '#3E9A5E', '#F0A62B', '#7C5BB0', '#D8406A', '#2C3A52'][r])
            d.rectangle((x, y, x+T, y+96), fill=ac); d.rectangle((x, y+96, x+T, y+108), fill=mix(ac, (0, 0, 0), .35))
            for k in range(6): d.rounded_rectangle((x+90+k*58, y+30, x+90+k*58+38, y+66), 8, fill=(255, 255, 255))
            e.rectangle((x, y, x+T, y+96), fill=mix(ac, (0, 0, 0), .2))
            glass(x+24, y+130, x+T-24, y+490, h('#3A434F'), True, None, 3)
            for k in range(7): d.rectangle((x+40+k*62, y+360+rng.randrange(30), x+40+k*62+46, y+486), fill=h(rng.choice(['#D9794B', '#7FA96B', '#E4C35A', '#A9C3D6', '#C96A7A'])))
PAL = ['#7A4A3A', '#4C5A6B', '#39424E', '#8E5B3E', '#5F6E5A', '#2F4F7A', '#A3A7AB', '#6F6A66',     # roofs 0-7
       '#C9C4BA', '#B7B2A8', '#8E9296', '#5D6268', '#F2F0EA', '#E8463C', '#2F7BE0', '#F2C14E',      # 8-15 walls/asphalt/car paints
       '#7BBF8E', '#B7C0CA', '#23272F', '#34506B', '#FFFFFF', '#D8B98A', '#7DB45C', '#4E8F45',      # 16-23
       '#A97B50', '#C9B48F', '#D9D2C5', '#9AA3AD', '#C8202E', '#FFF2C8', '#86A35A', '#6B4A33']      # 24-31
q = T//2
for i, c in enumerate(PAL):
    x, y = (i % 16)*q, 7*T+(i//16)*q; d.rectangle((x, y, x+q, y+q), fill=h(c))
    if i < 8:
        for k in range(0, q, 32): d.rectangle((x, y+k, x+q, y+k+4), fill=mix(h(c), (0, 0, 0), .16))
        for k in range(0, q, 64): d.rectangle((x+k, y, x+k+3, y+q), fill=mix(h(c), (0, 0, 0), .10))
    if i == 11:
        for _ in range(1500): px, py = x+rng.randrange(q), y+rng.randrange(q); d.point((px, py), fill=mix(h(c), (255, 255, 255), rng.random()*.2))
    if i == 29: e.rectangle((x, y, x+q, y+q), fill=h(c))
D = sys.argv[1]
im.resize((2048, 2048), Image.LANCZOS).save(D+'/town_atlas.png'); em.resize((2048, 2048), Image.LANCZOS).save(D+'/town_atlas_lit.png')
