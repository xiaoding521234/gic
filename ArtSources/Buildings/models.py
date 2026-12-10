"""Original, game-proportioned architectural drawings; the faces are painted in paint.py."""
from math import cos, sin, pi
from paint import (Model, angles, point, front, side, ring, tone, STONE, TRIM, SLATE,
                   TIMBER, EDGE, GOLD, JADE, TERRA, BLUE, CREAM, DARK, AQUA, arch, clip_column)


def spire_cross(m,x,y,z,s):
    m.beam((x,y,z),(x,y,z+s*.55),s*.022,GOLD,n=6)
    m.beam((x-s*.16,y,z+s*.41),(x+s*.16,y,z+s*.41),s*.020,GOLD)
    for u,v in [(0,.53),(-.17,.36),(.17,.36)]: m.gem(x+s*u,y,z+s*v,s*.035,s*.082,'e7c77f')


def awning(m,x,y,z,w,depth,slope,c,trim=('e9c78c','dfac62')):
    n=13
    for i in range(n):
        a=x+w*(i/n-.5); b=a+w/n
        base = c if i%2==0 else tone(c,1.05)
        near,far=y+depth,y
        ridge=(near+far)/2
        m.face([(a,far,z),(b,far,z),(b,ridge,z-slope*.31),(a,ridge,z-slope*.31)],tone(base,1.07))
        pts=[(a,ridge,z-slope*.31),(b,ridge,z-slope*.31),(b,near,z-slope),(a,near,z-slope)]
        m.face(pts,base)
        v=z-slope
        m.face([(a,near,v),(b,near,v),(b,near+.01,v-.137),(a+w/n*.80,near+.01,v-.186),
                (a+w/n*.2,near+.01,v-.186),(a,near+.01,v-.137)],tone(base,.95))
        for k in (0,1):
            gg=trim[k]
            m.quad(front(near+.015),a+w/n*.08,b-w/n*.08,v-.149+k*.028,v-.138+k*.028,gg)
    m.beam((x-w/2,y+depth,z-slope),(x+w/2,y+depth,z-slope),.031,EDGE)
    for s in (-1,1):
        u=x+s*(w/2-.17)
        m.beam((u,y,z-.56),(u,y+depth,z-slope),.037,TIMBER)
        m.beam((u,y,z),(u,y+depth,z-slope),.031,EDGE)


def timber_house(m, x,y,z,w,d,h,wall,roof):
    m.masonry(x,y,z,w,d,.38,'b8ad96',(.40,.16))
    m.box(x,y,z+.38,w-.06,d-.055,h-.38,wall)
    p=front(y+d/2)
    q=side(x+w/2)
    for s in (-1,1): m.box(x+s*(w/2-.046),y+d/2,z+.34,.14,.12,h-.31,TIMBER)
    for s in (-1,1): m.box(x+w/2,y+s*(d/2-.04),z+.34,.12,.143,h-.31,TIMBER)
    for r in (.43,h*.60,h-.12):
        m.box(x,y,z+r,w+.13,d+.14,.105,TIMBER)
        m.box(x,y,z+r+.079,w+.15,d+.16,.018,EDGE)
    for s in (-1,1):
        m.line(lambda u,v:p(u,v,.038),(x+s*w*.43,z+.49),(x+s*w*.28,z+h*.60),.083,EDGE)
        m.line(lambda u,v:p(u,v,.04),(x+s*w*.47,z+h*.72),(x+s*w*.25,z+h-.09),.11,TIMBER)
    for s in (-1,1):
        m.line(lambda u,v:q(u,v,.014),(-y+s*d*.46,z+.49),(-y+s*d*.28,z+h*.59),.095,TIMBER)
        m.line(lambda u,v:q(u,v,.022),(-y+s*d*.45,z+h*.62),(-y+s*d*.23,z+h-.09),.087,EDGE)
    previous, m.part = m.part, 'roof'
    m.gable(x,y,z+h,w+.23,d+.36,w*.37,roof,wall,rows=9,cols=12)
    y+=d/2+.189
    p=front(y)
    m.line(p,(x,z+h+.027),(x,z+h+w*.32),.127,TIMBER)
    for s in (-1,1):
        m.line(p,(x+s*w*.42,z+h+.01),(x+s*w*.15,z+h+w*.24),.108,EDGE)
    m.box(x,y-.005,z+h-.04,w+.16,.084,.093,TIMBER)
    m.panel(p,x,z+h+.085,.28,.32,'round',frame=EDGE)
    m.part = previous


