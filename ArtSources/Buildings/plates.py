"""Card and nameplate compositions, not crops of the battlefield UI."""
from math import cos, sin, pi
from random import Random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from paint import angles, motif, rgb, point


# Sky, high haze, sun, far silhouette, low silhouette, foreground; plus the graphic nameplate pigments.
PALETTES = {
    'protocol_core': ('325c7f','a0cdd1','ebf9dd','669c9f','44757e','254f67','366f80','264553','9ce3d0'),
    'favonius_banner': ('507cb0','b3d5d9','f4ecd1','8eac8e','608886','4b765d','4b7395','2e496a','efd49b'),
    'good_hunter': ('b88983','efc29c','fff1c8','c18d80','9c7076','7b625c','945355','663e48','f8d7a1'),
    'alchemy_workshop': ('6d87a8','aaddc7','e6f4d0','80a7a2','547e7c','446d65','447e7c','365669','ccf1be'),
    'favonius_cathedral': ('6182ac','bad0df','fff5dc','9babb4','7d98a5','627d8d','6b899b','495975','f4e3b2'),
    'knights_of_favonius': ('5c7d9d','d0cfc6','fbf0d7','a9aba6','7c8e91','5a727e','666883','3f5069','f0d1a2'),
}

BADGES = dict(zip(PALETTES,('star','wings','stag','flask','lily','wings')))


def bg(w,h,colors, name=False):
    top,bot,light=map(rgb,colors)
    y,x=np.ogrid[0:1:h*1j,0:1:w*1j]
    u=(y*.76+x*.22 if name else np.clip(y/.82,0,1))[:,:,None]
    bloom=np.exp(-(((x-(.80 if name else .32)) * 1.65)**2+((y-.28)*1.57)**2)*3.2)[:,:,None]
    grain=(.55*np.sin(1381*x+713*y)*np.sin(314*y-127*x)+.44*np.sin(68*y-32*x+3*np.sin(17*x+12*y)))[:,:,None]
    texture=(np.array(top)+(np.array(bot)-np.array(top))*u)*(1-bloom*.31)+np.array(light)*bloom*.31
    return Image.fromarray(np.uint8(np.clip(texture+grain*1.14,0,255))).convert('RGBA')


def bez(a,b,c,d,steps=20):
    return [point(point(point(a,b,t),point(b,c,t),t),point(point(b,c,t),point(c,d,t),t),t)
            for i in range(steps+1) if (t:=i/steps)>=0]


def contour(d, paths, fill, line=None, width=1):
    points=[]
    for path in paths: points.extend(bez(*path) if len(path)==4 else path)
    if fill: d.polygon(points, fill=fill)
    if line: d.line(points, fill=line, width=width, joint='curve')


def cloud(d,x,y,w,h, color):
    def p(a,b): return x+a*w,y+b*h
    outlines=[[(0,.67),(.03,.31),(.26,.26),(.37,.45)],[(.37,.45),(.33,.31),(.56,-.39),(.67,.14)],
              [(.67,.14),(.76,.12),(.75,.35),(.80,.41)],[(.8,.41),(.83,.23),(1.00,.38),(1.03,.73)],
              [(1.03,.73),(.86,.95),(.19,.97),(-.06,.82)], [(-.06,.82),(-.18,.74),(-.08,.72),(0,.67)]]
    contour(d,[[p(a,b) for a,b in seg] for seg in outlines],color)


def windmill(d,x,y,s,c,bright):
    d.polygon([(x-s*.50,y),(x-s*.34,y-s),(x+s*.34,y-s),(x+s*.50,y)],fill=c)
    d.polygon([(x-s*.46,y-s*.96),(x+s*.46,y-s*.96),(x,y-s*1.43)],fill=c)
    for i in range(4):
        a=(i+.41)*pi/2; b=y-s*.88
        vx,vy=cos(a),sin(a); nx,ny=-vy,vx
        def at(r,t): return x+(vx*r+nx*t)*s,b+(vy*r+ny*t)*s
        d.line([at(.02,0),at(1.11,0)],fill=c,width=max(1,int(s*.032)))
        d.polygon([at(.23,.015),at(1.11,.015),at(1.02,.224),at(.3,.224)],fill=bright)
        for f in (.35,.52,.69,.86): d.line([at(f,.01),at(f,.221)],fill=c,width=1)


def bird(d,x,y,s,c, a=1):
    contour(d,[[(x-s,y-s*.33),(x-s*.49,y-s*.42),(x-s*.14,y-s*.15),(x,y+s*.02)],
               [(x,y+s*.02),(x+s*.21,y-s*.42*a),(x+s*.68,y-s*.30*a),(x+s*.92,y-s*.18*a)]],None,c,2)


