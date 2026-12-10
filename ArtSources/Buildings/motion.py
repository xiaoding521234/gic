"""Bake articulated standees from the same painted geometry as the intact art."""
from pathlib import Path
from uuid import NAMESPACE_URL, uuid5
import argparse
import json

from PIL import Image
from paint import bake, basis, framing
from render import ASSETS, BUILDINGS


# Back-to-front painter order. Pivots are architectural attachment points in source space.
# (id, pivot, build window, (legacy x, seating height), legacy roll, settled motion)
# Destruction fractures the rendered canvas, not these joints.
TRACKS = {
    'alchemy_workshop': [
        ('base',(0,0,.13),(0,.12),(0,.16),0,''),
        ('walls',(-.30,-.20,.20),(.10,.45),(-.16,.06),-6,''),
        ('roof',(-.30,-.20,2.04),(.48,.75),(.08,.25),9,''),
        ('annex',(1.09,.35,.26),(.32,.63),(.19,.04),7,''),
        ('bench',(1.04,1.165,.30),(.72,.98),(.15,.035),-13,'bench'),
    ],
    'favonius_banner': [
        ('base',(0,0,.13),(0,.16),(0,.14),0,''),
        ('pole',(0,0,.67),(.16,.63),(-.10,.14),-14,''),
        ('cloth',(0,.106,3.29),(.59,.97),(.025,.010),-4,'cloth'),
    ],
    'good_hunter': [
        ('base',(0,0,.13),(0,.13),(0,.16),0,''),
        ('walls',(-.25,0,.19),(.10,.49),(-.15,.11),-6,''),
        ('roof',(0,-.18,2.06),(.42,.69),(.08,.22),9,''),
        ('awning',(.555,.79,1.88),(.63,.88),(.00,.05),-7,'canopy'),
        ('sign',(-.91,1.06,2.24),(.81,.98),(-.05,.05),-18,'sign'),
    ],
    'favonius_cathedral': [
        ('base',(0,0,.13),(0,.11),(0,.15),0,''),
        ('nave',(0,-.19,.24),(.09,.39),(-.14,.12),-5,''),
        ('vault',(0,-.2,2.42),(.36,.62),(-.06,.22),-7,''),
        ('spire_crown',(0,-.96,4.09),(.70,.94),(.05,.29),5,''),
        ('facade',(0,1.1,.22),(.20,.56),(.13,.14),4,''),
        ('spire_west',(-1.05,.93,3.13),(.58,.80),(-.10,.20),-8,''),
        ('spire_east',(1.05,.93,3.13),(.78,.99),(.10,.20),8,''),
    ],
    'knights_of_favonius': [
        ('base',(0,0,.13),(0,.12),(0,.15),0,''),
        ('belfry',(1.50,-.79,1.55),(.47,.80),(.16,.26),8,''),
        ('keep',(-.33,.025,.24),(.09,.50),(-.11,.12),-5,''),
        ('parapet',(-.33,.10,2.46),(.42,.72),(.07,.23),-7,''),
        ('door_left',(-.871,1.248,.72),(.63,.82),(-.07,.045),-7,'door'),
        ('door_right',(-.269,1.248,.72),(.64,.83),(.07,.045),7,'door'),
        ('standards',(-.57,1.20,1.30),(.76,.98),(0,.035),-2,'cloth'),
    ],
    'protocol_core': [
        ('base',(0,0,.20),(0,.14),(0,.14),0,''),
        ('arm_back',(0,0,.36),(.12,.52),(-.18,.05),-13,''),
        ('crystal',(0,0,1.99),(.65,.99),(.00,.22),16,'crystal'),
        ('arm_front',(0,0,.36),(.30,.72),(.18,.06),13,''),
    ],
}

# Priority is the order these surfaces break. Cloth, doors and glass remain legible until the frame fails.
WEAR = {'walls': .85, 'keep': .76, 'parapet': .94, 'facade': .74, 'nave': .46, 'annex': .43,
        'roof': .44, 'belfry': .35, 'vault': .34, 'pole': .67, 'arm_front': .76, 'arm_back': .48}
FEATURE = {'alchemy_workshop': 'bench', 'good_hunter': 'sign', 'favonius_banner': 'cloth',
           'favonius_cathedral': 'facade', 'knights_of_favonius': 'door_left', 'protocol_core': 'crystal'}