def sign(m,x,y,z,kind,field,s=.32, moving=False):
    previous = m.part
    if moving: m.part = 'sign'
    p=front(y)
    for t,r in [(0,1.12),(.02,1.0),(.04,.90)]:
        c=['553947',GOLD,field][round(t/.02)]
        m.face([p(x+r*s*cos(a),z+r*s*.84*sin(a),t) for a in angles(10, pi/10)],c,grain=.4)
    m.glyph(lambda u,v:p(u,v,.056),x,z,s*1.35,kind,'f6cf84')
    m.beam((x+s*.23,y,z+s*.84),(x+s*.36,y,z+s*1.49),.021,'73534e',n=6)
    m.part = previous
    m.beam((x+s*.36,y-.45,z+s*1.49),(x+s*.36,y+.20,z+s*1.49),.029,'795752',n=6)
    m.gem(x+s*.36,y+.20,z+s*1.44,.048,.095,GOLD,n=8)


def favonius_banner():
    m=Model(9210)
    m.lathe(0,0,[(0,.86),(.10,.86),(.16,.76)],'a99e91',8)
    m.lathe(0,0,[(.16,.71),(.28,.65),(.30,.55)],TRIM,8)
    m.lathe(0,0,[(.29,.40),(.36,.44),(.54,.44),(.60,.33)],STONE,8)
    m.lathe(0,0,[(.60,.29),(.65,.27),(.67,.19),(.73,.18)],'887c72',8)
    for a in angles(8,pi/8):
        m.gem(.53*cos(a),.53*sin(a),.29,.041,.09,'cdb895')
    m.lantern(.22,.58,.35,1.18)
    m.foliage(-.26,.43,.28,.30,.34,'ced48e')
    m.part = 'pole'
    m.lathe(0,0,[(.66,.111),(.80,.123),(.86,.077),(3.38,.054),(3.52,.092)],
            '785047',10)
    for zz, rr in [(0.80,.14),(.95,.088),(1.29,.083),(2.65,.079),(3.29,.091),(3.49,.115)]:
        m.lathe(0,0,[(zz,rr),(zz+.02,rr+.018),(zz+.058,rr*.83)],GOLD,10)
    m.gem(0,0,3.55,.137,.31,'efc785')
    m.part = 'cloth'
    m.pennant(0,.106,3.29,1.38,1.74,BLUE,wind=.19, bar_part='pole')
    return m