def badge(d,kind,x,y,s,c):
    for p in motif(kind): d.polygon([(x+a*s,y-b*s) for a,b in p],fill=c)


def vine(d, x,y,scale, flip, ink, light, flower, seed):
    rng=Random(seed)
    def at(u,v): return x+u*scale*flip,y-v*scale
    def stem(t): return .43*t*t-.11*t,t
    d.line([at(*stem(i/24)) for i in range(25)],fill=ink,width=max(1,round(scale*.021)))
    for i in range(9):
        u,v=stem(.16+i*.092); sign=(-1)**i
        r=rng.uniform(.15,.24)*(1-i*.045); span=rng.uniform(.11,.18)
        tip=(u+sign*r,v+span); joint=(u+sign*r*.48,v+span*.43)
        contour(d,[[at(u,v),at(joint[0]-sign*.08,joint[1]+.06),at(tip[0]-sign*.027,tip[1]+.02),at(*tip)],
                   [at(*tip),at(joint[0]+sign*.05,joint[1]-.061),at(joint[0]+sign*.026,joint[1]-.05),at(u,v)]],
                light if i%3==0 else ink)
        if i%3==1:
            h=(u-sign*.04,v+.10)
            d.line([at(u,v),at(*h)],fill=ink,width=max(1,round(scale*.012)))
            X,Y=at(*h); r=scale*.025
            d.ellipse((X-r,Y-r,X+r,Y+r),fill=flower)


