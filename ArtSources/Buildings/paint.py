"""Orthographic cel painter for the Mondstadt building art set. No source textures.

World coordinates are right, toward the facade, up. Emission travels through the
same depth buffer as the paint so mullions and overlapping roofs occlude it.
"""
from dataclasses import dataclass
from math import cos, sin, pi, ceil, radians
from random import Random
import numpy as np
from PIL import Image, ImageFilter


def rgb(code):
    return tuple(int(code[i:i+2], 16) for i in (0, 2, 4)) if isinstance(code, str) else code


def tone(c, scale):
    return tuple(round(min(255, v * scale)) for v in rgb(c))


def point(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


STONE, TRIM, MORTAR, SLATE = 'd8c8a9', 'f1dec0', 'b2a288', '607580'
TIMBER, EDGE = '593c42', '896050'
JADE, TERRA, BLUE = '548887', 'af5a4d', '3b6495'
GOLD, CREAM, DARK = 'ddaa58', 'f6e5bb', '364653'
WINDOW, AMBER, AQUA = '365866', 'fff3a7', '91fff1'
LAMP = 'ffb777'


@dataclass
class Face:
    vertices: tuple
    color: tuple
    lamp: tuple
    grain: float
    part: str


class Model:
    def __init__(self, seed):
        self.faces = []
        self.roll = Random(seed)
        self.part = 'base'

    def face(self, vertices, color, lamp='000000', grain=1):
        if len(vertices) >= 3:
            self.faces.append(Face(tuple(vertices), rgb(color), rgb(lamp), grain, self.part))

    def quad(self, plane, a, b, c, d, color, lamp='000000', grain=1):
        self.face([plane(a, c), plane(b, c), plane(b, d), plane(a, d)], color, lamp, grain)

    def line(self, plane, a, b, w, color, lamp='000000'):
        x, y = b[0]-a[0], b[1]-a[1]
        l = max(1e-6, (x*x+y*y)**0.5)
        dx, dy = -y*w/(2*l), x*w/(2*l)
        self.face([plane(u+i*dx, v+i*dy) for (u, v), i in
                   [(a,-1),(b,-1),(b,1),(a,1)]], color, lamp, 0.18)

    def box(self, x, y, z, w, d, h, color, grain=1):
        rings = [ring(x, y, zz, w/2, d/2, 4, pi/4, square=True) for zz in (z, z+h)]
        self.rings(rings, color, grain=grain)

    def rings(self, layers, color, lamp='000000', grain=1):
        self.face(layers[-1], color, lamp, grain)
        self.face(layers[0][::-1], color, lamp, grain)
        for a,b in zip(layers, layers[1:]):
            for i in range(len(a)):
                j = (i+1) % len(a)
                self.face([a[i],a[j],b[j],b[i]], color, lamp, grain)

    def lathe(self, x, y, profile, color, n=10, lamp='000000', angle=pi/8):
        self.rings([ring(x, y, z, r, r, n, angle) for z,r in profile], color, lamp)

    def gem(self, x, y, z, r, h, color, lamp='000000', n=6):
        self.lathe(x, y, [(z,.005),(z+h*.34,r*.76),(z+h*.62,r),(z+h,.004)], color, n, lamp)

    def glyph(self, plane, x, z, s, kind, color, lamp='000000'):
        for poly in motif(kind):
            self.face([plane(x+s*u, z+s*v) for u,v in poly], color, lamp, .12)

    def bands(self, x, y, w, d, levels, color=TRIM):
        for z, h in levels:
            self.box(x,y,z,w,d,h,color,.52)
            self.box(x,y,z+h*.66,w+.045,d+.045,h*.26,tone(color,1.04),.30)

    def platform(self, x, y, w, d, levels):
        for z,h,margin in levels:
            self.box(x,y,z,w+margin,d+margin,h,STONE)
            self.box(x,y,z+h-.042,w+margin+.025,d+margin+.025,.042,TRIM,.55)

    def ashlar(self, plane, x1, x2, z1, z2, color=STONE, cell=(.43,.22)):
        row = 0
        z = z1
        while z < z2 - .022:
            ztop = min(z2, z + cell[1] * self.roll.uniform(.85,1.12))
            u = x1
            while u < x2-.02:
                width = self.roll.uniform(.72,1.25) * cell[0]
                if u == x1 and row%2: width *= .53
                end = min(x2, u + width)
                if end-u > .029:
                    smooth = self.roll.uniform(.916,1.043)
                    q = [(u+.009,z+.009),(end-.012,z+.009),(end-.009,ztop-.023),
                         (end-.026,ztop-.009),(u+.014,ztop-.008),(u+.006,ztop-.016)]
                    self.face([plane(a,b) for a,b in q],tone(color,smooth),grain=.85)
                u = end
            z = ztop
            row += 1

    def masonry(self, x,y,z,w,d,h,color=STONE, cell=(.43,.22)):
        self.box(x,y,z,w,d,h,tone(color,.90))
        self.ashlar(front(y+d/2+.001),x-w/2,x+w/2,z,z+h,color,cell)
        self.ashlar(side(x+w/2+.001),-y-d/2,-y+d/2,z,z+h,color,cell)

    def quoin(self,x,y,z,w,d,h, pitch=.3):
        for i in range(ceil(h/pitch)):
            zz=z+i*pitch
            hh=min(pitch-.017,z+h-zz)
            if hh<=0: break
            l=.18+(i%2)*.09
            for u in (-1,1):
                self.box(x+u*(w/2-l*.42),y+d/2-.052,zz,l,.16,hh,TRIM,.70)
            self.box(x+w/2-.052,y-d/2+l*.42,zz,.16,l,hh,TRIM,.70)

    def tile(self, a, b, c, d, rows, cols, color):
        """Hand-laid overlapping slate, in courses from the eave up."""
        n = np.cross(np.subtract(b,a),np.subtract(d,a))
        n = n / np.linalg.norm(n)
        if n[2]<0: n=-n
        self.face([a,b,c,d],tone(color,.68),grain=.5)
        for j in range(rows):
            for i in range(-1,cols):
                shift = .48*(j%2)
                l,r = max(0,(i+shift)/cols), min(1,(i+shift+1)/cols)
                if r-l < .018: continue
                lo=(j+.028)/rows
                hi=(j+.983)/rows
                g=(r-l)*.08
                if j==0: lo=.004
                variation = self.roll.uniform(.86,1.13) + .065*j/rows
                def at(u,v,edge):
                    p = point(point(a,b,u), point(d,c,u), v)
                    return tuple(np.add(p, n*edge))
                edge=.011+self.roll.random()*.008
                pts = [(l+g,lo+.105/rows),(l+g*1.7,lo+.026/rows),(l+(r-l)*.34,lo),
                       (r-g*2.7,lo+.013/rows),(r-g,lo+.116/rows),(r-g,hi),(l+g,hi)]
                q = [at(u,v,edge if v<lo+.5/rows else .008) for u,v in pts]
                self.face(q,tone(color,variation),grain=.90)
                self.face([q[1],q[2],q[3],at(r-g*2.7,lo+.12/rows,edge+.001),
                           at(l+g*1.7,lo+.131/rows,edge+.001)],tone(color,variation*1.12),grain=.57)

    def gable(self,x,y,z,w,d,h,color,wall=STONE, along='y', rows=9,cols=12):
        def at(u,v,h):
            return (x+u,y+v,z+h) if along=='y' else (x+v,y+u,z+h)
        a,b,c,d0=[at(u,v,0) for u,v in [(-w/2,-d/2),(w/2,-d/2),(w/2,d/2),(-w/2,d/2)]]
        e,f=at(0,-d/2,h),at(0,d/2,h)
        self.face([a,b,e],wall); self.face([d0,c,f],wall)
        self.tile(a,d0,f,e,rows,cols,color); self.tile(b,c,f,e,rows,cols,color)
        self.beam(e,f,.045,tone(color,1.23))
        for start,end in ((a,e),(b,e),(c,f),(d0,f),(a,d0),(b,c)):
            self.beam(start,end,.063,TRIM if wall==STONE else EDGE)

    def steeple(self,x,y,z,w,h,color, rows=10, verts=4, angle=pi/4):
        a=ring(x,y,z,w/2,w/2,verts,angle, square=verts==4)
        b=ring(x,y,z+h,.022,.022,verts,angle)
        for i in range(verts):
            j=(i+1)%verts
            self.tile(a[i],a[j],b[j],b[i],rows,4,color)
            self.beam(a[i],b[i],.027,tone(color,1.22))
        self.lathe(x,y,[(z+h-.04,w*.10),(z+h+.015,w*.12),(z+h+.055,w*.069),
                      (z+h+.17,w*.029)],GOLD,n=8)
        self.gem(x,y,z+h+.127,w*.068,.12,'f3cd73',n=8)

    def beam(self, a,b,r,color,n=4):
        v=np.subtract(b,a); v=v/np.linalg.norm(v)
        p=np.cross(v,(0,1,0) if abs(v[1])<.9 else (0,0,1)); p=p/np.linalg.norm(p)*r
        q=np.cross(p,v)
        offsets=[p*cos(pi/4+2*pi*i/n)+q*sin(pi/4+2*pi*i/n) for i in range(n)]
        self.rings([[tuple(np.add(s,o)) for o in offsets] for s in (a,b)],color,grain=.8)

    def panel(self, plane, x,z,w,h, style='round', door=False, c=WINDOW, lamp=AMBER, frame=TRIM):
        # Offset each layer a few millimetres toward the viewer through Plane.lift.
        def shape(l,w,h,fill,light='000000'):
            poly=arch(w,h,style)
            self.face([plane(x+u,z+v,l) for u,v in poly],fill,light)
        shape(.009,w*1.21,h*1.047,tone(frame,.72))
        shape(.017,w*1.14,h*1.035,frame)
        shape(.025,w,h,'343b42')
        if style=='rect':
            shape(.031,w*.88,h*.94,c if not door else '895540',lamp if not door else '000000')
        else:
            shape(.031,w*.88,h*.957,c if not door else '895540',lamp if not door else '000000')
        p=lambda u,v: plane(u,v,.039)
        bar= 'ac7c54' if door else '9d8360'
        self.line(p,(x,z),(x,z+h*.94),w*.043,bar)
        for s in (-1,1):
            self.line(p,(x+w*.237*s,z+.025),(x+w*.237*s,z+h*.72),w*.035,bar)
        for i in range(1,5 if door else 4):
            y=z+h*(.12+i*.144)
            self.line(p,(x-w*.44,y),(x+w*.44,y),w*.042,bar)
        if door:
            for s in (-1,1):
                self.glyph(p,x+w*.17*s,z+h*.40,w*.23,'diamond',GOLD)
        elif style=='point':
            for y in (.22,.44,.66):
                self.glyph(p,x,z+h*y,w*.39,'diamond','bf9762')
        self.quad(p,x-w*.62,x+w*.62,z-.048,z+.004,frame)

    def rosette(self, plane,x,z,r):
        for depth, radius, color in [(0,r*1.21,'a48f78'),(.012,r*1.13,TRIM),(.024,r,'333f4b')]:
            self.face([plane(x+radius*cos(a),z+radius*sin(a),depth) for a in angles(40)],color)
        for i in range(12):
            a=i*pi/6
            pts=[(.13,a),(.56,a-.17),(.91,a),(.56,a+.17)]
            self.face([plane(x+r*s*cos(t),z+r*s*sin(t),.037) for s,t in pts],
                      ['6d9594','4d647f','a97a64'][i%3],['ffce85','89cfe7','ffab78'][i%3],.47)
        self.glyph(lambda u,v: plane(u,v,.047),x,z,r*.55,'star',GOLD)

    def lantern(self,x,y,z,s=1):
        self.lathe(x,y,[(z-.10*s,.028*s),(z-.045*s,.107*s),(z,.107*s)],'4c4749',6)
        self.lathe(x,y,[(z,.086*s),(z+.18*s,.109*s)],'a7704d',6,LAMP)
        for a in angles(6,pi/8):
            ca,sa=cos(a),sin(a)
            self.beam((x+.087*s*ca,y+.087*s*sa,z),(x+.113*s*ca,y+.113*s*sa,z+.184*s),.013*s,'594449')
        self.lathe(x,y,[(z+.178*s,.12*s),(z+.212*s,.116*s),(z+.273*s,.037*s),
                      (z+.301*s,.023*s)],'826251',6)
        self.gem(x,y,z+.285*s,.031*s,.061*s,GOLD,n=6)

    def pennant(self,x,y,z,w,h, color=BLUE, badge='wings', wind=.15, bar_part=None):
        def fabric(u,v,k=0):
            return x+u,y+wind*(cos(u*5.2/w)+.52*sin(v*2.8/h+u*5.8/w))+.012+k, z+v
        N=18
        lm=-w/2
        for i in range(N):
            l,r=lm+i*w/N,lm+(i+1)*w/N
            def hem(u): return -h+abs(u/w)*.31*h if color != BLUE else -h+max(0,.27-abs(u/w))*.86*h
            for q in range(11):
                a,b=q/11,(q+1)/11
                c=tone(color,.93+.092*cos((l/w+.22)*10.4+b*2.4)+b*.075)
                # Triangulated folds, with a large silhouette instead of a paper rectangle.
                self.face([fabric(l,a*hem(l)),fabric(r,a*hem(r)),fabric(r,b*hem(r)),fabric(l,b*hem(l))],c)
            for n in (1,2):
                v=.026*n*h
                self.face([fabric(l,hem(l)+v,.01),fabric(r,hem(r)+v,.01),
                           fabric(r,hem(r)+v+.011*h,.01),fabric(l,hem(l)+v+.011*h,.01)],GOLD,grain=.28)
        p=lambda u,v: fabric(u,v,.012)
        # A subdivided embroidery decal must follow the curved cloth instead of drawing through the fold.
        for poly in motif(badge):
            stamp=[(u*w*.74,-h*.43+v*w*.74) for u,v in poly]
            for i in range(N):
                l,r=lm+i*w/N,lm+(i+1)*w/N
                clipped = clip_column(stamp,l,r)
                if len(clipped)>2: self.face([p(u,v) for u,v in clipped],GOLD,grain=.43)
        for s in (-1,1):
            for i in range(9):
                self.line(p,(s*w*.465,(hem(s*w*.465)+.024*h)*i/9),(s*w*.465,(hem(s*w*.465)+.024*h)*(i+1)/9),.012*w,GOLD)
        previous = self.part
        if bar_part is not None: self.part = bar_part
        self.beam((x-w*.59,y+.048,z+.04),(x+w*.59,y+.048,z+.04),.035,GOLD,n=8)
        for s in (-1,1): self.gem(x+s*w*.61,y+.048,z-.002,.053,.085,GOLD,n=8)
        self.part = previous

    def foliage(self,x,y,z,w,h, bud=None):
        shades=['3d6854','54805b','628f5e','76a265','8ca767','a1b477']
        self.lathe(x,y,[(z,w*.28),(z+h*.22,w*.47),(z+h*.29,w*.49)],'a16955',8)
        for i in range(24):
            a=self.roll.uniform(0,2*pi); e=self.roll.uniform(.24,1)
            ca,sa=cos(a),sin(a)
            b=(x+w*.17*e*ca,y+w*.18*e*sa,z+h*.29)
            tip=(x+w*.6*e*ca,y+w*.6*e*sa,z+h*(1-e*.42)*self.roll.uniform(.67,1.15))
            mid=point(b,tip,.61)
            v=w*self.roll.uniform(.07,.17)
            q=(mid[0]+v*sa,mid[1]-v*ca,mid[2]); r=(mid[0]-v*sa,mid[1]+v*ca,mid[2])
            self.face([b,q,tip],shades[i%5]); self.face([b,r,tip],shades[i%5+1]);
            if bud and i%3==0: self.gem(*tip,w*.076,h*.09,bud,n=5)


def angles(n, s=0): return [s+2*pi*i/n for i in range(n)]


def ring(x,y,z,w,d,n,angle,square=False):
    k=2**.5 if square else 1
    return [(x+k*w*cos(a),y+k*d*sin(a),z) for a in angles(n,angle)]


def front(y): return lambda x,z,l=0: (x,y+l,z)
def side(x): return lambda u,z,l=0: (x+l,-u,z)


def arch(w,h,mode):
    r=w/2
    if mode=='rect': return [(-r,0),(r,0),(r,h),(-r,h)]
    a=min(r,h*.43) if mode=='round' else min(w*.83,h*.47)
    t=h-a
    if mode=='round': top=[(r*cos(i*pi/14),t+a*sin(i*pi/14)) for i in range(15)]
    else:
        top=[(r*cos(i*pi/16),t+a*(1-abs(cos(i*pi/16)))**.68) for i in range(17)]
    return [(-r,0),(r,0)]+top


def clip_column(poly, l, r):
    for x,s in ((l,1),(r,-1)):
        if not poly: break
        result=[]; prev=poly[-1]
        for cur in poly:
            if (s*(cur[0]-x)>=0)!=(s*(prev[0]-x)>=0):
                result.append(point(prev,cur,(x-prev[0])/(cur[0]-prev[0])))
            if s*(cur[0]-x)>=0: result.append(cur)
            prev=cur
        poly=result
    return poly


def motif(kind):
    diamond=[(0,.50),(.23,0),(0,-.50),(-.23,0)]
    wings=[[(.04,.02),(.25,.32),(.50,.45),(.45,.25),(.25,.09)],
           [(.06,-.10),(.45,.20),(.48,.07),(.35,-.056),(.15,-.15)],
           [(.06,-.185),(.33,-.105),(.30,-.231),(.06,-.365)]]
    leaf=[(0,.57),(.09,.24),(.22,.12),(.08,.02),(0,-.13),(-.08,.02),(-.22,.12),(-.09,.24)]
    if kind=='wings': return [diamond]+wings+[[(-x,z) for x,z in p] for p in wings]
    if kind=='star': return [[((.56 if i%2==0 else .19)*cos(a),(.56 if i%2==0 else .19)*sin(a))
                              for i,a in enumerate(angles(8,pi/2))],[(0,.62),(.16,0),(0,-.62),(-.16,0)]]
    if kind=='lily': return [leaf,[(x*.6+.32,z*.70-.12) for x,z in leaf],[(x*.6-.32,z*.70-.12) for x,z in leaf],
                             [(-.30,-.20),(.30,-.20),(0,-.49)]]
    if kind=='stag':
        antler=[(.07,.06),(.19,.26),(.18,.50),(.25,.34),(.35,.38),(.42,.52),(.39,.30),(.28,.24),(.20,.05)]
        ear=[(.09,.04),(.37,.15),(.28,-.055),(.12,-.07)]
        return [diamond[:1]+[(.13,.14),(.155,-.10),(.08,-.32),(0,-.40),(-.08,-.32),(-.155,-.10),(-.13,.14)]]+[
            [(s*x,z) for x,z in p] for p in (antler,ear) for s in (-1,1)]
    if kind=='flask': return [[(-.20,.46),(.20,.46),(.20,.38),(.12,.38),(.12,.15),(.39,-.31),(.36,-.42),
                               (-.36,-.42),(-.39,-.31),(-.12,.15),(-.12,.38),(-.20,.38)],
                              [(.18,.19),(.33,.31),(.39,.19),(.34,.08)]]
    return [diamond]


def basis(az, el):
    a,b=radians(az),radians(el)
    return np.array([[cos(a),-sin(a),0],[-sin(a)*sin(b),-cos(a)*sin(b),cos(b)],
                     [sin(a)*cos(b),cos(a)*cos(b),sin(b)]],dtype=np.float32)


def bounds(faces, axes):
    vertices=np.concatenate([f.vertices for f in faces],axis=0)
    pj=vertices @ axes.T
    return np.min(pj[:,:2],axis=0), np.max(pj[:,:2],axis=0)


@dataclass
class Framing:
    view: object
    low: object
    high: object
    scale: float
    width: int
    height: int
    pad: int

    def pixel(self, position):
        x, y, _ = np.array(position) @ self.view.T
        return ((x-self.low[0])*self.scale+self.pad, (self.high[1]-y)*self.scale+self.pad)


def framing(faces, view, resolution, pad):
    low, high = bounds(faces, view)
    scale = (resolution-2*pad)/max(high-low)
    w, h = np.ceil((high-low)*scale).astype(int)+2*pad
    return Framing(view, low, high, scale, int(w), int(h), pad)


def bake(model, bearing=28, elevation=25, resolution=940, pad=4, *, frame=None, parts=None):
    view=basis(bearing,elevation)
    key=basis(-36,50)
    faces = model.faces if parts is None else [f for f in model.faces if f.part in parts]
    def raster(canvas, render):
        axes,lo,hi,k,w,h,pad = (canvas.view, canvas.low, canvas.high, canvas.scale,
                                canvas.width, canvas.height, canvas.pad)
        depth=np.full((h,w),-10000,dtype=np.float32)
        paint=np.zeros((h,w,3),dtype=np.float32) if render else None
        lamp=np.zeros((h,w,3),dtype=np.uint8) if render else None
        grain=np.zeros((h,w),dtype=np.float32) if render else None
        for face in faces:
            a=np.asarray(face.vertices,dtype=np.float32)
            proj = a @ axes.T
            proj[:,0]=(proj[:,0]-lo[0])*k+pad
            proj[:,1]=(hi[1]-proj[:,1])*k+pad
            if render:
                n=np.cross(a[1]-a[0],a[-1]-a[0]); area=np.linalg.norm(n)
                if area<.0000001: continue
                n/=area
                if np.dot(n,axes[2])<0: n=-n
                sun=max(0,np.dot(n,key[2])); top=max(0,n[2]); bounce=max(0,n[1])
                y=np.clip(np.mean(a[:,2])*.63,0,1)
                color=np.array(face.color,dtype=np.float32) * np.array([
                    .72+.268*sun+.069*top+.022*bounce,
                    .745+.234*sun+.059*top+.017*bounce,
                    .824+.147*sun+.043*top+.012*bounce]) * (.95+.07*y)
            # Ear-fan from a 2D winding-aware triangulation for planar concave decals.
            for ia,ib,ic in triangles(proj[:,:2]):
                p,q,r=proj[[ia,ib,ic]]
                det=(q[0]-p[0])*(r[1]-p[1])-(r[0]-p[0])*(q[1]-p[1])
                if abs(det)<.00001: continue
                x0=max(0,int(min(p[0],q[0],r[0]))); x1=min(w,int(max(p[0],q[0],r[0])+1))
                y0=max(0,int(min(p[1],q[1],r[1]))); y1=min(h,int(max(p[1],q[1],r[1])+1))
                if x0>=x1 or y0>=y1: continue
                yy,xx=np.ogrid[y0:y1,x0:x1]; yy=yy+.5-p[1]; xx=xx+.5-p[0]
                u=(xx*(r[1]-p[1])-yy*(r[0]-p[0]))/det
                v=(yy*(q[0]-p[0])-xx*(q[1]-p[1]))/det
                z=p[2]+u*(q[2]-p[2])+v*(r[2]-p[2]); j=np.s_[y0:y1,x0:x1]
                take=(u>=-.00001)&(v>=-.00001)&(u+v<=1.00001)&(z>=depth[j]-.000004)
                depth[j][take]=z[take]
                if render:
                    paint[j][take]=color; lamp[j][take]=face.lamp; grain[j][take]=face.grain
        return lo,hi,k,depth,paint,lamp,grain

    llo,lhi,lk,ld,*_=raster(framing(faces,key,max(320,resolution//2),pad),False)
    lo,hi,k,depth,paint,lamp,grain=raster(frame or framing(faces,view,resolution,pad),True)
    if frame is not None:
        view, pad = frame.view, frame.pad
    iy,ix=np.where(depth>-100)
    world=np.column_stack(((ix+.5-pad)/k+lo[0],hi[1]-(iy+.5-pad)/k,depth[iy,ix])) @ view
    px,py,pz=(world @ key.T).T
    sx=np.rint((px-llo[0])*lk+pad-.5).astype(int)
    sy=np.rint((lhi[1]-py)*lk+pad-.5).astype(int)
    shadow=np.zeros_like(px)
    for dx,dy in ((0,0),(-2,0),(2,0),(0,2),(0,-2)):
        s=ld[(sy+dy).clip(0,ld.shape[0]-1),(sx+dx).clip(0,ld.shape[1]-1)]
        shadow+=np.clip((s-pz-.042)*11,0,1)*.2
    paint[iy,ix]*=(np.ones((len(shadow),1))-shadow[:,None]*[.185,.151,.093])
    x,y,z=world.T
    texture=sin_mix(x,y,z) * grain[iy,ix]
    paint[iy,ix]+=texture[:,None]*[4.4,4.0,3.3]
    alpha=(depth>-100).astype(np.uint8)*255
    day=Image.fromarray(np.dstack((np.uint8(paint.clip(0,255)),alpha)))
    sources=Image.fromarray(lamp)
    spill=np.array(sources.filter(ImageFilter.GaussianBlur(radius=resolution*.022)),np.float32)*.65
    glow=np.asarray(sources,np.float32)*.76 + spill
    glow*= (alpha[:, :, None]>0)
    mask=Image.fromarray(np.uint8(glow.clip(0,255)))
    if frame is not None:
        return day, mask
    box=day.getbbox()
    return day.crop(box),mask.crop(box)


def sin_mix(x,y,z):
    return (.43*np.sin(20*x+13*y+17*z+1.4*np.sin(9*z))+.26*np.sin(42*x-71*y+43*z)+
            .15*np.sin(122*x+197*y+130*z)+.27*np.cos(9*x+7*y+10*z))


def triangles(p):
    n=len(p)
    if n==3:
        yield 0,1,2; return
    ix=list(range(n)); x,y=p.T.tolist()
    order=1 if sum(x[i-1]*y[i]-y[i-1]*x[i] for i in ix)>0 else -1
    def cross(a,b,c): return (x[b]-x[a])*(y[c]-y[a])-(y[b]-y[a])*(x[c]-x[a])
    if all(order*cross(i-1,i,(i+1)%n)>=-.0005 for i in ix):
        for j in range(1,n-1): yield 0,j,j+1
        return
    while len(ix)>3:
        for j,b in enumerate(ix):
            a,c=ix[j-1],ix[(j+1)%len(ix)]
            if order*cross(a,b,c)<.00003: continue
            if any(k not in (a,b,c) and min(order*cross(a,b,k),order*cross(b,c,k),
                                            order*cross(c,a,k))>=-.00003 for k in ix): continue
            yield a,b,c; ix.pop(j); break
        else: return
    yield tuple(ix)