def hunter():
    m=Model(913)
    m.platform(0,.075,3.52,2.38,[(0,.13,.48),(.13,.105,.23)])
    m.part = 'walls'
    timber_house(m,0,-.18,.19,3.23,1.86,1.82,'e7ca9d',TERRA)
    p=front(.754)
    m.panel(p,-.90,.57,.57,.89,'round',door=True,frame='b39275')
    # The open shop hatch is much wider than the service door.
    m.box(.58,.788,.78,1.70,.083,1.14,'46404a')
    for x in (-.23,1.41): m.box(x,.94,.73,.111,.24,1.20,'624b40')
    for z in (1.22,1.52): m.box(.59,.842,z,1.63,.18,.063,'725449')
    for i,(x,z) in enumerate(((.08,1.29),(.26,1.29),(.70,1.59),(.86,1.59),(1.03,1.29),(1.23,1.29))):
        m.lathe(x,.916,[(z,.057),(z+.09,.063),(z+.15,.033),(z+.185,.029)],('406c84','627a5d','a47855')[i%3],7)
    m.box(.58,1.01,.26,1.75,.50,.59,'6e493b')
    m.box(.58,1.01,.84,1.84,.56,.093,'a68459')
    for x in (.04,.56,1.08):
        m.box(x,1.27,.34,.40,.035,.38,'8d6350')
        m.box(x,1.292,.375,.328,.015,.31,'67483e')
    m.panel(side(1.637),-1.025,.32,.49,.43,'round',c='d6864f',lamp='ff9f59',frame='9a7e64')
    m.part = 'awning'
    awning(m,.555,.79,1.98,2.12,.73,.244,'d9c5a0',('b65c44','ca7755'))
    for x in (.28,.79): m.pennant(x,1.237,1.76,.23,.25,'527346',badge='lily',wind=.012)
    m.part = 'walls'
    q=side(1.626)
    m.panel(q,.16,.69,.66,.68,'rect',c='52576b',frame=EDGE)
    m.panel(q,.67,1.50,.34,.34,'rect',frame=EDGE)
    m.lantern(-1.30,.93,1.245,.84)
    sign(m,-1.02,1.06,1.83,'stag','784342',.31,moving=True)
    m.part = 'roof'
    m.masonry(-1.00,-.56,2.63,.40,.41,.69,'b87e66',(.18,.15))
    m.bands(-1.00,-.56,.51,.51,[(3.29,.115)],'d8b49b')
    m.part = 'walls'
    # Terroir props: flower box, apples, pan and barrels; no marks or typography.
    for x,y,z in [(1.37,1.18,.24),(-1.6,.89,.24),(1.21,.85,.91)]: m.foliage(x,y,z,.30,.41,'e9a684')
    for i,a in enumerate((-.06,.05,.22,.35,.47)):
        m.gem(a,1.00-(i%2)*.074,.909,.065,.114,['ad4d3b','d5874c','d7a050'][i%3],n=7)
    barrel(m,-1.29,1.16,.22,.18,.38)
    barrel(m,1.56,.60,.20,.16,.35)
    return m


def barrel(m,x,y,z,r,h):
    m.lathe(x,y,[(z,r*.74),(z+h*.21,r*.99),(z+h*.64,r),(z+h,r*.78)],'9b664a',10)
    for t in (.15,.72):
        m.lathe(x,y,[(z+t*h,r*.99),(z+t*h+.029,1.022*r)],'67585b',10)
    m.lathe(x,y,[(z+h-.026,r*.84),(z+h+.002,r*.85)],'b3845c',10)