def bake_tiles(name, resolution=650):
    model = BUILDINGS[name]()
    tracks = TRACKS[name]
    assert set(f.part for f in model.faces) == set(track[0] for track in tracks), name
    # Keep idle shadow and overlap exact by baking the whole non-moving shell in one depth pass.
    # The core crystal is behind the front arm, so its settled pass uses all four pieces instead.
    floating = {'cloth', 'sign', 'canopy', 'door'}
    shell_keys = [part for part, *_, motion in tracks if motion not in floating]
    frame = framing(model.faces, basis(26,24), resolution, 5)
    # Match the tightly cropped full static standee including its transparent margin.
    intact, _ = bake(model, resolution=resolution, frame=frame)
    crop = intact.getbbox()
    inset_x,inset_y = 3/0.6, 2/0.6
    origin = (crop[0]-inset_x, crop[1]-inset_y)
    canvas = [crop[2]-crop[0]+2*inset_x, crop[3]-crop[1]+2*inset_y]
    tiles = []

    def tile(keys, key, pivot, window, travel, angle, motion):
        c, e = bake(model, resolution=resolution, frame=frame, parts=keys)
        b = c.getbbox()
        # Give bilinear filtering two transparent texels around each moving tile.
        b = (b[0]-2,b[1]-2,b[2]+2,b[3]+2)
        c, e = c.crop(b), e.crop(b)
        p = frame.pixel(pivot)
        entry = dict(id=key, motion=motion, start=window[0], end=window[1],
                     dx=travel[0], dy=travel[1], angle=angle, wear=WEAR.get(key,0),
                     bounds=[round((b[0]-origin[0])/canvas[0],6), round(1-(b[3]-origin[1])/canvas[1],6),
                             round(c.width/canvas[0],6), round(c.height/canvas[1],6)],
                     pivot=[round((p[0]-origin[0])/canvas[0],6), round(1-(p[1]-origin[1])/canvas[1],6)])
        tiles.append((entry,c,e))

    for part,pivot,window,travel,angle,motion in tracks:
        tile([part],part,pivot,window,travel,angle,motion)
    if len(shell_keys) < len(tracks):
        tile(shell_keys,'shell',(0,0,0),(0,1),(0,0),0,'')
    return tiles


def pack(tiles):
    # Deterministic shelf packing; powers of two keep mobile block compression straightforward.
    ordered = sorted(tiles, key=lambda t: -t[1].height)
    for width in (1024, 2048):
        x,y,r = 2,2,0
        placements = []
        for _, color, _ in ordered:
            if x + color.width + 2 > width:
                x,y,r = 2,y+r+4,0
            placements.append((x,y))
            x += color.width+4
            r = max(r,color.height)
        height = max(512, 2 ** (y+r+1).bit_length())
        if height <= 2048 and all(p[0]+t[1].width+2 <= width for p,t in zip(placements,ordered)):
            break
    else:
        raise ValueError('Motion atlas exceeds 2048 px')
    albedo = Image.new('RGBA',(width,height))
    emission = Image.new('RGB',(width,height))
    for (entry,c,e),(x,y) in zip(ordered,placements):
        albedo.paste(c,(x,y)); emission.paste(e,(x,y))
        entry['uv'] = [x/width, 1-(y+c.height)/height, c.width/width, c.height/height]
    return albedo, emission


def meta(out, name, importer):
    path = out/(name+'.meta')
    if path.exists(): return
    guid = uuid5(NAMESPACE_URL,'gic:BuildingMotion/'+name).hex
    path.write_text(f'fileFormatVersion: 2\nguid: {guid}\n'+importer)


def export(name, assets=ASSETS):
    out = assets/'Resources'/'Battle'/'BuildingMotion'
    out.mkdir(parents=True,exist_ok=True)
    meta(out.parent,out.name,'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n')
    tiles = bake_tiles(name)
    albedo,emission = pack(tiles)
    for kind, image in (('paint',albedo),('light',emission)):
        image_name = name+'_'+kind+'.png'
        image.save(out/image_name,optimize=True)
        meta(out,image_name,f'''TextureImporter:
  serializedVersion: 14
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  textureType: 0
  textureShape: 1
  spriteMode: 0
  alphaUsage: {int(kind=='paint')}
  alphaIsTransparency: {int(kind=='paint')}
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureFormat: -1
    textureCompression: 1
    overridden: 0
''')
    data = dict(feature=FEATURE[name], width=albedo.width, height=albedo.height, parts=[t[0] for t in tiles])
    data_name = name+'.json'
    (out/data_name).write_text(json.dumps(data,separators=(',',':'))+'\n')
    meta(out,data_name,'TextScriptImporter:\n  externalObjects: {}\n')
    print(name,albedo.size,len(tiles),flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--building',action='append',choices=TRACKS)
    parser.add_argument('--assets',type=Path,default=ASSETS)
    for name in (args := parser.parse_args()).building or TRACKS: export(name,args.assets)