def card(slug, subject):
    p = PALETTES[slug]
    seed=sum(ord(c) for c in slug)
    rng=Random(seed)
    w,h=800,1200
    im=bg(w,h,p[:3]); layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    top, mist, sun, far, near, low=map(rgb,p[:6])
    special = slug=='protocol_core'
    for x,y,ww,hh in [(-66,202,327,76),(431,174,372,89),(626,365,245,48),(-131,393,399,85),
                       (190,462,224,45),(-30,530,338,59),(543,489,299,49)]:
        cloud(d,x+rng.randint(-48,48),y+rng.randint(-23,23),ww,hh,(*sun,107))
        cloud(d,x+14,y+11,ww*.81,hh*.55,(*mist,99))
    im.alpha_composite(layer.filter(ImageFilter.GaussianBlur(2.2)))
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    for z,base,col in [(0,548,far),(1,635,near),(2,761,low)]:
        outline=[]
        for i in range(33):
            x=i*w/32
            y=base-(42+z*13)*sin(i*.165+z*2+seed*.017)-(23+z*8)*sin(i*.361+z*1.6)-rng.randint(0,12)
            outline.append((x,y))
        d.polygon(outline+[(w,h),(0,h)],fill=(*col, 229 if z==2 else 168))
        # Broad strokes on hills instead of a perfectly flat silhouette.
        for i in range(0,36,3):
            xx=i*w/34; yy=base+35+45*sin(i*.27+z)
            d.polygon([(xx-45,yy),(xx+14,yy-7),(xx+116,yy+22),(xx+38,yy+14)],fill=(*mist,22))
        if z!=1: continue
        for x in range(-23,w,42):
            y = base+18+23*sin(x*.02)+rng.randint(-10,14)
            s=rng.randint(19,38)
            c=(*near,223)
            if special:
                x+=rng.randint(-7,12)
                d.polygon([(x,y),(x+s*.15,y-s),(x+s*.72,y-s*1.10),(x+s*.56,y+s*.14)],fill=c)
                if x%4==1: d.polygon([(x+s*.45,y+s*.3),(x+s*.78,y+.6*s),(x+s*.91,y+.33*s)],fill=(*far,179))
            else:
                d.rectangle((x,y-s*.74,x+s,y),fill=c)
                d.polygon([(x-4,y-s*.66),(x+s*.53,y-s*1.18),(x+s+4,y-s*.74)],fill=c)
                d.rectangle((x+s*.45,y-s*.48,x+s*.61,y-s*.19),fill=(*far,143))
        if not special:
            city = slug in ('good_hunter','knights_of_favonius','favonius_cathedral')
            for xx,yy,s in ([(69,635,70),(726,660,64)] if city else [(118,627,65),(715,671,51)]):
                windmill(d,xx,yy,s,(*near,205),(*mist,155))
    for x,y,s in [(587,296,15),(653,327,10),(681,308,7),(167,373,9)]:
        if not special: bird(d,x,y,s,(*far,145))
    im.alpha_composite(layer.filter(ImageFilter.GaussianBlur(1.45)))

    # Foreground terrace catches warmer bounced light and grounds the silhouette.
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    patio=slug not in ('favonius_banner','protocol_core')
    terrain=tuple(round(a*.52+b*.48) for a,b in zip(low,far)) if patio else low
    contour(d,[[(-40,941),(277,864),(554,848),(841,919)],[(841,919),(853,964),(854,1097),(861,1209)],
               [(861,1209),(-40,1209),(-40,941)]],(*terrain,255))
    for j in range(7):
        y=935+j*16+j*j*2.7
        for i in range(-2,9):
            x=(i+.45*(j%2))*(116+j*9)-18
            c=tuple(max(0,min(255,t+rng.randint(-10,15))) for t in terrain)
            d.polygon([(x,y+9),(x+105+j*9,y+8-rng.randint(0,3)),(x+116+j*9,y+17+j*4),(x-7,y+16+j*4)],
                      fill=(*c,220) if patio else (*c,75))
    im.alpha_composite(layer.filter(ImageFilter.GaussianBlur(1)))
    subj=subject.copy()
    subj.thumbnail((762,887),Image.Resampling.LANCZOS)
    px=(w-subj.width)//2
    py=1015-subj.height
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    d.ellipse((px+subj.width*.04,py+subj.height-56,px+subj.width*.98,py+subj.height+22),fill=(34,37,48,116))
    im.alpha_composite(layer.filter(ImageFilter.GaussianBlur(17)))
    im.alpha_composite(subj,(px,py))
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    if not special:
        foreground=tuple(round(t*.64) for t in low); lit=tuple(round(t*1.04) for t in far)
        if slug=='good_hunter': foreground=(79,102,72); lit=(143,161,120)
        vine(d,9,1194,233,1,(*foreground,230),(*lit,224),(*sun,205),seed)
        vine(d,810,1228,305,-1,(*foreground,230),(*lit,215),(*sun,226),seed+1)
        vine(d,75,1212,139,1,(*foreground,216),(*lit,207),(*sun,190),seed+2)
    for i in range(49):
        x,y=rng.randint(29,778),rng.randint(59,1158)
        if 125<x<672 and 455<y<1000: continue
        s=rng.choice([1,1,1,2,2,3,5])
        d.polygon([(x-s,y+1),(x+2*s,y-s),(x+s,y+s),(x,y+s+2)],fill=(*sun,rng.randint(68,163)))
    # Tonal metal detailing is inset and only frames the illustration; UI owns rarity/title.
    for s in (-1,1):
        x=24 if s<0 else w-25
        for f in (-1,1):
            y=26 if f<0 else h-27
            col=(*sun,130)
            d.line([(x,y-f*112),(x,y-f*19),(x-s*14,y),(x-s*108,y)],fill=col,width=2)
            d.line([(x-s*7,y-f*76),(x-s*7,y-f*23),(x-s*18,y-f*7),(x-s*71,y-f*7)],fill=(*sun,65),width=1)
            badge(d,'diamond',x-s*17,y-f*17,10,col)
    d.line([(w//2-53,60),(w//2-14,60)],fill=(*sun,130),width=2)
    d.line([(w//2+14,60),(w//2+53,60)],fill=(*sun,130),width=2)
    badge(d,BADGES[slug],w//2,60,27,(*sun,162))
    im.alpha_composite(layer)
    return im.convert('RGB')


def portrait(illustration, subject, slug):
    # The circular unit avatar mask reads the principal silhouette at 40 px.
    src=illustration.crop((60,335,740,1015)).resize((448,448),Image.Resampling.LANCZOS).convert('RGBA')
    im=bg(448,448,PALETTES[slug][6:9]); im.alpha_composite(src.filter(ImageFilter.GaussianBlur(26)))
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    q=rgb(PALETTES[slug][-1])
    for r in (193,206,230): d.ellipse((224-r,224-r,224+r,224+r),outline=(*q,112),width=2)
    im.alpha_composite(layer)
    s=subject.copy(); s.thumbnail((414,420),Image.Resampling.LANCZOS)
    im.alpha_composite(s,((448-s.width)//2,224-s.height//2+4))
    return im.convert('RGB')


def namecard(slug):
    palettes=PALETTES[slug]
    top, bot, accent=map(rgb,palettes[6:9]); w,h=840,400
    im=bg(w,h,(bot,top,accent),name=True)
    layer=Image.new('RGBA',im.size); d=ImageDraw.Draw(layer)
    mark=BADGES[slug]; seed=sum(map(ord,slug)); rng=Random(seed)
    # Every nameplate has its own engraving around a shared badge. The left stays quiet behind UI type.
    soft=(*accent,44); faint=(*accent,23); ink=(*bot,139); warm=(*accent,162)
    for i in range(5):
        y=263+i*47
        contour(d,[[(-47,y-3),(244,y+61),(215,y-165),(585,y-123)],
                   [(585,y-123),(663,y-112),(760,y-77),(892,y-146)]],None,faint,1+i%2)
    if slug=='favonius_cathedral':
        for x,y,r in [(669,186,164),(669,186,151),(669,186,138),(386,348,104)]:
            d.ellipse((x-r,y-r,x+r,y+r),outline=soft,width=2)
        for i in range(12):
            g=i*pi/6
            f=lambda a,k:(669+cos(a+g)*k,186+sin(a+g)*k)
            contour(d,[[f(0,46),f(.22,72),f(.31,108),f(0,135)],[f(0,135),f(-.31,108),f(-.22,72),f(0,46)]],ink,soft,2)
        d.arc((634,151,704,221),0,360,fill=warm,width=2)
    elif slug=='good_hunter':
        for x,y,s in [(508,165,252),(807,382,224),(621,340,153)]:
            vine(d,x,y,s,-1 if x>600 else 1,soft,faint,warm,seed+x)
        for r in (135,148,161): d.arc((657-r,182-r,657+r,182+r),-160,165,fill=soft,width=2)
        for r in (138,161): d.arc((657-r,182-r,657+r,182+r),48,228,fill=warm,width=1)
    elif slug in ('protocol_core','alchemy_workshop'):
        for i in range(6):
            r=79+i*18
            d.arc((657-r,198-r,657+r,198+r),i*31,i*31+307,fill=soft if i%2 else ink,width=2)
        for i,t in enumerate(angles(8,pi/8)):
            for r in (139,176): badge(d,'diamond',657+r*cos(t),198+r*sin(t),22-i%2*4,soft)
        for r,n in [(134,3),(102,4),(150,6)]:
            pts=[(657+r*cos(a),198+r*sin(a)) for a in angles(n,pi/2)]
            d.line(pts+pts[:1],fill=soft,width=2)
    elif slug=='knights_of_favonius':
        for x0,y0,sc,a in [(274,284,1,faint),(398,225,1.3,soft),(792,108,1.0,soft)]:
            p=[(-80,55),(-80,6),(-58,6),(-58,-26),(-41,-26),(-41,-59),(-25,-59),(-25,-31),
               (-9,-31),(-9,-54),(8,-54),(8,-30),(34,-30),(34,-2),(71,-2),(71,5),(85,5),(85,50)]
            d.polygon([(x0+x*sc,y0+y*sc) for x,y in p],fill=a)
        shield=[(541,105),(654,79),(777,105),(773,237),(748,285),(654,334),(573,288),(546,233),(541,105)]
        d.line(shield,fill=warm,width=2,joint='curve')
        d.line([point(i,(654,200),.055) for i in shield],fill=soft,width=2,joint='curve')
    else:
        for i in range(5):
            contour(d,[[(252+i*33,339),(534,408-i*22),(591-i*6,211-i*17),(791,100-i*32)],
                       [(791,100-i*32),(817,79-i*30),(838,63-i*34),(850,62-i*35)]],None,soft,2)
        for x,y,r in [(672,192,109),(672,192,129),(682,196,157)]:
            d.arc((x-r,y-r,x+r,y+r),53,280,fill=soft,width=2)
    x,y=(654,192) if slug!='favonius_cathedral' else (669,186)
    sz=184 if slug!='favonius_cathedral' else 132
    badge(d,mark,x+3,y+4,sz,ink)
    badge(d,mark,x,y,sz,warm)
    for i in range(21):
        xx,yy=rng.randint(34,827),rng.randint(26,374)
        if abs(xx-x)<97 and abs(yy-y)<103: continue
        badge(d,'diamond',xx,yy,rng.randint(3,10),(*accent,rng.randint(47,132)))
    for xx,s in [(20,1),(819,-1)]:
        for yy,t in [(20,1),(379,-1)]:
            d.line([(xx,yy+t*43),(xx,yy+t*9),(xx+s*10,yy),(xx+s*70,yy)],fill=soft,width=2)
            badge(d,'diamond',xx+s*9,yy+t*9,10,warm)
    im.alpha_composite(layer)
    return im.convert('RGB')