def workshop():
    m=Model(813)
    m.platform(0,.006,3.23,2.19,[(0,.13,.40),(.13,.08,.23)])
    m.part = 'walls'
    timber_house(m,-.30,-.20,.17,2.54,1.80,1.87,'ded1ae',JADE)
    m.panel(front(.709),-.95,.59,.56,.91,'round',door=True,frame=EDGE)
    m.panel(front(.709),.19,.99,.69,.55,'round',c='46757b',lamp='ecc8ff',frame=EDGE)
    m.panel(side(.981),.26,.69,.65,.79,'rect',c='3c6271',frame=EDGE)
    m.lantern(-1.49,.76,1.21,.90)
    m.foliage(-1.46,.60,.21,.34,.46,'c5aed8')
    m.part = 'roof'
    m.masonry(.73,-.56,2.49,.35,.38,.53,'af9687',(.19,.132))
    m.bands(.73,-.56,.48,.51,[(2.99,.105)],TRIM)
    # Open timber annex for Timaeus's circular drafting and infusion stone.
    m.part = 'annex'
    m.masonry(1.14,-.31,.21,.99,1.36,.41,'c2ac90',(.28,.11))
    m.box(1.16,-.17,.617,1.08,1.11,.082,EDGE)
    m.box(1.32,-.86,.68,.73,.106,.76,'cfd2af')
    for z in (.91,1.30): m.box(1.37,-.70,z,.74,.34,.047,EDGE)
    for x,y,z,r,c in [(1.26,-.56,.96,.08,'679e91'),(1.55,-.58,.96,.09,'8a7aab'),
                       (1.35,-.65,1.35,.065,'90b5ac'),(1.52,-.65,1.35,.053,'cfac66')]:
        m.lathe(x,y,[(z,r*.71),(z+.03,r),(z+.14,r*.59),(z+.22,r*.40)],c,8)
    m.lantern(1.6,-.38,.74,.68)
    for x in (.81,1.68):
        m.box(x,.59,.21,.132,.135,1.52,TIMBER)
        m.beam((x,.59,1.70),(x,.16,1.92),.072,EDGE)
    awning(m,1.09,-.58,2.11,1.39,1.26,.385,'4f7473')
    sign(m,.67,1.055,1.68,'flask','485c7b',.268)
    m.lantern(1.68,.64,1.39,.63)
    m.part = 'bench'
    x,y=1.04,1.165
    m.lathe(x,y,[(.21,.38),(.29,.38),(.33,.33),(.43,.32),(.61,.21),(.75,.23)],'6d8e88',4,angle=pi/4)
    m.lathe(x,y,[(.70,.22),(.77,.29),(.84,.37),(.91,.38)],'698d86',6)
    m.lathe(x,y,[(.895,.375),(.929,.404),(.944,.373)],'c8b886',10)
    m.lathe(x,y,[(.944,.331),(.950,.317)],'3f737d',12,'4ecce8')
    p=lambda u,v,l=0:(x+u,y+v,.955+l)
    m.glyph(p,0,0,.47,'star','a9f1e7','8cf4f6')
    for r,col in ((.267,'66bfd3'),(.345,'e1cc9c')):
        for a in angles(20):
            m.line(p,(r*cos(a),r*sin(a)),(r*cos(a+.18),r*sin(a+.18)),.012,col,'5acbc8')
    for a in angles(4): m.box(x+.36*cos(a),y+.36*sin(a),.899,.091,.082,.103,'769d9a')
    q=front(y+.217)
    for i in range(3): m.glyph(q,x,.436+i*.082,.056,'diamond','6addf3','51c8ef')
    for xx,yy,z,r,col in [(.09,.86,.27,.112,'788bd2'),(.27,1.02,.27,.083,'67c4b8'),(1.60,.62,.94,.085,'b58dc5')]:
        m.lathe(xx,yy,[(z,r*.64),(z+.086,r),(z+.192,r*.46),(z+.284,r*.31),(z+.30,r*.40)],col,8)
        m.lathe(xx,yy,[(z+.294,r*.34),(z+.33,r*.39)],'aa7a64',6)
    return m


def chapel_buttress(m,x,y,z,outer):
    # Two-part flying buttress, with the underside bowed into an actual arch.
    d=outer-x; top=2.06; end=1.28
    shape=[(x,y+.093,top),(outer,y+.093,end)]
    for i in range(13):
        t=1-i/12
        shape.append((x+d*t,y+.093,top-.14-(top-end)*t-.30*t**3))
    m.face(shape,STONE)
    m.face([(xx,yy-.18,zz) for xx,yy,zz in shape],STONE)
    m.beam((x,y,top),(outer,y,end),.105,TRIM)
    m.masonry(outer,y,z,.31,.38,1.86,STONE,(.18,.22))
    m.bands(outer,y,.43,.48,[(.10,.09),(.77,.085),(1.70,.107)],TRIM)
    m.steeple(outer,y,1.95,.36,.53,SLATE,rows=4)


