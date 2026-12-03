import math,urllib.request,os,gzip,json,collections,sys
MLON=111320*math.cos(math.radians(35.694))
def vi(b,i):
    r=s=0
    while 1:
        c=b[i];i+=1;r|=(c&127)<<s;s+=7
        if c<128:return r,i
def fields(b):
    i=0
    while i<len(b):
        k,i=vi(b,i);w=k&7
        if w==0:v,i=vi(b,i)
        elif w==2:
            n,i=vi(b,i);v=b[i:i+n];i+=n
        elif w==5:v=b[i:i+4];i+=4
        elif w==1:v=b[i:i+8];i+=8
        yield k>>3,v
def packed(b):
    i=0;o=[]
    while i<len(b): v,i=vi(b,i);o.append(v)
    return o
def zz(n): return (n>>1)^-(n&1)
def tile(b):
    out={}
    for f,v in fields(b):
        if f!=3: continue
        name='';ext=4096;feats=[];keys=[];vals=[]
        for g,x in fields(v):
            if g==1:name=x.decode()
            elif g==5:ext=x
            elif g==2:feats.append(x)
            elif g==3:keys.append(x.decode())
            elif g==4:
                for h,y in fields(x): vals.append(y.decode() if h==1 else y)
        fl=[]
        for ft in feats:
            t=0;geo=[];tg=[]
            for g,x in fields(ft):
                if g==3:t=x
                elif g==4:geo=packed(x)
                elif g==2:tg=packed(x)
            rings=[];cur=[];x=y=0;i=0
            while i<len(geo):
                c=geo[i]&7;n=geo[i]>>3;i+=1
                if c==7: 
                    rings.append(cur);cur=[];continue
                for _ in range(n):
                    x+=zz(geo[i]);y+=zz(geo[i+1]);i+=2
                    if c==1 and cur: rings.append(cur);cur=[]
                    cur.append((x,y))
            if cur:rings.append(cur)
            fl.append((t,rings,{keys[tg[j]]:vals[tg[j+1]] for j in range(0,len(tg),2)}))
        out[name]=(ext,fl)
    return out
Z=16
def tx(lon):return (lon+180)/360*2**Z
def ty(lat):return (1-math.asinh(math.tan(math.radians(lat)))/math.pi)/2*2**Z
def ll(x,y):return x/2**Z*360-180, math.degrees(math.atan(math.sinh(math.pi*(1-2*y/2**Z))))
def uni(lon,lat): return -(lon-139.5025)*MLON, -(lat-35.694)*110940
if __name__=='__main__':
    res=collections.defaultdict(list);os.makedirs('t',exist_ok=True);bad=0
    for X in range(int(tx(139.4915)),int(tx(139.5090))+1):
        for Y in range(int(ty(35.7030)),int(ty(35.6840))+1):
            p=f't/{Z}_{X}_{Y}.pbf'
            if not os.path.exists(p):
                try:
                    r=urllib.request.urlopen(urllib.request.Request(f'https://cyberjapandata.gsi.go.jp/xyz/experimental_bvmap/{Z}/{X}/{Y}.pbf',headers={'User-Agent':'game-map-tool/1.0'}),timeout=30).read()
                    open(p,'wb').write(r)
                except Exception as e: bad+=1;print(X,Y,e);continue
            b=open(p,'rb').read()
            if b[:2]==b'\x1f\x8b':b=gzip.decompress(b)
            for n,(ext,fl) in tile(b).items():
                for t,rings,tg in fl:
                    res[n].append((t,[[uni(*ll(X+a/ext,Y+c/ext)) for a,c in r] for r in rings],tg))
    print('bad',bad)
    for n,v in res.items(): print(n,len(v),collections.Counter(x[2].get('ftCode') for x in v).most_common(6))
    json.dump({k:res[k] for k in('building','road','waterarea','structurea') if k in res},open('gsi.json','w'),default=str)
    xs=[p for t,r,g in res['building'] for p in r[0]]
    print(min(p[0] for p in xs),max(p[0] for p in xs),min(p[1] for p in xs),max(p[1] for p in xs))