def cathedral():
    m=Model(1062)
    m.platform(0,-.10,3.23,3.14,[(0,.12,.25),(.12,.10,.13)])
    m.part = 'nave'
    m.masonry(0,-.19,.20,2.39,2.69,2.23,STONE,(.31,.18))
    m.bands(0,-.19,2.51,2.77,[(.24,.104),(1.39,.092),(2.33,.143)])
    for y in (-1.20,-.52,.21,.86):
        m.panel(side(1.207),-y+.23,1.43,.235,.73,'point',c='3c656d')
        m.panel(side(1.207),-y+.23,.49,.235,.61,'point',c='466977')
        chapel_buttress(m,1.21,y,.20,1.70)
    m.part = 'vault'
    m.gable(0,-.16,2.48,2.50,2.76,.94,JADE,rows=10,cols=17)
    x,y=0,-.96
    m.masonry(x,y,2.72,.89,.92,1.32,STONE,(.27,.20))
    m.bands(x,y,.99,1.02,[(2.75,.09),(3.28,.12),(3.95,.136)])
    for s in (-1,1):
        m.panel(front(y+.47),x+s*.212,3.41,.138,.465,'point',c='426872')
        m.panel(side(x+.458),-y+s*.216,3.41,.138,.465,'point',c='426872')
    m.part = 'spire_crown'
    m.steeple(x,y,4.09,.93,1.47,JADE,rows=11)
    spire_cross(m,x,y,5.64,.58)
    for index, x in enumerate((-1.05,1.05)):
        m.part = 'facade'
        y=.93
        m.masonry(x,y,.22,.89,1.05,2.85,STONE,(.33,.19))
        m.bands(x,y,1.00,1.14,[(.22,.13),(1.40,.089),(2.40,.10),(2.99,.128)])
        m.rosette(front(1.466),x,2.07,.217)
        for s in (-1,1): m.panel(front(1.467),x+s*.144,1.06,.166,.74,'point',c='526e76')
        m.panel(front(1.46),x,.29,.41,.66,'point',door=True)
        m.panel(front(1.465),x,2.51,.22,.41,'point',c='495d76')
        m.panel(side(x+.459),-y,1.55,.28,.79,'point',c='526e76')
        m.panel(side(x+.460),-y,2.52,.23,.37,'point',c='526e76')
        for s in (-1,1):
            u=x+s*.42
            m.masonry(u,y+.45,.20,.14,.23,2.78,TRIM,(.19,.24))
            m.bands(u,y+.45,.235,.284,[(.33,.088),(1.17,.069),(2.29,.08),(2.81,.08)])
            m.steeple(u,y+.45,2.96,.21,.43,SLATE,rows=4)
        m.part = ('spire_west','spire_east')[index]
        m.steeple(x,y,3.13,.77,1.48,JADE,rows=12)
    m.part = 'facade'
    m.masonry(0,1.14,.20,1.23,.67,1.97,STONE,(.27,.16))
    m.gable(0,1.21,2.16,1.32,.68,.59,JADE,rows=6,cols=6)
    m.rosette(front(1.49),0,1.87,.333)
    m.panel(front(1.56),0,.23,.69,1.10,'point',door=True)
    for s in (-1,1):
        m.pennant(s*.50,1.558,1.33,.262,.63,'a74750',wind=.015)
        m.lantern(s*.43,1.725,.36,.53)
    for z,w,d in [(0,1.23,.57),(.080,1.17,.48),(.159,1.10,.38)]:
        m.part = 'base'
        m.box(0,1.639-(z*.56),z,w,d,.088,TRIM)
    return m


def crenels(m,x,y,z,w,d):
    m.bands(x,y,w+.12,d+.12,[(z-.107,.117)],TRIM)
    for a,b,n,dir in [(x,y+d/2,4,0),(x,y-d/2,4,0),(y,x+w/2,3,1),(y,x-w/2,3,1)]:
        for i in range(n):
            d0 = d if dir else w
            u=a+d0*(i/(n-1)-.5)
            if dir and (i==0 or i==n-1): continue
            X,Y=(b,u) if dir else (u,b)
            m.box(X,Y,z,.16 if dir else .22,.25 if dir else .16,.232,STONE)
            m.box(X,Y,z+.211,.191 if dir else .249,.289 if dir else .194,.054,TRIM)
    for i in range(6):
        u=x+w*((i+.5)/6-.5)
        m.box(u,y+d/2,z-.24,.124,.138,.165,'c7b196')


def headquarters():
    m=Model(712)
    m.platform(.05,-.10,4.22,2.45,[(0,.12,.11),(.12,.13,-.018)])
    m.part = 'keep'
    m.masonry(-.33,.025,.22,2.78,1.88,2.17,STONE,(.37,.185))
    m.bands(-.33,.025,2.84,1.95,[(.25,.095),(1.07,.070),(1.80,.077),(2.31,.094)])
    m.part = 'parapet'
    crenels(m,-.33,.025,2.42,2.64,1.73)
    m.part = 'keep'
    m.masonry(1.42,.09,.22,1.32,1.82,1.94,STONE,(.33,.180))
    m.bands(1.42,.09,1.41,1.90,[(.26,.092),(.88,.07),(1.50,.071),(2.08,.099)])
    m.gable(1.42,.085,2.176,1.45,1.92,.59,JADE,rows=7,cols=10)
    for x,w,y in [(-1.47,.90,.09),(.315,.89,.09)]:
        m.masonry(x,y,.22,w,1.99,2.39,STONE,(.30,.17))
        m.quoin(x,y,.28,w,1.97,2.19)
        m.bands(x,y,w+.105,2.07,[(.24,.075),(.94,.073),(1.65,.065),(2.47,.11)])
        m.part = 'parapet'
        crenels(m,x,y,2.60,w,1.99)
        m.part = 'keep'
        for z in (.408,1.08,1.80):
            for s in (-1,1): m.panel(front(y+1.01),x+s*.162,z,.214,.51,'round')
    for x,z in [(1.20,.417),(1.75,.417),(1.20,1.007),(1.75,1.007),(1.20,1.622),(1.75,1.622),(-.80,1.60),(-.35,1.60)]:
        m.panel(front(1.022 if x>1 else .982),x,z,.257,.41,'round' if z<.5 else 'rect')
    for zz in (.40,1.00,1.60):
        for u in (-.61,.12): m.panel(side(2.093),u,zz,.27,.40,'round')
    # Belfry offset behind the right wing.
    m.part = 'belfry'
    x,y=1.50,-.79
    m.masonry(x,y,1.49,.86,.82,1.88,STONE,(.25,.174))
    m.bands(x,y,.94,.94,[(2.69,.097),(3.34,.101),(3.90,.13)])
    m.box(x,y,3.43,.85,.81,.49,'7a7a78')
    for s in (-1,1):
        m.panel(front(y+.412),x+s*.179,3.49,.32,.39,'round',c='453e4b',lamp='bb8658',frame=TRIM)
        m.panel(side(x+.437),-y+s*.171,3.49,.29,.39,'round',c='46404b',lamp='aa754c',frame=TRIM)
    m.panel(front(y+.421),x,2.84,.249,.445,'round')
    m.steeple(x,y,4.03,.86,.935,JADE,rows=8)
    for u,v in [(.34,-.41),(-.33,.358),(.355,.37)]: m.steeple(x+u,y+v,4.026,.22,.40,JADE,rows=4)
    x=-.57
    m.part = 'keep'
    m.box(x,1.075,.26,1.03,.23,1.15,'b9aa95')
    m.panel(front(1.196),x,.26,.69,1.035,'round',door=True)
    # The dark inner arch remains behind two independently hinged GIC deployment doors.
    p=front(1.248)
    opening=[(x+u,.269+z) for u,z in arch(.602,.962,'round')]
    m.face([p(u,z) for u,z in opening],'333541','8c613a')
    for s in (-1,1):
        m.part = 'door_left' if s<0 else 'door_right'
        left,right=sorted((x+s*.301,x+s*.008))
        shape=clip_column(opening,left,right)
        m.face([p(u,z,.012) for u,z in shape],'926447')
        for u in range(1,5):
            a=left+(right-left)*u/5
            m.face([p(i,j,.015) for i,j in clip_column(opening,a,a+.012)],'67473a')
        for z in (.47,.73): m.line(lambda a,b:p(a,b,.019),(left,z),(right,z),.031,'bc9362')
        m.glyph(lambda u,z:p(u,z,.020),x+s*.065,.65,.10,'diamond',GOLD)
    m.part = 'keep'
    m.box(x,1.17,1.21,1.08,.46,.20,TRIM)
    m.box(x,1.19,1.416,1.19,.48,.103,'e2ccaa')
    m.glyph(front(1.406),x,1.316,.28,'wings','a99070')
    for s in (-1,1):
        m.lathe(x+s*.46,1.33,[(.22,.073),(.3,.067),(.32,.048),(1.21,.048),(1.24,.072)],TRIM,8)
        m.part = 'standards'
        m.pennant(x+s*.62,1.193,1.28,.29,.79,'a14447',wind=.017)
        m.part = 'keep'
        m.lantern(x+s*.46,1.509,.82,.59)
    for z in (0,.055,.11,.165,.22): m.box(x,1.45-z*.88,z,1.18-z*.29,.61-z*1.23,.062,TRIM)
    m.foliage(1.28,1.10,.246,.30,.51,'c3d6c3')
    return m


def core():
    m=Model(63)
    # The Special-faction hub looks like a dormant ancient mechanism, not a modern reactor.
    m.lathe(0,0,[(0,1.23),(.105,1.23),(.19,1.16),(.27,1.10),(.32,.99)],'536071',8)
    m.lathe(0,0,[(.263,1.10),(.313,1.095),(.347,1.005)],'c1a986',8)
    m.lathe(0,0,[(.325,.96),(.371,.933),(.393,.86)],'687986',12)
    for a in angles(8,pi/8):
        v=(cos(a),sin(a)); n=(-v[1],v[0]);
        def at(r,t,z): return (v[0]*r+n[0]*t,v[1]*r+n[1]*t,z)
        m.face([at(.92,-.26,.326),at(1.105,-.18,.294),at(1.105,.18,.294),at(.92,.26,.326)],'d3b086')
        m.face([at(.92,-.14,.366),at(.99,-.072,.340),at(.99,.072,.340),at(.92,.14,.366),at(.85,0,.396)],'4e949b','45dfe2')
        m.gem(*at(1.06,0,.275),.038,.052,'81c5b8','69ede2',5)
    for a in angles(4,pi/4):
        v=(cos(a),sin(a)); n=(-v[1],v[0]);
        m.part = 'arm_front' if v[0]*.438+v[1]*.899 > 0 else 'arm_back'
        def twig(off):
            return [ (v[0]*r+n[0]*t*off,v[1]*r+n[1]*t*off,z)
              for r,t,z in [(.89,.22,.37),(.81,.22,.65),(.53,.164,1.02),(.66,.195,1.56),(.51,.11,2.109),(.33,.052,2.28)] ]
        l,r=twig(-1),twig(1)
        k=[(x*.77,y*.77,z) for x,y,z in l]; j=[(x*.77,y*.77,z) for x,y,z in r]
        for i in range(len(l)-1):
            m.face([k[i],k[i+1],l[i+1],l[i]],'c7b49a'); m.face([r[i],r[i+1],j[i+1],j[i]],'958970')
            m.face([l[i],l[i+1],r[i+1],r[i]],'9c9b9f'); m.face([k[i],k[i+1],j[i+1],j[i]],'5a5c70')
            m.beam(l[i],l[i+1],.025,'d3b789'); m.beam(r[i],r[i+1],.025,'b39a81')
            if i>=1:
                def q0(t,p):
                    xyz=point(point(l[i],r[i],p),point(l[i+1],r[i+1],p),t)
                    return xyz[0]*1.004,xyz[1]*1.004,xyz[2]
                m.face([q0(.095,.5),q0(.24,.718),q0(.84,.5),q0(.24,.282)],'74c5c6','58eadd')
        m.gem(v[0]*.343,v[1]*.343,2.255,.084,.184,'ead2a3')
    m.part = 'arm_back'
    m.lathe(0,0,[(.38,.44),(.52,.46),(.73,.26),(.86,.32),(1,.20)],'84929f',8)
    m.lathe(0,0,[(.69,.294),(.755,.339),(.788,.23)],'bcb197',8)
    m.gem(0,0,1.00,.293,.51,'8fc8bf','64dddd',6)
    m.part = 'crystal'
    r0=ring(0,0,1.96,.285,.285,6,pi/6)
    for i in range(len(r0)):
        j=(i+1)%len(r0)
        m.face([r0[i],r0[j],(0,0,1.465)],['377895','4eabae','67d1ca'][i%3],['5bdcef','74e9df','8cf9f1'][i%3])
        m.face([r0[j],r0[i],(0,0,2.71)],['a8ebd3','5dbac6','519fb4'][i%3],['b5ffe5','71ffe5','7cefe7'][i%3])
    for a in angles(5,.37):
        m.gem(.37*cos(a),.37*sin(a),2.02+.14*cos(a*3),.032,.137,'8ddecd','6ff5e3',4)
    return m
